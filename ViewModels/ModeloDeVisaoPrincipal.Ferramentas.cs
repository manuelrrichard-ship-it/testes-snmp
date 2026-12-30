using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal
{
    private readonly VerificadorDePortas _portScanner = new();
    private readonly ResolvedorDeNomes _resolver = new();
    private readonly SerieDeslizante _trafficSeries = new();
    private readonly Dictionary<uint, LinhaDeTrafego> _trafficByIp = new();

    private AmostraDeAdaptador? _lastAdapter;
    private ICollectionView? _trafficView;
    private long _trafficTimestamp;
    private long _previousTotalBytes;
    private int _toolsTick;

    [ObservableProperty] private string _localIpText = "";
    [ObservableProperty] private string _localNetworkText = "Procurando adaptador…";

    public ObservableCollection<HostDescoberto> Hosts { get; } = [];
    public ObservableCollection<PortaAberta> OpenPorts { get; } = [];

    [ObservableProperty] private HostDescoberto? _selectedHost;
    [ObservableProperty] private string _discoveryStatus = "Procure equipamentos na sua sub-rede.";
    [ObservableProperty] private double _discoveryFraction;

    [ObservableProperty] private string _target = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsCustomPorts))] private int _portPresetIndex;
    [ObservableProperty] private string _customPorts = "22,80,443";
    [ObservableProperty] private string _scanStatus = "Escolha um alvo e as portas.";
    [ObservableProperty] private double _scanFraction;

    public bool IsCustomPorts => PortPresetIndex == 4;

    partial void OnSelectedHostChanged(HostDescoberto? value)
    {
        if (value is not null) Target = value.Ip;
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task DescobrirHostsAsync(CancellationToken ct)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarDiagnostico, "descoberta:rede-local-adaptador-ativo");
        if (_lastAdapter?.Info is not { LocalIp: { } local } info)
        {
            DiscoveryStatus = "Sem adaptador ativo com IPv4.";
            return;
        }

        Hosts.Clear();
        SelectedHost = null;
        DiscoveryFraction = 0;
        DiscoveryStatus = "Procurando equipamentos…";

        var progress = new Progress<double>(f => DiscoveryFraction = f);
        try
        {
            var result = await DescobridorDeHosts.DescobrirAsync(local, info.PrefixLength, info.Mac, progress, $"descoberta:{local}", ct);

            foreach (var h in result.Hosts)
            {
                var role = h.Address.Equals(local) ? "este computador"
                    : h.Address.Equals(info.Gateway) ? "gateway"
                    : "";

                var host = new HostDescoberto
                {
                    Ip = h.Address.ToString(),
                    Mac = h.Mac ?? "—",
                    RttMs = h.RttMs,
                    Role = role
                };
                Hosts.Add(host);
                _ = AplicarNomeDoHostAsync(host, h.Address);
            }

            DiscoveryStatus = $"{Hosts.Count} equipamentos encontrados."
                + (result.Clamped ? $" A rede é maior que /22; foi varrida apenas a faixa /{result.PrefixUsed} ao redor do seu IP." : "")
                + " Quem não responde ao ping aparece só se estiver na tabela ARP.";
        }
        catch (OperationCanceledException)
        {
            DiscoveryStatus = "Busca cancelada.";
        }
        catch (Exception ex)
        {
            DiscoveryStatus = $"Falha na busca: {ex.Message}";
        }
        finally
        {
            DiscoveryFraction = 0;
        }
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task VerificarPortasAsync(CancellationToken ct)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarDiagnostico, $"portscan:{Target.Trim()}");
        OpenPorts.Clear();
        ScanFraction = 0;

        IPAddress ip;
        IReadOnlyList<int> ports;
        try
        {
            ip = await PoliticaDeAlvos.ResolverAsync(Target, ct);
            ports = ListaDePortas.ObterPredefinicao(PortPresetIndex, CustomPorts);
        }
        catch (OperationCanceledException)
        {
            ScanStatus = "Cancelado.";
            return;
        }
        catch (Exception ex)
        {
            ScanStatus = ex.Message;
            return;
        }

        ScanStatus = $"Testando {ports.Count} portas em {ip}…";
        var progress = new Progress<(int Done, int Total, int Open)>(p =>
        {
            ScanFraction = (double)p.Done / p.Total;
            ScanStatus = $"{p.Done} de {p.Total} portas testadas, {p.Open} abertas";
        });
        var found = new Progress<PortaAberta>(AdicionarPortaAberta);

        try
        {
            var summary = await _portScanner.VerificarAsync(ip, ports, progress, found, $"portscan:{Target.Trim()}", ct);
            ScanFraction = 1;
            ScanStatus = $"Concluído em {summary.Elapsed.TotalSeconds:0.0} s: {summary.Open} abertas, "
                         + $"{summary.Closed} fechadas, {summary.Filtered} filtradas.";
        }
        catch (OperationCanceledException)
        {
            ScanStatus = $"Cancelado. {OpenPorts.Count} portas abertas até aqui.";
        }
        catch (Exception ex)
        {
            ScanStatus = $"Falha: {ex.Message}";
        }
    }

    private void AdicionarPortaAberta(PortaAberta port)
    {
        int i = 0;
        while (i < OpenPorts.Count && OpenPorts[i].Port < port.Port) i++;
        OpenPorts.Insert(i, port);
    }

    private async Task AplicarNomeDoHostAsync(HostDescoberto host, IPAddress address)
    {
        var name = await _resolver.ResolverAsync(address);
        if (name is not null) host.Hostname = name;
    }

    private async Task AplicarNomeDoHostAsync(LinhaDeTrafego row, IPAddress address)
    {
        var name = await _resolver.ResolverAsync(address);
        if (name is not null) row.Hostname = name;
    }

    public bool IsAdmin { get; }
    public bool NeedsAdmin => !IsAdmin;

    public ObservableCollection<LinhaDeTrafego> TrafficRows { get; } = [];
    public ICollectionView TrafficView => _trafficView ??= CriarVisaoDeTrafego();

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CaptureButtonText))]
    private bool _isCapturing;

    [ObservableProperty] private string _captureStatus =
        "Capture para ver o volume por IP. As conexões TCP deste computador aparecem abaixo mesmo sem captura.";
    [ObservableProperty] private string _totalRateText = "—";
    [ObservableProperty] private double[] _trafficSeriesValues = [];
    [ObservableProperty] private IReadOnlyList<TrafegoPorPorta> _topPorts = [];
    [ObservableProperty] private IReadOnlyList<ConexaoLocalExibida> _connections = [];

    public string CaptureButtonText => IsCapturing ? "Parar captura" : "Iniciar captura";

    private ICollectionView CriarVisaoDeTrafego()
    {
        var view = CollectionViewSource.GetDefaultView(TrafficRows);
        view.SortDescriptions.Add(new SortDescription(nameof(LinhaDeTrafego.RateBps), ListSortDirection.Descending));
        view.SortDescriptions.Add(new SortDescription(nameof(LinhaDeTrafego.TotalBytes), ListSortDirection.Descending));
        if (view is ICollectionViewLiveShaping live && live.CanChangeLiveSorting)
        {
            live.IsLiveSorting = true;
            live.LiveSortingProperties.Add(nameof(LinhaDeTrafego.RateBps));
            live.LiveSortingProperties.Add(nameof(LinhaDeTrafego.TotalBytes));
        }
        return view;
    }

    [RelayCommand]
    private void AlternarCaptura()
    {
        if (_capture.EstaExecutando)
        {
            PararCaptura();
            CaptureStatus = "Captura parada.";
            return;
        }

        if (_lastAdapter?.Info.LocalIp is not { } local)
        {
            CaptureStatus = "Sem adaptador ativo com IPv4.";
            return;
        }

        IniciarCapturaCamada2();
        if (_capture.EstaExecutando)
        {
            _previousTotalBytes = 0;
            _trafficTimestamp = Stopwatch.GetTimestamp();
            TrafficRows.Clear();
            _trafficByIp.Clear();
            IsCapturing = true;
            CaptureStatus = $"Capturando interfaces de rede; endereço local {local}.";
        }
        else
        {
            CaptureStatus = L2Status;
        }
    }

    private void PararCaptura()
    {
        _capture.Parar();
        IsCapturing = false;
        IsL2Capturing = false;
    }

    private async Task AtualizarFerramentasAsync(AmostraDeAdaptador? sample)
    {
        _lastAdapter = sample;

        if (sample?.Info is { } info)
        {
            LocalIpText = info.LocalIp is null ? "" : $"{info.LocalIp}/{info.PrefixLength}";
            LocalNetworkText = info.LocalIp is null
                ? "Sem IPv4 no adaptador ativo."
                : $"IP {info.LocalIp}/{info.PrefixLength}, gateway {info.Gateway?.ToString() ?? "—"}, "
                  + $"DNS {(info.Dns.Count > 0 ? string.Join(", ", info.Dns) : "—")}, MAC {info.Mac}";
        }
        else
        {
            LocalIpText = "";
            LocalNetworkText = "Sem adaptador ativo.";
        }

        if (_capture.EstaExecutando)
        {
            IsCapturing = true;
            IsL2Capturing = true;
            AtualizarTrafego(_capture.EstatisticasDeTrafego, sample?.Info.LocalIp);
        }
        else if (IsCapturing)
        {
            IsCapturing = false;
            IsL2Capturing = false;
            CaptureStatus = "A sessão de captura foi encerrada.";
        }

        if (++_toolsTick % 3 == 1)
        {
            var conexoes = await Task.Run(_leitorDePortasLocais.Consultar);
            Connections = conexoes.Select(ConverterConexaoLocal).ToArray();
        }

        await AtualizarRedeAsync();
    }

    private static ConexaoLocalExibida ConverterConexaoLocal(ConexaoLocal conexao)
    {
        string local = FormatarPontoFinal(conexao.EnderecoLocal, conexao.PortaLocal);
        string remoto = conexao.EnderecoRemoto is null || conexao.PortaRemota is null
            ? "—"
            : FormatarPontoFinal(conexao.EnderecoRemoto, conexao.PortaRemota.Value);

        return new ConexaoLocalExibida(
            conexao.Protocolo,
            local,
            remoto,
            conexao.Estado,
            conexao.NomeProcesso ?? "—",
            conexao.IdProcesso);
    }

    private static string FormatarPontoFinal(IPAddress endereco, int porta) =>
        endereco.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
            ? $"[{endereco}]:{porta}"
            : $"{endereco}:{porta}";

    private void AtualizarTrafego(AgregadorDeTrafego stats, IPAddress? localAddress)
    {
        long now = Stopwatch.GetTimestamp();
        double dt = Math.Max(0.2, Stopwatch.GetElapsedTime(_trafficTimestamp, now).TotalSeconds);
        _trafficTimestamp = now;

        var snapshot = stats.ObterInstantaneo(dt);
        var top = snapshot.OrderByDescending(t => t.BytesIn + t.BytesOut).Take(200).ToList();

        uint? local = localAddress is null ? null : UtilitarioIp.ConverterParaInteiro(localAddress);
        uint? gateway = _lastAdapter?.Info.Gateway is { } g ? UtilitarioIp.ConverterParaInteiro(g) : null;

        var keep = new HashSet<uint>();
        foreach (var t in top)
        {
            keep.Add(t.Ip);
            if (!_trafficByIp.TryGetValue(t.Ip, out var row))
            {
                var address = UtilitarioIp.ConverterDeInteiro(t.Ip);
                row = new LinhaDeTrafego { Key = t.Ip, Ip = address.ToString(), Role = IdentificarPapelDoEndereco(t.Ip, local, gateway) };
                _trafficByIp[t.Ip] = row;
                TrafficRows.Add(row);

                if (row.Role is "" or "gateway") _ = AplicarNomeDoHostAsync(row, address);
            }
            row.Atualizar(t);
        }

        foreach (var gone in _trafficByIp.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            TrafficRows.Remove(_trafficByIp[gone]);
            _trafficByIp.Remove(gone);
        }

        long total = Interlocked.Read(ref stats.TotalBytes);
        double bitsPerSecond = (total - _previousTotalBytes) * 8 / dt;
        _previousTotalBytes = total;

        TotalRateText = FormatadorDeBytes.FormatarTaxa(bitsPerSecond);
        _trafficSeries.Adicionar(bitsPerSecond / 1e6);
        TrafficSeriesValues = _trafficSeries.ToArray();
        TopPorts = stats.ObterPrincipaisPortas(8);
        CaptureStatus = $"Capturando em {localAddress}: {snapshot.Count} IPs, {Interlocked.Read(ref stats.TotalPackets):N0} pacotes";
    }

    private static string IdentificarPapelDoEndereco(uint ip, uint? local, uint? gateway)
    {
        if (ip == local) return "este PC";
        if (ip == gateway) return "gateway";
        if (ip == 0xFFFFFFFF) return "broadcast";
        if ((ip >> 24) is >= 224 and <= 239) return "multicast";
        return "";
    }
}
