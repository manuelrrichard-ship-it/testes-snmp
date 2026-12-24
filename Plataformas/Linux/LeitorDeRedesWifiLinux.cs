using System.Globalization;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Plataformas.Linux;

public sealed partial class LeitorDeRedesWifiLinux : ILeitorDeRedesWifi
{
    public async Task<IReadOnlyList<EstadoDaRedeWifi>> ConsultarAsync(CancellationToken cancellationToken)
    {
        ExigirLinux();
        string? nmcli = ExecucaoDeComandosLinux.Localizar("nmcli");
        if (nmcli is null)
            throw new InvalidOperationException("NetworkManager/nmcli não foi encontrado. Instale e habilite o NetworkManager para consultar redes Wi-Fi.");

        var resultado = await ExecucaoDeComandosLinux.ExecutarAsync(
            nmcli,
            ["--terse", "--escape", "yes", "--fields", "IN-USE,SSID,BSSID,SIGNAL,CHAN,FREQ,SECURITY", "device", "wifi", "list", "--rescan", "yes"],
            cancellationToken: cancellationToken,
            tempoLimiteMs: 15000).ConfigureAwait(false);
        bool temFrequencia = resultado.Codigo == 0;
        if (!temFrequencia)
        {
            resultado = await ExecucaoDeComandosLinux.ExecutarAsync(
                nmcli,
                ["--terse", "--escape", "yes", "--fields", "IN-USE,SSID,BSSID,SIGNAL,CHAN,SECURITY", "device", "wifi", "list"],
                cancellationToken: cancellationToken,
                tempoLimiteMs: 15000).ConfigureAwait(false);
        }

        if (resultado.Codigo != 0)
            throw new InvalidOperationException($"NetworkManager não conseguiu consultar as redes Wi-Fi: {resultado.Erro.Trim()}");

        var redes = new List<EstadoDaRedeWifi>();
        foreach (string linha in resultado.Saida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] campos = SepararCampos(linha);
            if (campos.Length < (temFrequencia ? 7 : 6)) continue;

            string ssid = campos[1];
            string bssid = campos[2];
            if (string.IsNullOrWhiteSpace(bssid) || bssid == "--") continue;

            _ = int.TryParse(campos[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int sinal);
            _ = int.TryParse(campos[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int canal);
            int frequencia = temFrequencia ? LerFrequencia(campos[5], canal) : LerFrequencia(string.Empty, canal);
            string seguranca = NormalizarSeguranca(campos[temFrequencia ? 6 : 5]);
            redes.Add(new EstadoDaRedeWifi(
                bssid,
                ssid,
                Math.Clamp((int)Math.Round(sinal * 0.6 - 100), -100, -40),
                canal,
                frequencia,
                ObterGeracao(frequencia),
                seguranca,
                campos[0] == "*") );
        }

        return redes
            .GroupBy(rede => rede.Bssid, StringComparer.OrdinalIgnoreCase)
            .Select(grupo => grupo.OrderByDescending(rede => rede.Rssi).First())
            .OrderByDescending(rede => rede.Rssi)
            .ToArray();
    }

    private static string[] SepararCampos(string linha)
    {
        var campos = new List<string>();
        var atual = new System.Text.StringBuilder();
        bool escape = false;
        foreach (char caractere in linha)
        {
            if (escape) { atual.Append(caractere); escape = false; }
            else if (caractere == '\\') escape = true;
            else if (caractere == ':') { campos.Add(atual.ToString()); atual.Clear(); }
            else atual.Append(caractere);
        }
        if (escape) atual.Append('\\');
        campos.Add(atual.ToString());
        return campos.ToArray();
    }

    private static int LerFrequencia(string valor, int canal)
    {
        if (int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mhz) && mhz > 0)
            return mhz;
        if (canal is >= 1 and <= 14) return canal == 14 ? 2484 : 2407 + 5 * canal;
        if (canal > 0) return 5000 + 5 * canal;
        return 0;
    }

    private static string NormalizarSeguranca(string valor)
    {
        if (string.IsNullOrWhiteSpace(valor) || valor == "--") return "Aberta";
        string texto = valor.ToUpperInvariant();
        if (texto.Contains("SAE")) return "WPA3-Pessoal";
        if (texto.Contains("WPA3")) return "WPA3";
        if (texto.Contains("WPA2")) return "WPA2";
        if (texto.Contains("WPA")) return "WPA";
        if (texto.Contains("WEP")) return "WEP";
        return valor;
    }

    private static string ObterGeracao(int frequencia) => frequencia switch
    {
        >= 5925 => "Wi-Fi 6E/7 (geração exata não informada pelo NetworkManager)",
        >= 4900 => "Wi-Fi 5/6 (geração exata não informada pelo NetworkManager)",
        >= 2400 => "Wi-Fi 4 ou anterior (geração exata não informada pelo NetworkManager)",
        _ => "Desconhecida"
    };

    private static void ExigirLinux()
    {
        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Este provedor utiliza NetworkManager no Linux.");
    }
}
