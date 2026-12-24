using ManagedNativeWifi;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class LeitorDeRedesWifi : ILeitorDeRedesWifi
{
    public async Task<IReadOnlyList<EstadoDaRedeWifi>> ConsultarAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("A coleta Wi-Fi desta versão usa a Native Wi-Fi API do Windows. O adaptador Linux/macOS será fornecido pelo respectivo host multiplataforma.");

        await NativeWifi.ScanNetworksAsync(TimeSpan.FromSeconds(4), ct).ConfigureAwait(false);
        return await Task.Run(LerRedes, ct).ConfigureAwait(false);
    }

    private static IReadOnlyList<EstadoDaRedeWifi> LerRedes()
    {
        var security = NativeWifi.EnumerateAvailableNetworks()
            .GroupBy(a => a.Ssid.ToString())
            .ToDictionary(
                g => g.Key,
                g => ObterRotuloDeSeguranca(g.First().IsSecurityEnabled, g.First().AuthenticationAlgorithm.ToString()));

        var connected = NativeWifi.EnumerateConnectedNetworkSsids()
            .Select(s => s.ToString())
            .ToHashSet();

        var result = new List<EstadoDaRedeWifi>();
        foreach (var bss in NativeWifi.EnumerateBssNetworks())
        {
            var ssid = bss.Ssid.ToString();
            result.Add(new EstadoDaRedeWifi(
                Bssid: bss.Bssid.ToString(),
                Ssid: ssid,
                Rssi: bss.Rssi,
                Channel: bss.Channel,
                FrequencyMhz: ObterFrequencia(bss, bss.Channel),
                Generation: ObterGeracao(bss.PhyType.ToString()),
                Security: security.GetValueOrDefault(ssid, "Desconhecida"),
                IsConnectedSsid: ssid.Length > 0 && connected.Contains(ssid)));
        }
        return result;
    }

    private static int ObterFrequencia(object bss, int channel)
    {
        try
        {
            var type = bss.GetType();

            if (type.GetProperty("Frequency")?.GetValue(bss) is { } raw)
            {
                int value = Convert.ToInt32(raw, System.Globalization.CultureInfo.InvariantCulture);
                if (value > 100_000) return value / 1000;
                if (value > 0) return value;
            }

            double band = type.GetProperty("Band")?.GetValue(bss) is { } b ? Convert.ToDouble(b, System.Globalization.CultureInfo.InvariantCulture) : 0;
            return ConverterCanal(channel, band);
        }
        catch
        {
            return ConverterCanal(channel, 0);
        }
    }

    private static int ConverterCanal(int channel, double bandGhz)
    {
        if (channel <= 0) return 0;
        if (bandGhz >= 5.9) return 5950 + 5 * channel;
        if (bandGhz >= 4.9) return 5000 + 5 * channel;
        if (bandGhz >= 2.4 || channel <= 14)
            return channel == 14 ? 2484 : 2407 + 5 * channel;
        return 5000 + 5 * channel;
    }

    private static string ObterGeracao(string phy) => phy.ToLowerInvariant() switch
    {
        "eht" => "Wi-Fi 7",
        "he" => "Wi-Fi 6",
        "vht" => "Wi-Fi 5",
        "ht" => "Wi-Fi 4",
        "erp" or "ofdm" or "hrdsss" or "dsss" or "fhss" => "Legado",
        _ => phy
    };

    private static string ObterRotuloDeSeguranca(bool enabled, string algorithm)
    {
        if (!enabled) return "Aberta";
        var a = algorithm.ToUpperInvariant();
        if (a.Contains("OWE")) return "Enhanced Open";
        if (a.Contains("SAE")) return "WPA3-Pessoal";
        if (a.Contains("WPA3")) return "WPA3-Corporativa";
        if (a.Contains("RSNA_PSK")) return "WPA2-Pessoal";
        if (a.Contains("RSNA")) return "WPA2-Corporativa";
        if (a.Contains("WPA_PSK")) return "WPA-Pessoal";
        if (a.Contains("WPA")) return "WPA-Corporativa";
        if (a.Contains("SHAREDKEY") || a.Contains("OPEN")) return "WEP";
        return algorithm;
    }
}
