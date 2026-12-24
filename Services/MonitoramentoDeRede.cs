using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class SerieDeslizante(int capacity = 60)
{
    private readonly Queue<double> _items = new();

    public void Adicionar(double value)
    {
        _items.Enqueue(value);
        while (_items.Count > capacity) _items.Dequeue();
    }

    public double[] ToArray() => _items.ToArray();

    public EstatisticasDeLatencia Stats()
    {
        var all = _items.ToArray();
        var ok = all.Where(v => !double.IsNaN(v)).ToArray();
        if (all.Length == 0) return EstatisticasDeLatencia.Empty;

        double? avg = ok.Length > 0 ? ok.Average() : null;
        double? min = ok.Length > 0 ? ok.Min() : null;
        double? max = ok.Length > 0 ? ok.Max() : null;

        double? jitter = ok.Length > 1
            ? Enumerable.Range(1, ok.Length - 1).Average(i => Math.Abs(ok[i] - ok[i - 1]))
            : null;

        double loss = 100.0 * (all.Length - ok.Length) / all.Length;
        return new EstatisticasDeLatencia(avg, min, max, jitter, loss, all.Length);
    }
}

public static class SondaDeLatencia
{

    public static async Task<double> TestarPingAsync(IPAddress address, int timeoutMs = 1000)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(address, timeoutMs).ConfigureAwait(false);
            return reply.Status == IPStatus.Success ? reply.RoundtripTime : double.NaN;
        }
        catch
        {
            return double.NaN;
        }
    }
}

public sealed record InformacaoDeAdaptador(
    string Name,
    string Description,
    IPAddress? Gateway,
    bool IsWireless,
    long SpeedMbps,
    IPAddress? LocalIp,
    int PrefixLength,
    string Mac,
    IReadOnlyList<IPAddress> Dns);

public sealed record AmostraDeAdaptador(InformacaoDeAdaptador Info, string Id, long BytesReceived, long BytesSent);

public static class InformacoesDaRede
{

    public static AmostraDeAdaptador? Ler()
    {
        try
        {
            var best = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                            && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(n => (Nic: n, Gateway: n.GetIPProperties().GatewayAddresses
                    .Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))))
                .Where(x => x.Gateway is not null)
                .OrderByDescending(x => x.Nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                .FirstOrDefault();

            if (best.Nic is null) return null;

            var stats = best.Nic.GetIPv4Statistics();
            var props = best.Nic.GetIPProperties();
            var unicast = props.UnicastAddresses
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
            var mac = string.Join(':', best.Nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));
            var dns = props.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToList();

            var info = new InformacaoDeAdaptador(
                best.Nic.Name,
                best.Nic.Description,
                best.Gateway,
                best.Nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
                best.Nic.Speed / 1_000_000,
                unicast?.Address,
                unicast?.PrefixLength ?? 0,
                mac,
                dns);

            return new AmostraDeAdaptador(info, best.Nic.Id, stats.BytesReceived, stats.BytesSent);
        }
        catch
        {
            return null;
        }
    }
}

public sealed class AmostradorDeVazao
{
    private string? _id;
    private long _rx, _tx, _t;

    public (double Down, double Up) Atualizar(AmostraDeAdaptador? sample)
    {
        if (sample is null)
        {
            _id = null;
            return (0, 0);
        }

        long now = Stopwatch.GetTimestamp();
        if (_id != sample.Id)
        {
            _id = sample.Id;
            (_rx, _tx, _t) = (sample.BytesReceived, sample.BytesSent, now);
            return (0, 0);
        }

        double dt = Stopwatch.GetElapsedTime(_t, now).TotalSeconds;
        double down = 0, up = 0;
        if (dt > 0)
        {
            down = Math.Max(0, (sample.BytesReceived - _rx) * 8 / 1e6 / dt);
            up = Math.Max(0, (sample.BytesSent - _tx) * 8 / 1e6 / dt);
        }

        (_rx, _tx, _t) = (sample.BytesReceived, sample.BytesSent, now);
        return (down, up);
    }
}
