using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;
using SharpPcap;

namespace Netgatewaysaver.Services;

public sealed class GerenciadorDeCaptura : IDisposable, IControladorDeCaptura
{
    private sealed class DispositivoAberto
    {
        public required ILiveDevice Device { get; init; }
        public required string Interface { get; init; }
        public required PacketArrivalEventHandler Handler { get; init; }
    }

    public sealed class ContadorDeCaptura
    {
        public long Packets;
        public long Bytes;
    }

    private static readonly Regex DeviceGuid = new(@"\{[0-9A-Fa-f\-]{36}\}", RegexOptions.Compiled);

    private readonly object _gate = new();
    private readonly List<DispositivoAberto> _open = [];
    private readonly ConcurrentDictionary<string, ContadorDeCaptura> _protocols = new();
    private readonly ConcurrentDictionary<(uint Src, uint Dst), ContadorDeCaptura> _flows = new();
    private readonly ConcurrentDictionary<string, InformacaoDeVizinho> _neighbors = new();
    private readonly ConcurrentDictionary<string, EventoDeQuadro> _neighborFrames = new();
    private readonly ConcurrentDictionary<string, HostObservado> _hosts = new();
    private readonly ConcurrentDictionary<string, string> _errors = new();
    private readonly EventoDeQuadro?[] _ring = new EventoDeQuadro?[400];
    private long _ringCount;
    private long _budgetSecond;
    private int _budget;

    public event Action<InformacaoDeVizinho>? VizinhoDescoberto;

    public bool EstaExecutando { get; private set; }

    public AgregadorDeTrafego EstatisticasDeTrafego { get; } = new();

    public int InterfacesAbertas
    {
        get { lock (_gate) return _open.Count; }
    }

    public IReadOnlyList<string> MensagensDeErro => _errors.Select(kv => $"{kv.Key}: {kv.Value}").ToList();

    public static bool VerificarBackendDisponivel(out string error)
    {
        try
        {
            _ = CaptureDeviceList.Instance.Count;
            error = "";
            return true;
        }
        catch (Exception ex)
        {
            string backend = OperatingSystem.IsWindows()
                ? "Npcap"
                : OperatingSystem.IsMacOS()
                    ? "BPF/libpcap"
                    : OperatingSystem.IsLinux()
                        ? "libpcap"
                        : "backend nativo de captura";
            error = $"Backend de captura {backend} indisponível. Instale o provedor nativo correspondente e confira as permissões da interface. "
                    + $"Detalhe: {ex.GetBaseException().Message}";
            return false;
        }
    }

    bool IControladorDeCaptura.EstaCapturando => EstaExecutando;

    void IControladorDeCaptura.Iniciar() => Iniciar();

    void IControladorDeCaptura.AtualizarInterfaces() => AtualizarInterfaces();

    void IControladorDeCaptura.Parar() => Parar();

    public void Iniciar()
    {
        lock (_gate)
        {
            if (EstaExecutando) return;
            EstaExecutando = true;
        }

        _protocols.Clear();
        _flows.Clear();
        EstatisticasDeTrafego.Limpar();
        _hosts.Clear();
        _errors.Clear();
        lock (_ring)
        {
            Array.Clear(_ring);
            _ringCount = 0;
        }

        AbrirNovosDispositivos();
        if (InterfacesAbertas == 0)
        {
            lock (_gate) EstaExecutando = false;
            if (_errors.IsEmpty)
                _errors.TryAdd("captura", "Nenhuma interface de captura pôde ser aberta.");
        }
    }

    public void AtualizarInterfaces()
    {
        if (!EstaExecutando) return;
        try { CaptureDeviceList.Instance.Refresh(); }
        catch {                            }
        AbrirNovosDispositivos();
    }

    private void AbrirNovosDispositivos()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            names[nic.Id] = nic.Name;

        foreach (var device in CaptureDeviceList.Instance)
        {
            if (device.Name.Contains("Loopback", StringComparison.OrdinalIgnoreCase)) continue;

            lock (_gate)
            {
                if (_open.Any(o => o.Device.Name == device.Name)) continue;
            }

            string iface = ObterNomeAmigavel(device, names);
            try
            {
                AbrirDispositivo(device, iface);
                _errors.TryRemove(iface, out _);
            }
            catch (Exception ex)
            {
                _errors[iface] = ex.Message;
            }
        }
    }

    private void AbrirDispositivo(ILiveDevice device, string iface)
    {
        PacketArrivalEventHandler? handler = null;
        bool aberto = false;
        try
        {
            try
            {
                device.Open(DeviceModes.Promiscuous, 1000);
            }
            catch
            {
                device.Open(DeviceModes.None, 1000);
            }
            aberto = true;

            handler = (_, e) =>
            {
                var raw = e.GetPacket();
                AoReceberPacote(iface, (int)raw.LinkLayerType, raw.Data);
            };

            device.OnPacketArrival += handler;
            device.StartCapture();

            lock (_gate)
                _open.Add(new DispositivoAberto { Device = device, Interface = iface, Handler = handler });
            aberto = false;
        }
        catch
        {
            if (handler is not null)
            {
                try { device.OnPacketArrival -= handler; } catch { }
            }
            if (aberto)
            {
                try { device.Close(); } catch { }
            }
            throw;
        }
    }

    private static string ObterNomeAmigavel(ILiveDevice device, Dictionary<string, string> names)
    {
        var match = DeviceGuid.Match(device.Name);
        if (match.Success && names.TryGetValue(match.Value, out var name)) return name;
        if (names.TryGetValue(device.Name, out var directName)) return directName;
        if (!string.IsNullOrWhiteSpace(device.Name)) return device.Name;
        return device.Description;
    }

    private void AoReceberPacote(string iface, int linkType, byte[] data)
    {
        try
        {
            if (!NormalizadorDeQuadrosCapturados.TentarNormalizar(
                    linkType,
                    data,
                    out var quadroEthernet,
                    out var motivo,
                    out bool origemFisicaDisponivel,
                    out bool destinoFisicoDisponivel))
            {
                _errors.TryAdd($"enlace:{iface}:{linkType}", motivo);
                return;
            }

            EstatisticasDeTrafego.AdicionarQuadroEthernet(quadroEthernet);
            var frame = DecodificadorDeQuadros.Decodificar(
                quadroEthernet,
                iface,
                origemFisicaDisponivel,
                destinoFisicoDisponivel);
            if (frame is null) return;

            var counter = _protocols.GetOrAdd(frame.Protocol, _ => new ContadorDeCaptura());
            Interlocked.Increment(ref counter.Packets);
            Interlocked.Add(ref counter.Bytes, data.Length);

            EventoDeQuadro? ev = null;
            if (ConsumirLimiteDeAmostragem() || frame.Neighbor is not null)
            {
                ev = new EventoDeQuadro(DateTime.Now, iface, frame.Protocol, frame.Source, frame.Destination, data.Length, frame.Info, quadroEthernet);
                AdicionarAoBufferCircular(ev);
            }

            if (frame.Neighbor is { } neighbor) RegistrarVizinho(neighbor, ev);

            if (frame.SrcIp is { AddressFamily: System.Net.Sockets.AddressFamily.InterNetwork } flowSrc
                && frame.DstIp is { AddressFamily: System.Net.Sockets.AddressFamily.InterNetwork } flowDst
                && _flows.Count < 5000)
            {
                var flow = _flows.GetOrAdd((UtilitarioIp.ConverterParaInteiro(flowSrc), UtilitarioIp.ConverterParaInteiro(flowDst)), _ => new ContadorDeCaptura());
                Interlocked.Increment(ref flow.Packets);
                Interlocked.Add(ref flow.Bytes, data.Length);
            }

            if (frame.HostIp is { } ip && frame.HostMac is { } mac && _hosts.Count < 2000)
                _hosts[$"{iface}|{mac}|{ip}"] = new HostObservado(iface, ip, mac, DateTime.Now);
        }
        catch (Exception ex)
        {
            _errors.TryAdd($"decodificacao:{iface}", ex.GetBaseException().Message);
        }
    }

    public static string ObterChave(InformacaoDeVizinho n) => $"{n.Interface}|{n.Protocol}|{n.DeviceId}|{n.PortId}";

    public EventoDeQuadro? ObterQuadroDoVizinho(string key) => _neighborFrames.TryGetValue(key, out var ev) ? ev : null;

    private void RegistrarVizinho(InformacaoDeVizinho neighbor, EventoDeQuadro? ev)
    {
        string key = ObterChave(neighbor);
        bool existe = _neighbors.ContainsKey(key);
        if (!existe && _neighbors.Count >= 2000) return;
        if (ev is not null && (_neighborFrames.Count < 2000 || _neighborFrames.ContainsKey(key)))
            _neighborFrames[key] = ev;
        bool isNew = !_neighbors.TryGetValue(key, out var old)
                     || !old.ManagementIps.Select(i => i.ToString()).Order()
                         .SequenceEqual(neighbor.ManagementIps.Select(i => i.ToString()).Order());

        _neighbors[key] = neighbor;
        if (isNew) VizinhoDescoberto?.Invoke(neighbor);
    }

    private bool ConsumirLimiteDeAmostragem()
    {
        lock (_ring)
        {
            long second = Stopwatch.GetTimestamp() / Stopwatch.Frequency;
            if (second != _budgetSecond)
            {
                _budgetSecond = second;
                _budget = 300;
            }
            if (_budget <= 0) return false;
            _budget--;
            return true;
        }
    }

    private void AdicionarAoBufferCircular(EventoDeQuadro ev)
    {
        lock (_ring)
        {
            _ring[_ringCount % _ring.Length] = ev;
            _ringCount++;
        }
    }

    public IReadOnlyList<EventoDeQuadro> ObterQuadrosRecentes(int count)
    {
        lock (_ring)
        {
            int n = (int)Math.Min(Math.Min(_ringCount, _ring.Length), Math.Max(0, count));
            var list = new List<EventoDeQuadro>(n);
            for (int i = 0; i < n; i++)
            {
                var ev = _ring[(_ringCount - 1 - i) % _ring.Length];
                if (ev is not null) list.Add(ev);
            }
            return list;
        }
    }

    public IReadOnlyDictionary<string, (long Packets, long Bytes)> ObterTotaisDeProtocolos() =>
        _protocols.ToDictionary(
            kv => kv.Key,
            kv => (Interlocked.Read(ref kv.Value.Packets), Interlocked.Read(ref kv.Value.Bytes)));

    public IReadOnlyList<InformacaoDeVizinho> ObterVizinhos() => _neighbors.Values
        .OrderBy(n => n.Interface)
        .ThenBy(n => n.Protocol)
        .ThenBy(n => n.DeviceId)
        .ToList();

    public IReadOnlyList<EstadoDoFluxo> ObterFluxos() => _flows
        .Select(kv => new EstadoDoFluxo(UtilitarioIp.ConverterDeInteiro(kv.Key.Src), UtilitarioIp.ConverterDeInteiro(kv.Key.Dst),
            Interlocked.Read(ref kv.Value.Bytes), Interlocked.Read(ref kv.Value.Packets)))
        .ToList();

    public IReadOnlyList<HostObservado> ObterHosts() => _hosts.Values.OrderBy(h => h.Interface).ThenBy(h => h.Ip.ToString()).ToList();

    public void Parar()
    {
        List<DispositivoAberto> toClose;
        lock (_gate)
        {
            EstaExecutando = false;
            toClose = [.. _open];
            _open.Clear();
        }

        foreach (var o in toClose)
        {
            try
            {
                o.Device.OnPacketArrival -= o.Handler;
                o.Device.StopCapture();
                o.Device.Close();
            }
            catch
            {

            }
        }
    }

    public void Dispose() => Parar();
}
