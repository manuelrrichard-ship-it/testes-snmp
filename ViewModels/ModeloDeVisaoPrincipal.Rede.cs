using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal
{
    private const int TerminalPageIndex = 9;

    private readonly GerenciadorDeCaptura _capture = new();
    private readonly ObservadorDeEnlace _linkWatcher = new();
    private readonly MonitorDeInterfaces _interfaceMonitor = new();
    private readonly Dictionary<string, (long Packets, long Bytes)> _protocolPrevious = new();

    private long _protocolTimestamp;
    private bool _captureHooked;
    private HashSet<string> _knownComPorts = [];
    private bool _comInitialized;
    private int _comTick;

    [ObservableProperty] private int _selectedPage;

    [ObservableProperty] private IReadOnlyList<LinhaDeInterface> _interfaceList = [];
    [ObservableProperty] private IReadOnlyList<LinhaDeVizinho> _neighborList = [];
    public ObservableCollection<EventoDeEnlace> LinkEvents { get; } = [];

    [ObservableProperty] private IReadOnlyList<LinhaDeProtocolo> _protocolList = [];
    [ObservableProperty] private IReadOnlyList<EventoDeQuadro> _recentFrames = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(L2ButtonText))]
    private bool _isL2Capturing;

    [ObservableProperty] private string _l2Status =
        "Escuta parada. Ela identifica switches (CDP/LLDP) e mostra todos os protocolos que passam pelo cabo.";

    [ObservableProperty] private int _listenModeIndex;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDetectedSwitch))]
    private string _detectedSwitchText = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpenDetectedSwitch))]
    private string _detectedSwitchIp = "";

    public bool HasDetectedSwitch => DetectedSwitchText.Length > 0;
    public bool CanOpenDetectedSwitch => DetectedSwitchIp.Length > 0;
    public string L2ButtonText => IsL2Capturing ? "Parar escuta" : "Iniciar escuta";

    [RelayCommand]
    private void AlternarCapturaCamada2()
    {
        if (_capture.EstaExecutando)
        {
            _capture.Parar();
            IsL2Capturing = false;
            IsCapturing = false;
            L2Status = "Escuta parada.";
            return;
        }
        IniciarCapturaCamada2();
    }

    private void IniciarCapturaCamada2()
    {
        if (!GerenciadorDeCaptura.VerificarBackendDisponivel(out var error))
        {
            L2Status = error;
            return;
        }

        if (!_captureHooked)
        {
            _capture.VizinhoDescoberto += n => Application.Current.Dispatcher.InvokeAsync(() => ProcessarVizinho(n));
            _captureHooked = true;
        }

        try
        {
            _protocolPrevious.Clear();
            _protocolTimestamp = 0;
            _capture.Iniciar();
            IsL2Capturing = _capture.EstaExecutando;
            IsCapturing = _capture.EstaExecutando;

            L2Status = _capture.InterfacesAbertas == 0
                ? "Nenhuma interface pôde ser aberta. " + string.Join("; ", _capture.MensagensDeErro)
                : $"Escutando {_capture.InterfacesAbertas} interface(s). Switches costumam anunciar CDP/LLDP a cada 30 a 60 s.";
        }
        catch (Exception ex)
        {
            L2Status = $"Falha ao iniciar a escuta: {ex.Message}";
        }
    }

    private async Task AtualizarRedeAsync()
    {
        var (interfaces, events) = await Task.Run(() => (_interfaceMonitor.Ler(), _linkWatcher.MonitorarAlteracoes()));
        InterfaceList = interfaces;

        foreach (var ev in events)
        {
            AdicionarEventoDeEnlace(ev);
            if (ev.IsWired && ev.Kind is TipoDeEventoDeEnlace.Arrived or TipoDeEventoDeEnlace.Up) AoDetectarEnlaceCabeado();
        }

        AtualizarPortasSeriais();
        AtualizarCicloDeMonitoramento();
        AtualizarCicloDeTopologia();

        if (_capture.EstaExecutando) AtualizarCamada2();
    }

    private void AoDetectarEnlaceCabeado()
    {
        if (_capture.EstaExecutando)
        {
            _capture.AtualizarInterfaces();
            return;
        }

        if (ListenModeIndex == 0)
        {
            IniciarCapturaCamada2();
            if (_capture.EstaExecutando)
                AdicionarEventoDeEnlace(new EventoDeEnlace(DateTime.Now, "", TipoDeEventoDeEnlace.Info,
                    "Escuta automática iniciada: aguardando anúncios CDP/LLDP do switch.", true, false));
        }
        else
        {
            AdicionarEventoDeEnlace(new EventoDeEnlace(DateTime.Now, "", TipoDeEventoDeEnlace.Info,
                "Cabo detectado. Inicie a escuta para identificar o switch.", true, false));
        }
    }

    private void AdicionarEventoDeEnlace(EventoDeEnlace ev)
    {
        LinkEvents.Insert(0, ev);
        while (LinkEvents.Count > 100) LinkEvents.RemoveAt(LinkEvents.Count - 1);
    }

    private void AtualizarCamada2()
    {
        long now = Stopwatch.GetTimestamp();
        double dt = _protocolTimestamp == 0 ? 1 : Math.Max(0.2, Stopwatch.GetElapsedTime(_protocolTimestamp, now).TotalSeconds);
        _protocolTimestamp = now;

        var totals = _capture.ObterTotaisDeProtocolos();
        long all = totals.Values.Sum(v => v.Packets);

        var rows = new List<LinhaDeProtocolo>(totals.Count);
        foreach (var (name, value) in totals)
        {
            _protocolPrevious.TryGetValue(name, out var previous);
            double pps = Math.Max(0, (value.Packets - previous.Packets) / dt);
            _protocolPrevious[name] = value;
            rows.Add(new LinhaDeProtocolo(name, value.Packets, value.Bytes, pps, all == 0 ? 0 : 100.0 * value.Packets / all));
        }

        ProtocolList = rows.OrderByDescending(r => r.Packets).ToList();
        if (!IsFramesPaused) RecentFrames = _capture.ObterQuadrosRecentes(200);
        NeighborList = _capture.ObterVizinhos().Select(CriarLinha).ToList();

        L2Status = $"Escutando {_capture.InterfacesAbertas} interface(s): {all:N0} pacotes, {totals.Count} protocolos, {NeighborList.Count} vizinhos.";
    }

    private static LinhaDeVizinho CriarLinha(InformacaoDeVizinho n)
    {
        double age = Math.Max(0, (DateTime.Now - n.LastSeen).TotalSeconds);
        return new LinhaDeVizinho(
            n.Interface,
            n.Protocol,
            n.DeviceId,
            n.PortId ?? "—",
            n.ManagementIps.Count > 0 ? string.Join(", ", n.ManagementIps) : "—",
            n.Platform ?? n.Software ?? "—",
            string.IsNullOrEmpty(n.Capabilities) ? "—" : n.Capabilities,
            n.Vlan?.ToString() ?? "—",
            $"há {age:0} s",
            n.SourceMac,
            GerenciadorDeCaptura.ObterChave(n));
    }

    private void ProcessarVizinho(InformacaoDeVizinho n)
    {
        var ipv4 = n.ManagementIps.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
        string who = n.Protocol is "STP" or "PVST+" ? "Bridge/switch" : "Equipamento";

        string message = $"{who} detectado via {n.Protocol} em {n.Interface}: {n.DeviceId}"
                         + (n.Platform is { Length: > 0 } platform ? $" ({platform})" : "")
                         + $", porta {n.PortId ?? "?"}, IP de gerência {ipv4?.ToString() ?? "não anunciado"}.";

        AdicionarEventoDeEnlace(new EventoDeEnlace(DateTime.Now, n.Interface, TipoDeEventoDeEnlace.Info, message, true, false));

        if (n.Protocol is "CDP" or "LLDP")
        {
            DetectedSwitchText = message + SubnetHint(n.Interface, ipv4);
            DetectedSwitchIp = ipv4?.ToString() ?? "";
        }
        else if (DetectedSwitchText.Length == 0)
        {
            DetectedSwitchText = message + " Ele não anuncia IP por STP; aguarde CDP/LLDP ou veja os hosts na página Equipamentos.";
        }
    }

    private string SubnetHint(string iface, IPAddress? target)
    {
        if (target is null) return "";

        var row = InterfaceList.FirstOrDefault(r => r.Name == iface);
        if (row is null || row.Ipv4 == "—")
            return $" Seu adaptador não tem IPv4; configure um IP estático na faixa de {target} para acessá-lo.";

        var parts = row.Ipv4.Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var mine) || !int.TryParse(parts[1], out int prefix))
            return "";

        uint mask = prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);
        bool sameSubnet = (UtilitarioIp.ConverterParaInteiro(mine) & mask) == (UtilitarioIp.ConverterParaInteiro(target) & mask);

        return sameSubnet
            ? " Seu adaptador já está na mesma faixa."
            : $" Seu adaptador ({row.Ipv4}) está em outra faixa; configure um IP estático na faixa de {target} para acessá-lo.";
    }

    private void AtualizarPortasSeriais()
    {
        if (++_comTick % 2 != 0) return;

        string[] names;
        try { names = SerialPort.GetPortNames(); }
        catch { return; }

        var ordered = names.Distinct().OrderBy(n => n.Length).ThenBy(n => n).ToList();
        var set = ordered.ToHashSet();

        if (_comInitialized)
        {
            foreach (var added in ordered.Where(n => !_knownComPorts.Contains(n)))
                AdicionarEventoDeEnlace(new EventoDeEnlace(DateTime.Now, added, TipoDeEventoDeEnlace.Arrived,
                    $"Porta serial {added} detectada (cabo console USB?). Use Terminal > Console.", false, true));

            foreach (var removed in _knownComPorts.Where(n => !set.Contains(n)))
                AdicionarEventoDeEnlace(new EventoDeEnlace(DateTime.Now, removed, TipoDeEventoDeEnlace.Removed,
                    $"Porta serial {removed} removida.", false, true));
        }

        if (!_comInitialized || !set.SetEquals(_knownComPorts))
        {
            string? selected = ConsolePort;
            ComPorts = ordered;
            ConsolePort = selected is not null && set.Contains(selected) ? selected : ordered.FirstOrDefault();
        }

        _knownComPorts = set;
        _comInitialized = true;
    }

    [RelayCommand]
    private void AbrirTerminalDoSwitchDetectado()
    {
        if (DetectedSwitchIp.Length == 0) return;
        PrepararTerminal(DetectedSwitchIp, preferTelnet: false);
    }

    [RelayCommand]
    private void AbrirTerminalDoAlvo()
    {
        if (string.IsNullOrWhiteSpace(Target)) return;

        bool hasSsh = OpenPorts.Any(p => p.Port == 22);
        bool hasTelnet = OpenPorts.Any(p => p.Port == 23);
        PrepararTerminal(Target.Trim(), preferTelnet: !hasSsh && hasTelnet);
    }

    [RelayCommand]
    private void AbrirTerminalDoInventario()
    {
        if (SelectedDevice is not { } equipamento || string.IsNullOrWhiteSpace(equipamento.Address)) return;
        if (IsTerminalConnected) return;
        PrepararTerminal(equipamento.Address.Trim(), preferTelnet: false);
    }

    private void PrepararTerminal(string host, bool preferTelnet)
    {
        TerminalHost = host;
        TerminalProtocolIndex = preferTelnet ? 1 : 0;
        TerminalPort = preferTelnet ? "23" : "22";
        SelectedPage = TerminalPageIndex;
    }
}
