using System.Diagnostics;
using System.Globalization;
using System.Net;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.Linux;

public sealed class LeitorDePortasLocaisLinux : ILeitorDePortasLocais
{
    private static readonly string[] Arquivos = ["/proc/net/tcp", "/proc/net/tcp6", "/proc/net/udp", "/proc/net/udp6"];

    public IReadOnlyList<ConexaoLocal> Consultar()
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("O leitor de sockets usa /proc/net no Linux.");
        var processosPorInode = ObterProcessosPorInode();
        var conexoes = new List<ConexaoLocal>();
        foreach (string arquivo in Arquivos)
        {
            if (!File.Exists(arquivo)) continue;
            bool tcp = arquivo.Contains("tcp", StringComparison.Ordinal);
            foreach (string linha in File.ReadLines(arquivo).Skip(1))
            {
                string[] campos = linha.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (campos.Length < 10) continue;
                if (!TentarLerPontoFinal(campos[1], out IPAddress? local, out int portaLocal)
                    || !TentarLerPontoFinal(campos[2], out IPAddress? remoto, out int portaRemota)) continue;
                string estado = tcp ? EstadoTcp(campos[3]) : "Datagrama";
                string inode = campos[9];
                (int? pid, string? nome) = processosPorInode.GetValueOrDefault(inode);
                bool semDestino = portaRemota == 0 && (remoto!.Equals(IPAddress.Any) || remoto.Equals(IPAddress.IPv6Any));
                bool semRemoto = (tcp && estado == "Escutando") || semDestino;
                conexoes.Add(new ConexaoLocal(tcp ? "TCP" : "UDP", local!, portaLocal,
                    semRemoto ? null : remoto,
                    semRemoto ? null : portaRemota,
                    estado, pid, nome));
            }
        }
        return conexoes.OrderBy(c => c.Estado == "Escutando" ? 0 : 1)
            .ThenBy(c => c.PortaLocal).Take(1200).ToArray();
    }

    private static Dictionary<string, (int? Pid, string? Nome)> ObterProcessosPorInode()
    {
        var resultado = new Dictionary<string, (int?, string?)>(StringComparer.Ordinal);
        foreach (string pasta in Directory.EnumerateDirectories("/proc"))
        {
            string nomePasta = Path.GetFileName(pasta);
            if (!int.TryParse(nomePasta, NumberStyles.None, CultureInfo.InvariantCulture, out int pid)) continue;
            string? nome = null;
            try { nome = File.ReadAllText(Path.Combine(pasta, "comm")).Trim(); } catch { }
            string descritores = Path.Combine(pasta, "fd");
            try
            {
                foreach (string fd in Directory.EnumerateFileSystemEntries(descritores))
                {
                    try
                    {
                        string destino = new FileInfo(fd).LinkTarget ?? string.Empty;
                        if (destino.StartsWith("socket:[", StringComparison.Ordinal)
                            && destino.EndsWith(']'))
                        {
                            string inode = destino[8..^1];
                            resultado.TryAdd(inode, (pid, nome));
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }
        return resultado;
    }

    private static bool TentarLerPontoFinal(string valor, out IPAddress? endereco, out int porta)
    {
        endereco = null;
        porta = 0;
        string[] partes = valor.Split(':');
        if (partes.Length != 2 || !int.TryParse(partes[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out porta)) return false;
        string hexadecimal = partes[0];
        try
        {
            byte[] bytes = Convert.FromHexString(hexadecimal);
            if (bytes.Length == 4) Array.Reverse(bytes);
            else if (bytes.Length == 16)
                for (int indice = 0; indice < 16; indice += 4) Array.Reverse(bytes, indice, 4);
            else return false;
            endereco = new IPAddress(bytes);
            return true;
        }
        catch (FormatException) { return false; }
    }

    private static string EstadoTcp(string estado) => estado.ToUpperInvariant() switch
    {
        "01" => "Estabelecida", "02" => "SYN_SENT", "03" => "SYN_RECEIVED",
        "04" => "FIN_WAIT_1", "05" => "FIN_WAIT_2", "06" => "TIME_WAIT",
        "07" => "Fechada", "08" => "CLOSE_WAIT", "09" => "LAST_ACK",
        "0A" => "Escutando", "0B" => "CLOSING", _ => estado
    };
}
