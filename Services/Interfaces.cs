using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class ObservadorDeEnlace
{
    private sealed record EstadoDoAdaptador(string Name, OperationalStatus Status);

    private readonly Dictionary<string, EstadoDoAdaptador> _known = new();
    private bool _initialized;

    public static bool EhUsb(NetworkInterface nic) =>
        nic.Description.Contains("USB", StringComparison.OrdinalIgnoreCase)
        || nic.Name.Contains("USB", StringComparison.OrdinalIgnoreCase);

    private static bool EhVirtual(NetworkInterface nic)
    {
        string text = $"{nic.Name} {nic.Description}";
        string[] markers = ["Virtual", "VMware", "VirtualBox", "Hyper-V", "TAP-", "Loopback", "Bluetooth", "Npcap", "WAN Miniport", "vEthernet"];
        return markers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase));
    }

    private static bool EhRelevante(NetworkInterface nic) =>
        (nic.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
            or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Ethernet3Megabit
            or NetworkInterfaceType.Wireless80211)
        && !EhVirtual(nic);

    public IReadOnlyList<EventoDeEnlace> MonitorarAlteracoes()
    {
        var events = new List<EventoDeEnlace>();

        NetworkInterface[] nics;
        try { nics = NetworkInterface.GetAllNetworkInterfaces(); }
        catch { return events; }

        var seen = new HashSet<string>();
        foreach (var nic in nics.Where(EhRelevante))
        {
            seen.Add(nic.Id);
            bool usb = EhUsb(nic);
            bool wired = nic.NetworkInterfaceType != NetworkInterfaceType.Wireless80211;
            string label = usb ? "adaptador USB" : "adaptador";

            if (!_known.TryGetValue(nic.Id, out var old))
            {
                _known[nic.Id] = new EstadoDoAdaptador(nic.Name, nic.OperationalStatus);
                if (!_initialized) continue;

                events.Add(new EventoDeEnlace(DateTime.Now, nic.Name, TipoDeEventoDeEnlace.Arrived,
                    $"Novo {label}: {nic.Name} ({nic.Description})", wired, usb));
                if (nic.OperationalStatus == OperationalStatus.Up)
                    events.Add(new EventoDeEnlace(DateTime.Now, nic.Name, TipoDeEventoDeEnlace.Up,
                        $"Link ativo em {nic.Name}", wired, usb));
                continue;
            }

            if (old.Status == nic.OperationalStatus) continue;

            _known[nic.Id] = old with { Status = nic.OperationalStatus };
            bool up = nic.OperationalStatus == OperationalStatus.Up;
            events.Add(new EventoDeEnlace(DateTime.Now, nic.Name, up ? TipoDeEventoDeEnlace.Up : TipoDeEventoDeEnlace.Down,
                up ? $"Cabo/link ativo em {nic.Name}" : $"Link caiu em {nic.Name} ({nic.OperationalStatus})",
                wired, usb));
        }

        foreach (var id in _known.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            var state = _known[id];
            _known.Remove(id);
            if (_initialized)
                events.Add(new EventoDeEnlace(DateTime.Now, state.Name, TipoDeEventoDeEnlace.Removed,
                    $"Adaptador removido: {state.Name}", true, false));
        }

        _initialized = true;
        return events;
    }
}

public sealed class MonitorDeInterfaces
{
    private readonly Dictionary<string, (long Rx, long Tx, long Ts)> _previous = new();

    public IReadOnlyList<LinhaDeInterface> Ler()
    {
        var rows = new List<LinhaDeInterface>();

        NetworkInterface[] nics;
        try { nics = NetworkInterface.GetAllNetworkInterfaces(); }
        catch { return rows; }

        long now = Stopwatch.GetTimestamp();
        foreach (var nic in nics.Where(n => n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)))
        {
            string down = "—", up = "—";
            try
            {
                var stats = nic.GetIPv4Statistics();
                if (_previous.TryGetValue(nic.Id, out var prev))
                {
                    double dt = Stopwatch.GetElapsedTime(prev.Ts, now).TotalSeconds;
                    if (dt > 0)
                    {
                        down = FormatadorDeBytes.FormatarTaxa(Math.Max(0, (stats.BytesReceived - prev.Rx) * 8 / dt));
                        up = FormatadorDeBytes.FormatarTaxa(Math.Max(0, (stats.BytesSent - prev.Tx) * 8 / dt));
                    }
                }
                _previous[nic.Id] = (stats.BytesReceived, stats.BytesSent, now);
            }
            catch
            {

            }

            string ipv4 = "—";
            try
            {
                var unicast = nic.GetIPProperties().UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                if (unicast is not null) ipv4 = $"{unicast.Address}/{unicast.PrefixLength}";
            }
            catch
            {

            }

            string mac = string.Join(':', nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));
            string speed = nic.Speed is > 0 and < long.MaxValue ? FormatadorDeBytes.FormatarTaxa(nic.Speed) : "—";

            rows.Add(new LinhaDeInterface(
                nic.Name,
                nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : nic.NetworkInterfaceType.ToString(),
                NomeDoEstado(nic.OperationalStatus),
                speed,
                ipv4,
                mac.Length == 0 ? "—" : mac,
                down,
                up,
                ObservadorDeEnlace.EhUsb(nic),
                nic.OperationalStatus == OperationalStatus.Up,
                nic.Id));
        }

        return rows.OrderByDescending(r => r.IsUp).ThenBy(r => r.Name).ToList();
    }

    private static string NomeDoEstado(OperationalStatus status) => status switch
    {
        OperationalStatus.Up => "Conectado",
        OperationalStatus.Down => "Sem link",
        OperationalStatus.NotPresent => "Ausente",
        OperationalStatus.LowerLayerDown => "Camada inferior caída",
        OperationalStatus.Dormant => "Inativo",
        _ => status.ToString()
    };
}
