using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal : ObservableObject
{
    private static readonly int[] Intervals = [5, 10, 30];
    private static readonly IPAddress InternetTarget = IPAddress.Parse("1.1.1.1");

    private readonly ILeitorDeRedesWifi _scanner;
    private readonly ILeitorDePortasLocais _leitorDePortasLocais;
    private readonly IVerificadorDePermissoesElevadas _verificadorDePermissoes;
    private readonly ServicoDeTesteDeVelocidade _speed = new();
    private readonly AmostradorDeVazao _sampler = new();
    private readonly SerieDeslizante _gatewaySeries = new();
    private readonly SerieDeslizante _internetSeries = new();
    private readonly SerieDeslizante _signalHistory = new();
    private readonly SerieDeslizante _downHistory = new();
    private readonly SemaphoreSlim _scanNow = new(0, 1);
    private readonly Dictionary<string, RedeWifi> _byBssid = new();
    private readonly List<double> _loadedRtt = [];

    private CancellationTokenSource? _cts;
    private bool _underLoad;
    private bool _bandChosen;
    private bool _hasGateway;

    public ModeloDeVisaoPrincipal() : this(
        new LeitorDeRedesWifi(),
        new LeitorDePortasLocaisWindows(),
        new VerificadorDePermissoesDaPlataforma())
    {
    }

    public ModeloDeVisaoPrincipal(ILeitorDeRedesWifi leitorDeRedesWifi)
        : this(leitorDeRedesWifi, new LeitorDePortasLocaisWindows(), new VerificadorDePermissoesDaPlataforma())
    {
    }

    public ModeloDeVisaoPrincipal(
        ILeitorDeRedesWifi leitorDeRedesWifi,
        ILeitorDePortasLocais leitorDePortasLocais,
        IVerificadorDePermissoesElevadas verificadorDePermissoes)
    {
        _scanner = leitorDeRedesWifi ?? throw new ArgumentNullException(nameof(leitorDeRedesWifi));
        _leitorDePortasLocais = leitorDePortasLocais ?? throw new ArgumentNullException(nameof(leitorDePortasLocais));
        _verificadorDePermissoes = verificadorDePermissoes ?? throw new ArgumentNullException(nameof(verificadorDePermissoes));
        var view = CollectionViewSource.GetDefaultView(Networks);
        view.Filter = FiltrarRede;
        view.SortDescriptions.Add(new SortDescription(nameof(RedeWifi.Rssi), ListSortDirection.Descending));
        if (view is ICollectionViewLiveShaping live && live.CanChangeLiveSorting)
        {
            live.IsLiveSorting = true;
            live.LiveSortingProperties.Add(nameof(RedeWifi.Rssi));
        }
        NetworksView = view;
        IsAdmin = _verificadorDePermissoes.EstaElevado();
    }

    public ObservableCollection<RedeWifi> Networks { get; } = [];
    public ICollectionView NetworksView { get; }

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _bandFilterIndex;
    [ObservableProperty] private int _intervalIndex = 1;

    [ObservableProperty] private RedeWifi? _connected;
    [ObservableProperty] private int _healthScore = 100;
    [ObservableProperty] private string _healthLabel = "Medindo…";
    [ObservableProperty] private IReadOnlyList<AchadoTecnico> _findings = [];
    [ObservableProperty] private IReadOnlyList<AchadoTecnico> _topFindings = [];

    [ObservableProperty] private int _channelBandIndex;
    [ObservableProperty] private IReadOnlyList<RedeWifi> _spectrum = [];
    [ObservableProperty] private IReadOnlyList<CargaDeCanal> _channelLoads = [];
    [ObservableProperty] private string _channelAdvice = "";

    [ObservableProperty] private EstatisticasDeLatencia _gateway = EstatisticasDeLatencia.Empty;
    [ObservableProperty] private EstatisticasDeLatencia _internet = EstatisticasDeLatencia.Empty;
    [ObservableProperty] private double[] _gatewaySeriesValues = [];
    [ObservableProperty] private double[] _internetSeriesValues = [];
    [ObservableProperty] private double[] _signalSeriesValues = [];
    [ObservableProperty] private double[] _downSeriesValues = [];
    [ObservableProperty] private double _downMbps;
    [ObservableProperty] private double _upMbps;

    [ObservableProperty] private string _adapterText = "Procurando adaptador…";
    [ObservableProperty] private string _statusText = "Iniciando…";
    [ObservableProperty] private bool _isScanning;

    [ObservableProperty] private double _speedLive;
    [ObservableProperty] private double _speedFraction;
    [ObservableProperty] private string _speedPhase = "Pronto para medir";
    [ObservableProperty] private ResultadoDeVelocidade? _lastSpeed;
    public ObservableCollection<ResultadoDeVelocidade> SpeedHistory { get; } = [];

    public FaixaWifi ChannelBand => ChannelBandIndex switch
    {
        1 => FaixaWifi.Ghz5,
        2 => FaixaWifi.Ghz6,
        _ => FaixaWifi.Ghz24
    };

    partial void OnSearchChanged(string value) => NetworksView.Refresh();
    partial void OnBandFilterIndexChanged(int value) => NetworksView.Refresh();

    partial void OnChannelBandIndexChanged(int value)
    {
        OnPropertyChanged(nameof(ChannelBand));
        AtualizarEspectro();
    }

    private bool FiltrarRede(object item)
    {
        if (item is not RedeWifi n) return false;

        bool bandOk = BandFilterIndex switch
        {
            1 => n.Band == FaixaWifi.Ghz24,
            2 => n.Band == FaixaWifi.Ghz5,
            3 => n.Band == FaixaWifi.Ghz6,
            _ => true
        };
        if (!bandOk) return false;

        return string.IsNullOrWhiteSpace(Search)
               || n.Ssid.Contains(Search, StringComparison.CurrentCultureIgnoreCase)
               || n.Bssid.Contains(Search, StringComparison.OrdinalIgnoreCase);
    }

    public void Iniciar(Noc.DadosNoc dados)
    {
        _dadosNoc = dados;
        _cts = new CancellationTokenSource();
        _ = ExecutarCicloDeVarreduraAsync(_cts.Token);
        _ = ExecutarCicloDeMonitoramentoAsync(_cts.Token);
        IniciarMonitoramento(_cts.Token);
    }

    public void Parar()
    {
        _cts?.Cancel();
        _routingCts?.Cancel();
        PararCaptura();
        _capture.Dispose();
        EncerrarTerminal();
    }

    [RelayCommand]
    private void VarreduraAgora()
    {
        if (_scanNow.CurrentCount == 0) _scanNow.Release();
    }

    private async Task ExecutarCicloDeVarreduraAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await ExecutarVarreduraAsync(ct);
                var wait = TimeSpan.FromSeconds(Intervals[Math.Clamp(IntervalIndex, 0, Intervals.Length - 1)]);
                await _scanNow.WaitAsync(wait, ct);
            }
        }
        catch (OperationCanceledException)
        {

        }
    }

    private async Task ExecutarVarreduraAsync(CancellationToken ct)
    {
        IsScanning = true;
        try
        {
            var snapshots = await _scanner.ConsultarAsync(ct);
            Mesclar(snapshots);

            Connected = Networks.FirstOrDefault(n => n.IsConnected && n.MissedScans == 0);
            _signalHistory.Adicionar(Connected is { } c ? c.Rssi : double.NaN);
            SignalSeriesValues = _signalHistory.ToArray();

            if (!_bandChosen && Connected is { } first)
            {
                _bandChosen = true;
                ChannelBandIndex = first.Band switch { FaixaWifi.Ghz5 => 1, FaixaWifi.Ghz6 => 2, _ => 0 };
            }

            AtualizarEspectro();
            Reavaliar();

            StatusText = snapshots.Count == 0
                ? "Nenhuma rede encontrada. Verifique se o Wi-Fi está ligado e se os Serviços de localização do Windows estão ativos."
                : $"{snapshots.Count} pontos de acesso às {DateTime.Now:HH:mm:ss}";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            StatusText = $"Falha na varredura: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    private void Mesclar(IReadOnlyList<EstadoDaRedeWifi> snapshots)
    {
        var seen = new HashSet<string>();
        foreach (var s in snapshots)
        {
            seen.Add(s.Bssid);
            if (!_byBssid.TryGetValue(s.Bssid, out var network))
            {
                network = new RedeWifi { Bssid = s.Bssid };
                _byBssid[s.Bssid] = network;
                Networks.Add(network);
            }
            network.AplicarEstado(s);
        }

        foreach (var stale in Networks.Where(n => !seen.Contains(n.Bssid)).ToList())
        {
            stale.MissedScans++;
            if (stale.MissedScans >= 3)
            {
                Networks.Remove(stale);
                _byBssid.Remove(stale.Bssid);
            }
        }

        var connectedBssid = snapshots
            .Where(s => s.IsConnectedSsid)
            .OrderByDescending(s => s.Rssi)
            .FirstOrDefault()?.Bssid;

        foreach (var n in Networks)
            n.IsConnected = connectedBssid is not null && n.Bssid == connectedBssid;
    }

    private void AtualizarEspectro()
    {
        var band = ChannelBand;
        var live = Networks.Where(n => n.MissedScans == 0).ToList();
        Spectrum = live.Where(n => n.Band == band).ToList();

        var others = Connected is { } me ? live.Where(n => n.Ssid != me.Ssid).ToList() : live;
        int? current = Connected is { } c && c.Band == band ? c.Channel : null;

        var analysis = AnalisadorDeCanais.Analisar(others, band, current);
        ChannelLoads = analysis.Loads;

        if (analysis.Best is not { } best)
        {
            ChannelAdvice = "Nenhuma rede detectada nesta faixa.";
            return;
        }

        var bestLoad = analysis.Loads.First(l => l.Channel == best);
        ChannelAdvice = $"O canal {best} é o menos ocupado, com {bestLoad.Occupancy:0}% de ocupação por redes vizinhas.";

        if (current is { } cur && cur != best && analysis.CurrentOccupancy is { } occ && occ - bestLoad.Occupancy >= 15)
            ChannelAdvice += $" Sua rede usa o canal {cur} ({occ:0}%); mudar para o {best} reduz a interferência.";
    }

    private async Task ExecutarCicloDeMonitoramentoAsync(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            int tick = 0;
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    await ExecutarAtualizacaoDeMonitoramentoAsync();
                    if (++tick % 3 == 0) Reavaliar();
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {

                }
            }
        }
        catch (OperationCanceledException)
        {

        }
    }

    private async Task ExecutarAtualizacaoDeMonitoramentoAsync()
    {
        var sample = await Task.Run(InformacoesDaRede.Ler);
        _hasGateway = sample?.Info.Gateway is not null;

        AdapterText = sample is null
            ? "Sem adaptador ativo"
            : $"{sample.Info.Name}, {sample.Info.SpeedMbps} Mbps";

        var gatewayPing = sample?.Info.Gateway is { } gw
            ? SondaDeLatencia.TestarPingAsync(gw)
            : Task.FromResult(double.NaN);
        var internetPing = SondaDeLatencia.TestarPingAsync(InternetTarget);
        await Task.WhenAll(gatewayPing, internetPing);

        if (_hasGateway) _gatewaySeries.Adicionar(gatewayPing.Result);
        _internetSeries.Adicionar(internetPing.Result);
        if (_underLoad && !double.IsNaN(internetPing.Result)) _loadedRtt.Add(internetPing.Result);

        var (down, up) = _sampler.Atualizar(sample);
        _downHistory.Adicionar(down);

        Gateway = _gatewaySeries.Stats();
        Internet = _internetSeries.Stats();
        GatewaySeriesValues = _gatewaySeries.ToArray();
        InternetSeriesValues = _internetSeries.ToArray();
        DownSeriesValues = _downHistory.ToArray();
        DownMbps = down;
        UpMbps = up;

        await AtualizarFerramentasAsync(sample);
    }

    private void Reavaliar()
    {
        if (Networks.Count == 0 && Internet.Samples < 3) return;

        var live = Networks.Where(n => n.MissedScans == 0).ToList();
        var report = MotorDeDiagnosticos.Analisar(Connected, live, Gateway, Internet, _hasGateway);

        HealthScore = report.Score;
        HealthLabel = report.Score switch
        {
            >= 90 => "Excelente",
            >= 75 => "Boa",
            >= 50 => "Instável",
            _ => "Ruim"
        };
        Findings = report.Findings;
        TopFindings = report.Findings.Take(3).ToList();
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task ExecutarTesteDeVelocidadeAsync(CancellationToken ct)
    {
        double? idle = Internet.Avg;
        _loadedRtt.Clear();

        var progress = new Progress<ProgressoDeVelocidade>(p =>
        {
            SpeedPhase = p.Phase;
            SpeedLive = p.Mbps;
            SpeedFraction = p.Fraction;
        });

        try
        {
            _underLoad = true;
            var result = await _speed.ExecutarAsync(progress, ct);

            double? loaded = _loadedRtt.Count > 0 ? _loadedRtt.Average() : null;
            result = result with { IdleMs = idle, LoadedMs = loaded };

            LastSpeed = result;
            SpeedHistory.Insert(0, result);
            SpeedPhase = "Concluído";
        }
        catch (OperationCanceledException)
        {
            SpeedPhase = "Cancelado";
        }
        catch (Exception ex)
        {
            SpeedPhase = $"Falha: {ex.Message}";
        }
        finally
        {
            _underLoad = false;
            SpeedLive = 0;
            SpeedFraction = 0;
        }
    }
}
