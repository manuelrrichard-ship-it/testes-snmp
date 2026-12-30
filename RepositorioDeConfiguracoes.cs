using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;
using Renci.SshNet;

namespace Netgatewaysaver.Services.Armazenamento;

internal sealed record RegistroDeConfiguracao(Guid Id, DateTimeOffset Instante, string Perfil,
    string Operador, string Impressao, int Linhas, string Configuracao);
internal sealed record ResumoDeConfiguracao(DateTimeOffset Instante, string Perfil, string Operador,
    int Linhas, bool Mudou, int Acrescentadas, int Removidas);

internal static class RepositorioDeConfiguracoes
{
    private const int Limite = 2_000_000;
    private static readonly SemaphoreSlim trava = new(1, 1);
    internal static readonly string[] Perfis = ["Cisco IOS/IOS-XE", "Huawei VRP", "Juniper Junos"];

    private static void Autorizar(Guid id)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario, $"ncm:{id}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto, $"ncm:{id}");
    }

    private static string Diretorio(Guid id) => Path.Combine(CaminhosDeDadosDaPlataforma.DiretorioDeDados, "ncm", id.ToString("N"));
    private static byte[] Contexto(Guid id) => Encoding.UTF8.GetBytes("netgatewaysaver:ncm:" + id.ToString("N"));

    internal static async Task CapturarAsync(DispositivoInventariado dispositivo, string perfil, int porta,
        string usuario, string senha, string chave, CancellationToken ct)
    {
        Autorizar(dispositivo.Id);
        string operador = SessaoAplicacao.UsuarioAtual.NomeDeUsuario;
        if (porta is < 1 or > 65535 || usuario.Length is < 1 or > 128 || senha.Length is < 1 or > 4096 ||
            chave.Length is < 43 or > 60 || dispositivo.Address.Length is < 1 or > 253)
            throw new InvalidDataException("Parâmetros inválidos.");
        byte[] esperada = Convert.FromBase64String(chave.Trim().Replace("SHA256:", "", StringComparison.Ordinal).TrimEnd('=') + "=");
        if (esperada.Length != 32) throw new InvalidDataException("Chave SSH inválida.");
        string consulta = perfil switch
        {
            "Cisco IOS/IOS-XE" => "show running-config",
            "Huawei VRP" => "display current-configuration",
            "Juniper Junos" => "show configuration | display set",
            _ => throw new InvalidDataException("Perfil inválido.")
        };
        await trava.WaitAsync(ct);
        try
        {
            string pasta = Diretorio(dispositivo.Id);
            Directory.CreateDirectory(pasta);
            if (Directory.EnumerateFiles(pasta, "*.dpapi").Take(100).Count() >= 100)
                throw new InvalidOperationException("Limite local de versões atingido.");
            using var cliente = new SshClient(dispositivo.Address.Trim(), porta, usuario, senha);
            cliente.ConnectionInfo.Timeout = TimeSpan.FromSeconds(6);
            cliente.HostKeyReceived += (_, e) => e.CanTrust = CryptographicOperations.FixedTimeEquals(SHA256.HashData(e.HostKey), esperada);
            await cliente.ConnectAsync(ct);
            using var comando = cliente.CreateCommand(consulta);
            comando.CommandTimeout = TimeSpan.FromSeconds(25);
            await comando.ExecuteAsync(ct);
            string conteudo = comando.Result.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
            if (comando.ExitStatus != 0 || !string.IsNullOrWhiteSpace(comando.Error) ||
                conteudo.Length is < 20 or > Limite || conteudo.Contains("--More--", StringComparison.OrdinalIgnoreCase) ||
                conteudo.Contains("---- More ----", StringComparison.OrdinalIgnoreCase) || conteudo.Contains('\u001b') ||
                conteudo.Contains("Invalid input", StringComparison.OrdinalIgnoreCase) ||
                conteudo.Contains("Unrecognized command", StringComparison.OrdinalIgnoreCase) ||
                conteudo.Contains("Permission denied", StringComparison.OrdinalIgnoreCase) ||
                conteudo.Contains("Authorization failed", StringComparison.OrdinalIgnoreCase) ||
                (perfil == Perfis[0] && !conteudo.Split('\n').Any(x => x.Trim() == "end")) ||
                (perfil == Perfis[1] && !conteudo.Split('\n').Any(x => x.Trim() == "return")) ||
                (perfil == Perfis[2] && !conteudo.Split('\n').Any(x => x.StartsWith("set ", StringComparison.Ordinal))))
                throw new InvalidDataException("Resposta não reconhecida como configuração completa.");
            ct.ThrowIfCancellationRequested();
            Autorizar(dispositivo.Id);
            if (SessaoAplicacao.UsuarioAtual.NomeDeUsuario != operador) throw new UnauthorizedAccessException();
            byte[] dados = Encoding.UTF8.GetBytes(conteudo);
            string impressao;
            try { impressao = Convert.ToHexString(SHA256.HashData(dados)); }
            finally { CryptographicOperations.ZeroMemory(dados); }
            var registro = new RegistroDeConfiguracao(Guid.NewGuid(), DateTimeOffset.UtcNow, perfil,
                operador, impressao, conteudo.Split('\n').Length, conteudo);
            byte[] bruto = JsonSerializer.SerializeToUtf8Bytes(registro);
            try
            {
                byte[] protegido = ProtecaoSegredosAplicacao.Provedor.Proteger(bruto, Contexto(dispositivo.Id));
                string destino = Path.Combine(pasta, registro.Id.ToString("N") + ".dpapi");
                string temporario = destino + ".tmp";
                try { await File.WriteAllBytesAsync(temporario, protegido, ct); File.Move(temporario, destino); }
                finally { if (File.Exists(temporario)) File.Delete(temporario); }
            }
            finally { CryptographicOperations.ZeroMemory(bruto); }
        }
        finally { trava.Release(); }
    }

    internal static async Task<ResumoDeConfiguracao[]> ConsultarAsync(Guid id, CancellationToken ct)
    {
        Autorizar(id);
        await trava.WaitAsync(ct);
        try
        {
            if (!Directory.Exists(Diretorio(id))) return [];
            var registros = new List<RegistroDeConfiguracao>();
            foreach (string arquivo in Directory.EnumerateFiles(Diretorio(id), "*.dpapi").Take(100))
            {
                ct.ThrowIfCancellationRequested();
                if (new FileInfo(arquivo).Length > 16_000_000) throw new InvalidDataException();
                byte[] protegido = await File.ReadAllBytesAsync(arquivo, ct);
                byte[] bruto = ProtecaoSegredosAplicacao.Provedor.Desproteger(protegido, Contexto(id));
                try
                {
                    var registro = JsonSerializer.Deserialize<RegistroDeConfiguracao>(bruto);
                    if (registro is not null && registro.Configuracao.Length <= Limite) registros.Add(registro);
                }
                finally { CryptographicOperations.ZeroMemory(bruto); }
            }
            var ordenados = registros.OrderBy(x => x.Instante).ToArray();
            var resultado = new List<ResumoDeConfiguracao>();
            var ultimos = new Dictionary<string, RegistroDeConfiguracao>();
            foreach (var atual in ordenados)
            {
                bool mudou = ultimos.TryGetValue(atual.Perfil, out var anterior) && anterior.Impressao != atual.Impressao;
                var a = anterior is null ? new Dictionary<string, int>() : ContarLinhas(anterior.Configuracao);
                var b = anterior is null ? new Dictionary<string, int>() : ContarLinhas(atual.Configuracao);
                resultado.Add(new(atual.Instante, atual.Perfil, atual.Operador, atual.Linhas, mudou,
                    b.Sum(x => Math.Max(0, x.Value - a.GetValueOrDefault(x.Key))),
                    a.Sum(x => Math.Max(0, x.Value - b.GetValueOrDefault(x.Key)))));
                ultimos[atual.Perfil] = atual;
            }
            Autorizar(id);
            return resultado.AsEnumerable().Reverse().ToArray();
        }
        finally { trava.Release(); }
    }

    private static Dictionary<string, int> ContarLinhas(string conteudo) =>
        conteudo.Split('\n').GroupBy(x => x, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);
}
