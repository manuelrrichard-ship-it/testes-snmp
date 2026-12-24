using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Plataformas.MacOS;

public sealed partial class LeitorDeRedesWifiMacOS : ILeitorDeRedesWifi
{
    private const string SystemProfiler = "/usr/sbin/system_profiler";

    public async Task<IReadOnlyList<EstadoDaRedeWifi>> ConsultarAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Este provedor utiliza os serviços AirPort do macOS.");
        if (!File.Exists(SystemProfiler)) throw new InvalidOperationException("system_profiler não está disponível neste macOS.");

        var resultado = await ExecucaoDeComandosMacOS.ExecutarAsync(
            SystemProfiler, ["SPAirPortDataType", "-json"], cancellationToken: cancellationToken, tempoLimiteMs: 30000)
            .ConfigureAwait(false);
        if (resultado.Codigo != 0)
            throw new InvalidOperationException($"Não foi possível consultar o subsistema AirPort: {resultado.Erro.Trim()}");

        using JsonDocument documento = JsonDocument.Parse(resultado.Saida);
        var redes = new List<EstadoDaRedeWifi>();
        Percorrer(documento.RootElement, redes);
        return redes.GroupBy(rede => rede.Bssid, StringComparer.OrdinalIgnoreCase)
            .Select(grupo => grupo.OrderByDescending(rede => rede.Rssi).First())
            .OrderByDescending(rede => rede.Rssi).ToArray();
    }

    private static void Percorrer(JsonElement elemento, List<EstadoDaRedeWifi> redes)
    {
        if (elemento.ValueKind == JsonValueKind.Object)
        {
            if (TentarLerRede(elemento, out EstadoDaRedeWifi? rede)) redes.Add(rede!);
            foreach (JsonProperty propriedade in elemento.EnumerateObject())
                if (propriedade.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    Percorrer(propriedade.Value, redes);
        }
        else if (elemento.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in elemento.EnumerateArray()) Percorrer(item, redes);
        }
    }

    private static bool TentarLerRede(JsonElement item, out EstadoDaRedeWifi? rede)
    {
        rede = null;
        string bssid = ObterTexto(item, "spairport_network_bssid", "spairport_bssid", "bssid");
        if (string.IsNullOrWhiteSpace(bssid) || !bssid.Contains(':')) return false;
        string ssid = ObterTexto(item, "_name", "spairport_network_name", "spairport_ssid", "ssid");
        string canalTexto = ObterTexto(item, "spairport_network_channel", "spairport_channel", "channel");
        Match canalMatch = Regex.Match(canalTexto, @"\d+");
        int canal = canalMatch.Success && int.TryParse(canalMatch.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int numero) ? numero : 0;
        string sinalTexto = ObterTexto(item, "spairport_signal_noise", "spairport_signal", "signal");
        Match rssiMatch = Regex.Match(sinalTexto, @"-\d+");
        int rssi = rssiMatch.Success && int.TryParse(rssiMatch.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor) ? valor : -100;
        int frequencia = canalTexto.Contains("6GHz", StringComparison.OrdinalIgnoreCase)
            || canalTexto.Contains("6 GHz", StringComparison.OrdinalIgnoreCase)
            ? 5950 + 5 * canal
            : canalTexto.Contains("5GHz", StringComparison.OrdinalIgnoreCase)
                || canalTexto.Contains("5 GHz", StringComparison.OrdinalIgnoreCase)
                ? 5000 + 5 * canal
                : canal switch
                {
                    1..13 => 2407 + 5 * canal,
                    14 => 2484,
                    32..196 => 5000 + 5 * canal,
                    _ => 0
                };
        string seguranca = ObterTexto(item, "spairport_security_mode", "spairport_network_security", "security");
        if (string.IsNullOrWhiteSpace(seguranca)) seguranca = "Desconhecida";
        bool conectada = item.TryGetProperty("spairport_current_network", out _)
            || item.TryGetProperty("spairport_current_network_information", out _);
        rede = new EstadoDaRedeWifi(bssid, ssid, Math.Clamp(rssi, -100, -1), canal, frequencia,
            ObterGeracao(ObterTexto(item, "spairport_network_phymode", "spairport_phymode")),
            NormalizarSeguranca(seguranca), conectada);
        return true;
    }

    private static string ObterTexto(JsonElement item, params string[] nomes)
    {
        foreach (string nome in nomes)
            if (item.TryGetProperty(nome, out JsonElement valor))
            {
                if (valor.ValueKind == JsonValueKind.String) return valor.GetString() ?? string.Empty;
                if (valor.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False) return valor.ToString();
            }
        return string.Empty;
    }

    private static string ObterGeracao(string modo)
    {
        string texto = modo.ToUpperInvariant();
        if (texto.Contains("802.11BE")) return "Wi-Fi 7";
        if (texto.Contains("802.11AX")) return "Wi-Fi 6/6E";
        if (texto.Contains("802.11AC")) return "Wi-Fi 5";
        if (texto.Contains("802.11N")) return "Wi-Fi 4";
        return string.IsNullOrWhiteSpace(modo) ? "Desconhecida" : modo;
    }

    private static string NormalizarSeguranca(string seguranca)
    {
        string texto = seguranca.ToUpperInvariant();
        if (texto.Contains("WPA3")) return "WPA3";
        if (texto.Contains("WPA2")) return "WPA2";
        if (texto.Contains("WPA")) return "WPA";
        if (texto.Contains("WEP")) return "WEP";
        if (texto.Contains("NONE") || texto.Contains("OPEN")) return "Aberta";
        return seguranca;
    }
}
