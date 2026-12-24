using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.MacOS;

public sealed partial class LeitorDePortasLocaisMacOS : ILeitorDePortasLocais
{
    private const string Lsof = "/usr/sbin/lsof";

    public IReadOnlyList<ConexaoLocal> Consultar()
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Este provedor utiliza lsof no macOS.");
        if (!File.Exists(Lsof)) throw new InvalidOperationException("lsof não está disponível no sistema.");
        var resultado = ExecucaoDeComandosMacOS.ExecutarAsync(Lsof,
            ["-nP", "-iTCP", "-iUDP", "-FpcnT"], tempoLimiteMs: 20000).GetAwaiter().GetResult();
        if (resultado.Codigo is not 0 and not 1)
            throw new InvalidOperationException($"lsof não conseguiu consultar sockets: {resultado.Erro.Trim()}");

        var conexoes = new List<ConexaoLocal>();
        int? pid = null;
        string? processo = null;
        string? nome = null;
        string estado = "Desconhecido";
        foreach (string linha in resultado.Saida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (linha.StartsWith('p'))
            {
                AdicionarAtual();
                pid = int.TryParse(linha[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor) ? valor : null;
                processo = null;
                estado = "Desconhecido";
            }
            else if (linha.StartsWith('c')) processo = linha[1..];
            else if (linha.StartsWith('n'))
            {
                AdicionarAtual();
                nome = linha[1..];
                estado = "Desconhecido";
            }
            else if (linha.StartsWith("TST=")) estado = NormalizarEstado(linha[4..]);
            else if (linha.StartsWith('T') && linha.Contains("ST="))
                estado = NormalizarEstado(linha[(linha.IndexOf("ST=", StringComparison.Ordinal) + 3)..]);
        }
        AdicionarAtual();

        void AdicionarAtual()
        {
            if (nome is null || !TentarLerPontoFinal(nome, out string protocolo, out IPAddress? local, out int portaLocal,
                    out IPAddress? remoto, out int? portaRemota, out string estadoNome)) return;
            string estadoFinal = estado == "Desconhecido"
                ? protocolo.Equals("UDP", StringComparison.OrdinalIgnoreCase) ? "Datagrama" : estadoNome
                : estado;
            conexoes.Add(new ConexaoLocal(protocolo, local!, portaLocal, remoto, portaRemota, estadoFinal, pid, processo));
            nome = null;
        }
        return conexoes.GroupBy(c => (c.Protocolo, c.EnderecoLocal, c.PortaLocal, c.EnderecoRemoto, c.PortaRemota, c.IdProcesso))
            .Select(grupo => grupo.First()).OrderBy(c => c.Estado == "Escutando" ? 0 : 1)
            .ThenBy(c => c.PortaLocal).Take(1200).ToArray();
    }

    private static bool TentarLerPontoFinal(string valor, out string protocolo, out IPAddress? local,
        out int portaLocal, out IPAddress? remoto, out int? portaRemota, out string estado)
    {
        protocolo = "TCP"; local = null; portaLocal = 0; remoto = null; portaRemota = null; estado = "Desconhecido";
        string texto = valor.Trim();
        int espaco = texto.IndexOf(' ');
        if (espaco >= 0) { protocolo = texto[..espaco]; texto = texto[(espaco + 1)..]; }
        int seta = texto.IndexOf("->", StringComparison.Ordinal);
        string ladoLocal = seta >= 0 ? texto[..seta] : texto;
        string ladoRemoto = seta >= 0 ? texto[(seta + 2)..] : string.Empty;
        int parenteses = ladoLocal.IndexOf(' ');
        if (parenteses >= 0) ladoLocal = ladoLocal[..parenteses];
        if (!InterpretarEndereco(ladoLocal, out local, out portaLocal)) return false;
        if (seta >= 0 && InterpretarEndereco(ladoRemoto, out IPAddress? enderecoRemoto, out int porta))
        { remoto = enderecoRemoto; portaRemota = porta; }
        Match estadoMatch = Regex.Match(valor, @"\((?<estado>[A-Z_]+)\)");
        if (estadoMatch.Success) estado = NormalizarEstado(estadoMatch.Groups["estado"].Value);
        return true;
    }

    private static bool InterpretarEndereco(string valor, out IPAddress? endereco, out int porta)
    {
        endereco = null; porta = 0;
        string texto = valor.Trim();
        if (texto.StartsWith('*')) { endereco = IPAddress.Any; return TentarPorta(texto[1..], out porta); }
        if (texto.StartsWith('['))
        {
            int fim = texto.IndexOf(']');
            if (fim < 0 || !IPAddress.TryParse(texto[1..fim], out endereco)) return false;
            return TentarPorta(texto[(fim + 1)..], out porta);
        }
        int separador = texto.LastIndexOf(':');
        if (separador < 0 || !TentarPorta(texto[(separador + 1)..], out porta)) return false;
        string host = texto[..separador];
        if (host == "*") { endereco = IPAddress.Any; return true; }
        if (IPAddress.TryParse(host, out endereco)) return true;
        endereco = IPAddress.Any;
        return true;
    }

    private static bool TentarPorta(string texto, out int porta)
    {
        string numero = texto.TrimStart(':');
        return int.TryParse(numero, NumberStyles.Integer, CultureInfo.InvariantCulture, out porta);
    }

    private static string NormalizarEstado(string estado) => estado.ToUpperInvariant() switch
    {
        "LISTEN" => "Escutando", "ESTABLISHED" => "Estabelecida", "SYN_SENT" => "SYN_SENT",
        "CLOSE_WAIT" => "CLOSE_WAIT", "TIME_WAIT" => "TIME_WAIT", "CLOSED" => "Fechada", _ => estado
    };
}
