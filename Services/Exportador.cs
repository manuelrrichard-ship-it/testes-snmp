using System.Text;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.Services;

public static class Exportador
{

    public static string ExportarCsv(IEnumerable<RedeWifi> networks)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExportarDados, "exportacao-csv-redes-wifi");
        var sb = new StringBuilder("SSID;BSSID;RSSI_dBm;Sinal_%;Canal;Frequencia_MHz;Banda;Geracao;Seguranca;Conectada\r\n");
        foreach (var n in networks.OrderByDescending(n => n.Rssi))
        {
            sb.AppendJoin(';',
                Text(n.Ssid), Text(n.Bssid), n.Rssi, n.SignalPercent, n.Channel, n.FrequencyMhz,
                Text(n.BandLabel), Text(n.Generation), Text(n.Security), n.IsConnected ? "sim" : "não");
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    private static string Text(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0]))
            value = "'" + value;

        return value.IndexOfAny([';', '"', '\r', '\n']) >= 0
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;
    }
}
