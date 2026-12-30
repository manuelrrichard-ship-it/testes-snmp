using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed class LeitorDeEngenhariaSnmp
{
    private readonly ClienteSnmp cliente = new();
    private readonly DispositivoInventariado dispositivo;
    private readonly IPEndPoint destino;
    private readonly CredenciaisSnmpV3? contexto;
    private readonly ClienteSnmpV3 clienteV3 = new();
    private readonly List<string> avisos = [];
    internal IReadOnlyList<string> Avisos => avisos;

    internal LeitorDeEngenhariaSnmp(DispositivoInventariado d, string nomeContexto = "")
    {
        if (!d.SnmpEnabled || !IPAddress.TryParse(d.Address, out var ip) || d.SnmpPort is < 1 or > 65535)
            throw new InvalidDataException("Ativo deve ter IP e SNMP habilitado.");
        dispositivo = d;
        destino = new(ip, d.SnmpPort);
        if (nomeContexto.Length != 0)
        {
            if (d.SnmpVersion != 3 || nomeContexto.Length > 32 || nomeContexto.Any(c=>c is < ' ' or > '~'))
                throw new InvalidDataException("Contexto específico exige SNMPv3 e nome ASCII válido.");
            contexto = new(d.SnmpV3UserName,d.SnmpV3AuthenticationPassword,d.SnmpV3PrivacyPassword,nomeContexto);
        }
    }

    internal async Task<IReadOnlyList<VariavelSnmp>> LerAsync(string raiz, string tabela, CancellationToken ct, int limite = 4096)
    {
        try
        {
            var dados = contexto is null ? await cliente.PercorrerAsync(destino, dispositivo, raiz, ct, limite) : await clienteV3.PercorrerAsync(destino, contexto, raiz, ct, limite);
            if (dados.Count >= limite) avisos.Add(tabela + ": limite de leitura, resultado parcial.");
            if (dados.Count == 0) avisos.Add(tabela + ": sem dados expostos.");
            return dados.Where(x => !x.Value.IsMissing && x.Oid.StartsWith(raiz + ".", StringComparison.Ordinal)).ToArray();
        }
        catch (Exception e) when (e is ExcecaoSnmp or SocketException or TimeoutException or IOException)
        {
            avisos.Add(tabela + ": consulta indisponível.");
            return [];
        }
    }

    internal async Task<(IReadOnlyList<VariavelSnmp> Dados, double? DuracaoMs)> ConsultarAsync(string[] oids, string nome, CancellationToken ct)
    {
        long inicio = Stopwatch.GetTimestamp();
        try
        {
            var dados = (contexto is null ? await cliente.ConsultarAsync(destino, dispositivo, oids, ct) : await clienteV3.ConsultarAsync(destino, contexto, oids, ct))
                .Where(x => !x.Value.IsMissing && oids.Contains(x.Oid, StringComparer.Ordinal)).ToArray();
            if (dados.Length == 0) avisos.Add(nome + ": sem dados expostos.");
            return (dados, dados.Length > 0 ? Stopwatch.GetElapsedTime(inicio).TotalMilliseconds : null);
        }
        catch (Exception e) when (e is ExcecaoSnmp or SocketException or TimeoutException or IOException)
        {
            avisos.Add(nome + ": consulta indisponível.");
            return ([], null);
        }
    }

    internal static Dictionary<int, Dictionary<int, ValorSnmp>> Linhas(IReadOnlyList<VariavelSnmp> valores, string raiz)
    {
        Dictionary<int, Dictionary<int, ValorSnmp>> resultado = [];
        foreach (var v in valores)
        {
            if (v.Value.IsMissing || !v.Oid.StartsWith(raiz + ".", StringComparison.Ordinal)) continue;
            string[] partes = v.Oid[(raiz.Length + 1)..].Split('.');
            if (partes.Length != 2 || !int.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out int coluna)
                || !int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out int indice) || coluna < 1 || indice < 1) continue;
            if (!resultado.TryGetValue(indice, out var linha)) resultado[indice] = linha = [];
            linha.TryAdd(coluna, v.Value);
        }
        return resultado;
    }

    internal static long? Numero(ValorSnmp? valor) => valor?.Kind switch
    {
        TipoSnmp.Integer => valor.Signed,
        TipoSnmp.Gauge or TipoSnmp.TimeTicks or TipoSnmp.Counter32 or TipoSnmp.Counter64 when valor.Unsigned <= long.MaxValue => (long)valor.Unsigned,
        _ => null
    };

    internal static string? Texto(ValorSnmp? valor)
    {
        if (valor is null || valor.IsMissing) return null;
        string texto;
        if (valor.Kind == TipoSnmp.OctetString)
        {
            var b = valor.Bytes ?? [];
            if (b.Length > 1024) return null;
            try { texto = new UTF8Encoding(false, true).GetString(b); }
            catch (DecoderFallbackException) { texto = valor.ComoTexto(); }
        }
        else texto = valor.ComoTexto();
        texto = new string(texto.Where(c => !char.IsControl(c)).Take(512).ToArray()).Trim();
        return texto.Length == 0 ? null : texto;
    }

    internal static string? Hex(ValorSnmp? valor) => valor?.Bytes is { Length: > 0 and <= 64 } bytes
        ? Convert.ToHexString(bytes) : null;
}

internal sealed class LimiteDeConsultasDeEngenharia
{
    private readonly object trava = new();
    private readonly HashSet<Guid> ativas = [];
    private readonly Dictionary<(Guid, string), DateTimeOffset> recentes = [];

    internal async Task<T> ExecutarAsync<T>(Guid id, string tipo, Func<CancellationToken, Task<T>> executar, CancellationToken ct)
    {
        lock (trava)
        {
            var agora = DateTimeOffset.UtcNow;
            foreach (var chave in recentes.Where(x => x.Value <= agora).Select(x => x.Key).ToArray()) recentes.Remove(chave);
            if (ativas.Count >= 2 || ativas.Contains(id) || recentes.ContainsKey((id,tipo)) || recentes.Count >= 256)
                throw new InvalidDataException("Consulta em andamento ou recente.");
            ativas.Add(id);
            recentes[(id,tipo)] = agora.AddSeconds(20);
        }
        try
        {
            using var prazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
            prazo.CancelAfter(TimeSpan.FromSeconds(85));
            return await executar(prazo.Token);
        }
        finally { lock (trava) ativas.Remove(id); }
    }
}
