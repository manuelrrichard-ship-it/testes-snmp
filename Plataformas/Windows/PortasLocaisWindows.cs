using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public static class PortasLocais
{
    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;
    private const int UdpTableOwnerPid = 1;
    private const uint ErrorInsufficientBuffer = 122;

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);

    public static IReadOnlyList<ConexaoLocalExibida> Ler()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("A leitura de PID e portas locais desta versão usa a IP Helper API do Windows. Uma implementação nativa por sistema operacional ainda é necessária.");

        var rows = new List<ConexaoLocalExibida>();
        var processes = new Dictionary<int, string>();

        try { LerConexoesTcp(rows, processes); } catch {                     }
        try { LerConexoesUdp(rows, processes); } catch {                                   }

        return rows
            .OrderBy(r => r.State == "Escutando" ? 0 : 1)
            .ThenBy(r => r.State == "Estabelecida" ? 0 : 1)
            .ThenBy(r => ExtrairPorta(r.Local))
            .Take(800)
            .ToList();
    }

    private static void LerConexoesTcp(List<ConexaoLocalExibida> rows, Dictionary<int, string> processes)
    {
        int size = 0;
        uint status = GetExtendedTcpTable(IntPtr.Zero, ref size, true, AfInet, TcpTableOwnerPidAll, 0);
        if (status != ErrorInsufficientBuffer && status != 0) return;
        if (size <= 0) return;

        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, true, AfInet, TcpTableOwnerPidAll, 0) != 0) return;

            int count = Marshal.ReadInt32(buffer);
            IntPtr row = buffer + 4;
            for (int i = 0; i < count; i++, row += 24)
            {
                int state = Marshal.ReadInt32(row, 0);
                uint localAddress = (uint)Marshal.ReadInt32(row, 4);
                int localPort = InverterPorta(Marshal.ReadInt32(row, 8));
                uint remoteAddress = (uint)Marshal.ReadInt32(row, 12);
                int remotePort = InverterPorta(Marshal.ReadInt32(row, 16));
                int pid = Marshal.ReadInt32(row, 20);

                bool listening = state == 2;
                rows.Add(new ConexaoLocalExibida(
                    "TCP",
                    $"{FormatarEndereco(localAddress)}:{localPort}",
                    listening ? "—" : $"{FormatarEndereco(remoteAddress)}:{remotePort}",
                    NomeDoEstadoDaConexao(state),
                    ObterNomeProcesso(pid, processes),
                    pid));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void LerConexoesUdp(List<ConexaoLocalExibida> rows, Dictionary<int, string> processes)
    {
        int size = 0;
        uint status = GetExtendedUdpTable(IntPtr.Zero, ref size, true, AfInet, UdpTableOwnerPid, 0);
        if (status != ErrorInsufficientBuffer && status != 0) return;
        if (size <= 0) return;

        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedUdpTable(buffer, ref size, true, AfInet, UdpTableOwnerPid, 0) != 0) return;

            int count = Marshal.ReadInt32(buffer);
            IntPtr row = buffer + 4;
            for (int i = 0; i < count; i++, row += 12)
            {
                uint localAddress = (uint)Marshal.ReadInt32(row, 0);
                int localPort = InverterPorta(Marshal.ReadInt32(row, 4));
                int pid = Marshal.ReadInt32(row, 8);

                rows.Add(new ConexaoLocalExibida("UDP", $"{FormatarEndereco(localAddress)}:{localPort}", "—", "Escutando",
                    ObterNomeProcesso(pid, processes), pid));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static int InverterPorta(int raw) => ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);

    private static string FormatarEndereco(uint raw) => new IPAddress(raw).ToString();

    private static int ExtrairPorta(string endpoint)
    {
        int i = endpoint.LastIndexOf(':');
        return i >= 0 && int.TryParse(endpoint[(i + 1)..], out int port) ? port : 0;
    }

    private static string ObterNomeProcesso(int pid, Dictionary<int, string> cache)
    {
        if (cache.TryGetValue(pid, out var cached)) return cached;

        string name = pid switch { 0 => "Sistema", 4 => "System", _ => "—" };
        if (pid > 4)
        {
            try { name = Process.GetProcessById(pid).ProcessName; }
            catch {                                           }
        }

        cache[pid] = name;
        return name;
    }

    private static string NomeDoEstadoDaConexao(int state) => state switch
    {
        1 => "Fechada",
        2 => "Escutando",
        3 => "SYN_SENT",
        4 => "SYN_RECEIVED",
        5 => "Estabelecida",
        6 => "FIN_WAIT_1",
        7 => "FIN_WAIT_2",
        8 => "CLOSE_WAIT",
        9 => "CLOSING",
        10 => "LAST_ACK",
        11 => "TIME_WAIT",
        12 => "DELETE_TCB",
        _ => state.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };
}


public sealed class LeitorDePortasLocaisWindows : ILeitorDePortasLocais
{
    public IReadOnlyList<ConexaoLocal> Consultar()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("A consulta de portas locais desta implementação utiliza a IP Helper API do Windows.");

        var conexoes = new List<ConexaoLocal>();
        foreach (var item in PortasLocais.Ler())
        {
            if (!TentarInterpretarPontoFinal(item.Local, out var enderecoLocal, out int portaLocal))
                continue;

            IPAddress? enderecoRemoto = null;
            int? portaRemota = null;
            if (TentarInterpretarPontoFinal(item.Remote, out var endereco, out int porta))
            {
                enderecoRemoto = endereco;
                portaRemota = porta;
            }

            conexoes.Add(new ConexaoLocal(
                item.Protocol,
                enderecoLocal,
                portaLocal,
                enderecoRemoto,
                portaRemota,
                item.State,
                item.ProcessId,
                item.Process));
        }

        return conexoes;
    }

    private static bool TentarInterpretarPontoFinal(string valor, out IPAddress endereco, out int porta)
    {
        endereco = IPAddress.None;
        porta = 0;
        int separador = valor.LastIndexOf(':');
        if (separador <= 0 || separador == valor.Length - 1)
            return false;

        if (!IPAddress.TryParse(valor[..separador], out var enderecoInterpretado)
            || enderecoInterpretado is null
            || !int.TryParse(valor[(separador + 1)..], out int portaInterpretada)
            || portaInterpretada is < 0 or > 65535)
            return false;

        endereco = enderecoInterpretado;
        porta = portaInterpretada;
        return true;
    }
}
