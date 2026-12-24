using CommunityToolkit.Mvvm.ComponentModel;

namespace Netgatewaysaver.Models;

public enum FaixaWifi { Unknown, Ghz24, Ghz5, Ghz6 }

public sealed record EstadoDaRedeWifi(
    string Bssid,
    string Ssid,
    int Rssi,
    int Channel,
    int FrequencyMhz,
    string Generation,
    string Security,
    bool IsConnectedSsid);

public partial class RedeWifi : ObservableObject
{
    public required string Bssid { get; init; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(DisplaySsid))]
    private string _ssid = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(QualityLabel))]
    private int _rssi = -100;

    [ObservableProperty] private int _signalPercent;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))]
    private int _channel;

    [ObservableProperty] private int _frequencyMhz;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(BandLabel)), NotifyPropertyChangedFor(nameof(Summary))]
    private FaixaWifi _band;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))]
    private string _generation = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))]
    private string _security = "";

    [ObservableProperty] private bool _isConnected;

    [ObservableProperty] private int _missedScans;

    public string DisplaySsid => string.IsNullOrWhiteSpace(Ssid) ? "(rede oculta)" : Ssid;

    public string BandLabel => Band switch
    {
        FaixaWifi.Ghz24 => "2,4 GHz",
        FaixaWifi.Ghz5 => "5 GHz",
        FaixaWifi.Ghz6 => "6 GHz",
        _ => "?"
    };

    public string QualityLabel => Rssi switch
    {
        >= -50 => "Excelente",
        >= -60 => "Boa",
        >= -70 => "Razoável",
        >= -80 => "Fraca",
        _ => "Muito fraca"
    };

    public string Summary => $"{BandLabel}, canal {Channel}, {Generation}, {Security}";

    public void AplicarEstado(EstadoDaRedeWifi s)
    {
        Ssid = s.Ssid;
        Rssi = s.Rssi;
        SignalPercent = Math.Clamp(2 * (s.Rssi + 100), 0, 100);
        Channel = s.Channel;
        FrequencyMhz = s.FrequencyMhz;
        Band = ObterFaixa(s.FrequencyMhz);
        Generation = s.Generation;
        Security = s.Security;
        MissedScans = 0;
    }

    public static FaixaWifi ObterFaixa(int mhz) => mhz switch
    {
        >= 5925 => FaixaWifi.Ghz6,
        >= 4900 => FaixaWifi.Ghz5,
        >= 2400 => FaixaWifi.Ghz24,
        _ => FaixaWifi.Unknown
    };
}
