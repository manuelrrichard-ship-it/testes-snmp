using System.Text.Json;
using System.Text.RegularExpressions;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Plataformas.MacOS;

public sealed partial class LeitorDeRedesWifiMacOS : ILeitorDeRedesWifi
{
    [GeneratedRegex(@"^-?(\d+)|(?<!\d)-?\d+", RegexOptions.CultureInvariant)]
    private static partial Regex Numero();

    public async Task<IReadOnlyList<EstadoDaRedeWifi>> ConsultarAsync(CancellationToken cancellationToken)
    {
        const string utilitario = "/usr/sbin/system_profiler";
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        if (!File.Exists(utilitario)) throw new FileNotFoundException("system_profiler indisponível.");
        var resultado = await ExecucaoDeComandosMacOS.ExecutarAsync(utilitario, ["SPAirPortDataType", "-json"],
            cancellationToken: cancellationToken, tempoLimiteMs: 30000).ConfigureAwait(false);
        if (resultado.Codigo != 0) throw new IOException("Não foi possível consultar a rede Wi-Fi.");
        using var documento = JsonDocument.Parse(resultado.Saida);
        var redes = new List<EstadoDaRedeWifi>();
        Percorrer(documento.RootElement, redes, false);
        return redes.GroupBy(x => x.Bssid, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.IsConnectedSsid).ThenByDescending(x => x.Rssi).First())
            .OrderByDescending(x => x.Rssi).ToArray();
    }

    private static void Percorrer(JsonElement item, List<EstadoDaRedeWifi> redes, bool atual)
    {
        if (item.ValueKind == JsonValueKind.Array)
        {
            foreach (var filho in item.EnumerateArray()) Percorrer(filho, redes, atual);
            return;
        }
        if (item.ValueKind != JsonValueKind.Object) return;
        string Ler(params string[] nomes)
        {
            foreach (var nome in nomes)
                if (item.TryGetProperty(nome, out var campo) && campo.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                    return campo.ToString();
            return "";
        }
        string mac = Ler("spairport_network_bssid", "spairport_bssid", "bssid");
        if (mac.Split(':') is { Length: 6 } partes && partes.All(p => p.Length == 2 && p.All(char.IsAsciiHexDigit))
            && int.TryParse(Numero().Match(Ler("spairport_signal_noise", "spairport_signal", "signal")).Value, out int rssi)
            && rssi is < 0 and >= -127)
        {
            string faixa = Ler("spairport_network_channel", "spairport_channel", "channel").Replace(" ", "").ToUpperInvariant();
            int.TryParse(Numero().Match(faixa).Value, out int canal);
            int mhz = canal switch
            {
                <= 0 => 0,
                2 when faixa.Contains("6GHZ") => 5935,
                <= 233 when faixa.Contains("6GHZ") => 5950 + 5 * canal,
                >= 1 and <= 13 => 2407 + 5 * canal,
                14 => 2484,
                >= 32 and <= 177 => 5000 + 5 * canal,
                >= 182 and <= 196 => 4000 + 5 * canal,
                _ => 0
            };
            redes.Add(new(mac, Ler("_name", "spairport_network_name", "spairport_ssid", "ssid"), rssi, canal, mhz,
                Ler("spairport_network_phymode", "spairport_phymode"), Ler("spairport_security_mode", "spairport_network_security", "security"), atual));
        }
        foreach (var campo in item.EnumerateObject())
            Percorrer(campo.Value, redes, campo.Name is "spairport_current_network" or "spairport_current_network_information");
    }
}
