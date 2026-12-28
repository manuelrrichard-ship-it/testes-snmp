using System.Collections.Concurrent;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class MonitorSnmp
{

    private const string SysDescr = "1.3.6.1.2.1.1.1.0", SysUpTime = "1.3.6.1.2.1.1.3.0",
        SysName = "1.3.6.1.2.1.1.5.0", SysLocation = "1.3.6.1.2.1.1.6.0";

    private const string IfDescr = "1.3.6.1.2.1.2.2.1.2", IfSpeed = "1.3.6.1.2.1.2.2.1.5",
        IfAdmin = "1.3.6.1.2.1.2.2.1.7", IfOper = "1.3.6.1.2.1.2.2.1.8",
        IfInOctets = "1.3.6.1.2.1.2.2.1.10", IfInErrors = "1.3.6.1.2.1.2.2.1.14",
        IfOutOctets = "1.3.6.1.2.1.2.2.1.16", IfOutErrors = "1.3.6.1.2.1.2.2.1.20",
        IfName = "1.3.6.1.2.1.31.1.1.1.1", IfHcIn = "1.3.6.1.2.1.31.1.1.1.6",
        IfHcOut = "1.3.6.1.2.1.31.1.1.1.10", IfHighSpeed = "1.3.6.1.2.1.31.1.1.1.15",
        IfAlias = "1.3.6.1.2.1.31.1.1.1.18";

    private const string HrProcessorLoad = "1.3.6.1.2.1.25.3.3.1.2";

    private const string LldpRemPortId = "1.0.8802.1.1.2.1.4.1.1.7", LldpRemSysName = "1.0.8802.1.1.2.1.4.1.1.9",
        LldpLocPortDesc = "1.0.8802.1.1.2.1.3.7.1.4",
        CdpAddress = "1.3.6.1.4.1.9.9.23.1.2.1.1.4", CdpDeviceId = "1.3.6.1.4.1.9.9.23.1.2.1.1.6",
        CdpDevicePort = "1.3.6.1.4.1.9.9.23.1.2.1.1.7";

    private const int MaxInterfaces = 500;

    private static readonly Regex VirtualInterface = new(
        @"^(vlan|vl\d|lo\d*|loopback|null|port-channel|po\d|eth-trunk|bridge|br\d|tunnel|tu\d|stack|inloopback|irb|mgmt|management)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private sealed record InterfaceEstaticas(string Name, string Alias, double SpeedBps);
    private sealed record Contadores(ulong In, ulong Out, ulong ErrIn, ulong ErrOut, bool Hc, bool TemErros);

    private sealed class Runtime
    {
        public readonly object Gate = new();
        public DateTime NextPoll = DateTime.MinValue;
        public volatile bool Running;
        public int Failures;
        public int Polls;
        public ulong? LastUptime;
        public long LastTimestamp;
        public IPAddress? Address;
        public DateTime AddressAt;
        public Dictionary<int, InterfaceEstaticas> Static = new();
        public Dictionary<int, Contadores> Previous = new();
        public Dictionary<int, bool> PreviousOper = new();
        public Dictionary<int, int> HighStreak = new();
        public Dictionary<int, int> QuietStreak = new();
        public int CpuStreak;
        public bool? CpuSupported;
        public DateTime NextNeighbors = DateTime.MinValue;
        public IReadOnlyList<VizinhoSnmp> Neighbors = [];
        public SerieDeslizante TotalIn = new();
        public SerieDeslizante TotalOut = new();
        public Dictionary<int, (SerieDeslizante In, SerieDeslizante Out)> IfSeries = new();
    }

    private readonly ClienteSnmp _client = new();
    private readonly ConcurrentDictionary<Guid, Runtime> _runtimes = new();

    public MotorDeAlarmes Alarms { get; } = new();

    public event Action<EstadoDoDispositivo>? Polled;

    public void ConsultarAgora(Guid id)
    {
        if (_runtimes.TryGetValue(id, out var rt)) rt.NextPoll = DateTime.MinValue;
    }

    public double[] ObterSeriesTotais(Guid id, bool inbound) =>
        _runtimes.TryGetValue(id, out var rt) ? ExecutarComBloqueio(rt, () => (inbound ? rt.TotalIn : rt.TotalOut).ToArray()) : [];

    public (double[] In, double[] Out) ObterSeriesDeInterfaces(Guid id, int index)
    {
        var none = (In: Array.Empty<double>(), Out: Array.Empty<double>());
        if (!_runtimes.TryGetValue(id, out var rt)) return none;
        return ExecutarComBloqueio(rt, () => rt.IfSeries.TryGetValue(index, out var s) ? (s.In.ToArray(), s.Out.ToArray()) : none);
    }

    private static T ExecutarComBloqueio<T>(Runtime rt, Func<T> read)
    {
        lock (rt.Gate) return read();
    }

    public async Task ExecutarMonitoramentoAsync(Func<IReadOnlyList<DispositivoInventariado>> devices, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(6);
        var pendentes = new List<Task>();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                pendentes.RemoveAll(t => t.IsCompletedSuccessfully);
                var list = devices();
                var ids = list.Select(d => d.Id).ToHashSet();

                foreach (var stale in _runtimes.Keys.Where(k => !ids.Contains(k)).ToList())
                {
                    _runtimes.TryRemove(stale, out _);
                    Alarms.LimparDispositivo(stale);
                }
                Alarms.VerificarExpiracoes();

                foreach (var device in list)
                {
                    if (!device.SnmpEnabled) continue;

                    var rt = _runtimes.GetOrAdd(device.Id, _ => new Runtime());
                    if (rt.Running || DateTime.Now < rt.NextPoll) continue;

                    rt.Running = true;
                    rt.NextPoll = DateTime.Now.AddSeconds(Math.Clamp(device.PollSeconds, 10, 3600));
                    pendentes.Add(ConsultarComProtecaoAsync(device, rt, gate, ct));
                }
            }
        }
        catch (OperationCanceledException)
        {

        }
        finally { await Task.WhenAll(pendentes).ConfigureAwait(false); }
    }

    private async Task ConsultarComProtecaoAsync(DispositivoInventariado device, Runtime rt, SemaphoreSlim gate, CancellationToken ct)
    {
        bool acquired = false;
        try
        {
            await gate.WaitAsync(ct);
            acquired = true;
            await ConsultarDispositivoAsync(device, rt, ct);
        }
        catch (OperationCanceledException)
        {

        }
        catch (Exception ex)
        {
            RegistrarFalha(device, rt, $"Falha inesperada na consulta: {ex.Message}");
        }
        finally
        {
            rt.Running = false;
            if (acquired)
            {
                try { gate.Release(); }
                catch (ObjectDisposedException) {                          }
            }
        }
    }

    private async Task ConsultarDispositivoAsync(DispositivoInventariado d, Runtime rt, CancellationToken ct)
    {
        var ip = await ResolverEnderecoAsync(d, rt, ct);
        if (ip is null)
        {
            RegistrarFalha(d, rt, $"Não foi possível resolver \"{d.Address}\".");
            return;
        }

        var endpoint = new IPEndPoint(ip, d.SnmpPort);
        IReadOnlyList<VariavelSnmp> sys;
        try
        {
            sys = await _client.ConsultarAsync(endpoint, d, [SysUpTime, SysName, SysDescr, SysLocation], ct);
            if (!sys.Any(item => !item.Value.IsMissing)) throw new ExcecaoSnmp("Sem dados da MIB de sistema.");
        }
        catch (Exception ex) when (ex is ExcecaoSnmp or SocketException or IOException)
        {

            bool pingOk = !double.IsNaN(await SondaDeLatencia.TestarPingAsync(ip, 800));
            RegistrarFalha(d, rt, (pingOk
                ? "Responde ao ping, mas não ao SNMP (credenciais, versão, porta ou ACL). "
                : "Não responde ao ping nem ao SNMP. ") + ex.Message);
            return;
        }

        rt.Failures = 0;
        rt.Polls++;
        Alarms.Limpar(d.Id, "down");

        string sysName = ObterTexto(sys, SysName);
        string sysDescr = ObterTexto(sys, SysDescr);
        ulong? ticks = sys.FirstOrDefault(v => v.Oid == SysUpTime)?.Value is { IsMissing: false } up ? up.ComoUInt64() : null;
        TimeSpan? uptime = ticks is { } t ? TimeSpan.FromSeconds(t / 100.0) : null;
        string name = d.Name.Length > 0 ? d.Name : sysName;

        if (ticks is { } now && rt.LastUptime is { } last && now + 100 < last && last < 4_200_000_000UL)
        {
            rt.Previous.Clear();
            rt.LastTimestamp = 0;
            Alarms.Disparar(d.Id, name, "reboot", Severidade.Info, "Reinício detectado",
                $"O uptime caiu de {FormatarTempoAtivo(last)} para {FormatarTempoAtivo(now)}.", TimeSpan.FromMinutes(10));
        }
        rt.LastUptime = ticks;

        var interfaces = new List<EstatisticaDeInterface>();
        double totalIn = 0, totalOut = 0;
        string? note = null;
        try
        {
            (interfaces, totalIn, totalOut) = await LerInterfacesAsync(d, name, endpoint, rt, ct);
        }
        catch (Exception ex) when (ex is ExcecaoSnmp or SocketException or IOException)
        {
            note = $"Falha ao ler as interfaces (IF-MIB): {ex.Message}";
        }

        double? cpu = await LerUsoCpuAsync(d, name, endpoint, rt, ct);

        if (DateTime.Now >= rt.NextNeighbors)
        {
            rt.NextNeighbors = DateTime.Now.AddMinutes(10);
            rt.Neighbors = await DescobrirVizinhosAsync(endpoint, d, rt, ct);
        }

        Polled?.Invoke(new EstadoDoDispositivo(
            d.Id, DateTime.Now, true, note, sysName, sysDescr, uptime, cpu, interfaces,
            totalIn, totalOut, 0, rt.Neighbors, TotaisValidos(interfaces)));
    }

    private static bool TotaisValidos(IReadOnlyList<EstatisticaDeInterface> interfaces)
    {
        var candidatas = interfaces.Where(i => i.OperUp && !VirtualInterface.IsMatch(i.Name)).ToArray();
        return candidatas.Length > 0 && candidatas.All(i=>i.TaxaValida);
    }

    private void RegistrarFalha(DispositivoInventariado d, Runtime rt, string message)
    {
        rt.Failures++;
        if (rt.Failures >= 3)
            Alarms.Disparar(d.Id, d.Name, "down", Severidade.Critical, "Equipamento sem resposta", message);

        Polled?.Invoke(new EstadoDoDispositivo(
            d.Id, DateTime.Now, false, message, "", "", null, null, [], 0, 0, rt.Failures, null));
    }

    private async Task<(List<EstatisticaDeInterface> Stats, double TotalIn, double TotalOut)> LerInterfacesAsync(
        DispositivoInventariado d, string name, IPEndPoint endpoint, Runtime rt, CancellationToken ct)
    {
        int v = d.SnmpVersion;
        Task<List<VariavelSnmp>> Walk(string oid) => _client.PercorrerAsync(endpoint, d, oid, ct);

        async Task<List<VariavelSnmp>> PercorrerOuVazio(string oid)
        {
            try { return await Walk(oid); }
            catch (ExcecaoSnmp) { return []; }
        }

        if (rt.Static.Count == 0 || rt.Polls % 20 == 1)
            await CarregarDadosEstaticosAsync(rt, Walk, PercorrerOuVazio);

        var oper = IndexarPorIndice(await Walk(IfOper), IfOper);
        var admin = IndexarPorIndice(await PercorrerOuVazio(IfAdmin), IfAdmin);

        bool hc = false;
        Dictionary<int, VariavelSnmp> inOctets = [], outOctets = [];
        if (v is 1 or 3)
        {
            var hcIn = await PercorrerOuVazio(IfHcIn);
            var hcOut = await PercorrerOuVazio(IfHcOut);
            if (hcIn.Count > 0 && hcOut.Count > 0)
            {
                hc = true;
                inOctets = IndexarPorIndice(hcIn, IfHcIn);
                outOctets = IndexarPorIndice(hcOut, IfHcOut);
            }
        }
        if (!hc)
        {
            inOctets = IndexarPorIndice(await PercorrerOuVazio(IfInOctets), IfInOctets);
            outOctets = IndexarPorIndice(await PercorrerOuVazio(IfOutOctets), IfOutOctets);
        }

        var errIn = IndexarPorIndice(await PercorrerOuVazio(IfInErrors), IfInErrors);
        var errOut = IndexarPorIndice(await PercorrerOuVazio(IfOutErrors), IfOutErrors);

        long timestamp = Stopwatch.GetTimestamp();
        double dt = rt.LastTimestamp == 0 ? 0 : Stopwatch.GetElapsedTime(rt.LastTimestamp, timestamp).TotalSeconds;
        rt.LastTimestamp = timestamp;

        var stats = new List<EstatisticaDeInterface>();
        double totalIn = 0, totalOut = 0;

        foreach (int index in oper.Keys.OrderBy(i => i).Take(MaxInterfaces))
        {
            bool operUp = oper[index].Value.ComoInt64() == 1;
            bool adminUp = !admin.TryGetValue(index, out var a) || a.Value.ComoInt64() == 1;
            var info = rt.Static.GetValueOrDefault(index) ?? new InterfaceEstaticas($"if{index}", "", 0);

            ulong curIn = ObterValor(inOctets, index), curOut = ObterValor(outOctets, index);
            ulong curErrIn = ObterValor(errIn, index), curErrOut = ObterValor(errOut, index);

            double inBps = 0, outBps = 0;
            long errors = 0;
            bool temErros = errIn.ContainsKey(index) && errOut.ContainsKey(index);
            bool temDados = inOctets.TryGetValue(index, out var entrada) && outOctets.TryGetValue(index, out var saida)
                && entrada.Value.Kind is TipoSnmp.Counter32 or TipoSnmp.Counter64 && saida.Value.Kind == entrada.Value.Kind;
            bool taxaValida = false, errosValidos = false;
            if (temDados && rt.Previous.TryGetValue(index, out var prev) && prev.Hc == hc && dt > 0
                && curIn >= prev.In && curOut >= prev.Out && (hc || info.SpeedBps > 0 && dt * info.SpeedBps < 34359738368d))
            {
                inBps = CalcularVariacao(curIn, prev.In, hc) * 8 / dt;
                outBps = CalcularVariacao(curOut, prev.Out, hc) * 8 / dt;
                taxaValida = info.SpeedBps <= 0 || Math.Max(inBps, outBps) <= info.SpeedBps * 1.1;
                errosValidos = temErros && prev.TemErros && curErrIn >= prev.ErrIn && curErrOut >= prev.ErrOut;
                if (errosValidos) errors = (long)(CalcularVariacao(curErrIn, prev.ErrIn, false) + CalcularVariacao(curErrOut, prev.ErrOut, false));
            }
            if (temDados) rt.Previous[index] = new Contadores(curIn, curOut, curErrIn, curErrOut, hc, temErros);
            else rt.Previous.Remove(index);

            var stat = new EstatisticaDeInterface(index, info.Name, info.Alias, adminUp, operUp, info.SpeedBps, inBps, outBps, errors, taxaValida, errosValidos, admin.ContainsKey(index));
            stats.Add(stat);

            if (taxaValida && operUp && !VirtualInterface.IsMatch(info.Name))
            {
                totalIn += inBps;
                totalOut += outBps;
            }

            if (taxaValida) lock (rt.Gate)
            {
                if (!rt.IfSeries.TryGetValue(index, out var series))
                    rt.IfSeries[index] = series = (new SerieDeslizante(), new SerieDeslizante());
                series.In.Adicionar(inBps);
                series.Out.Adicionar(outBps);
            }

            AvaliarInterface(d, name, rt, stat);
            rt.PreviousOper[index] = operUp;
        }

        if (TotaisValidos(stats)) lock (rt.Gate)
        {
            rt.TotalIn.Adicionar(totalIn);
            rt.TotalOut.Adicionar(totalOut);
        }

        return (stats, totalIn, totalOut);
    }

    private async Task CarregarDadosEstaticosAsync(
        Runtime rt, Func<string, Task<List<VariavelSnmp>>> walk, Func<string, Task<List<VariavelSnmp>>> walkOrEmpty)
    {
        var names = IndexarPorIndice(await walkOrEmpty(IfName), IfName);
        if (names.Count == 0) names = IndexarPorIndice(await walk(IfDescr), IfDescr);

        var alias = IndexarPorIndice(await walkOrEmpty(IfAlias), IfAlias);
        var high = IndexarPorIndice(await walkOrEmpty(IfHighSpeed), IfHighSpeed);
        var speed = IndexarPorIndice(await walkOrEmpty(IfSpeed), IfSpeed);

        var map = new Dictionary<int, InterfaceEstaticas>();
        foreach (var (index, nameVar) in names)
        {
            double bps = 0;
            if (high.TryGetValue(index, out var h) && h.Value.ComoUInt64() > 0) bps = h.Value.ComoUInt64() * 1_000_000.0;
            else if (speed.TryGetValue(index, out var s)) bps = s.Value.ComoUInt64();

            map[index] = new InterfaceEstaticas(
                nameVar.Value.ComoTexto(),
                alias.TryGetValue(index, out var al) ? al.Value.ComoTexto() : "",
                bps);
        }
        rt.Static = map;
    }

    private static Dictionary<int, VariavelSnmp> IndexarPorIndice(List<VariavelSnmp> vars, string prefix)
    {
        var map = new Dictionary<int, VariavelSnmp>();
        foreach (var v in vars)
        {
            if (v.Oid.Length > prefix.Length + 1 && int.TryParse(v.Oid.AsSpan(prefix.Length + 1), out int index))
                map[index] = v;
        }
        return map;
    }

    private static ulong ObterValor(Dictionary<int, VariavelSnmp> map, int index) =>
        map.TryGetValue(index, out var v) ? v.Value.ComoUInt64() : 0;

    private static double CalcularVariacao(ulong current, ulong previous, bool is64) =>
        current >= previous ? current - previous : is64 ? 0 : 4294967296.0 - previous + current;

    private void AvaliarInterface(DispositivoInventariado d, string name, Runtime rt, EstatisticaDeInterface s)
    {
        string label = s.Alias.Length > 0 ? $"{s.Name} ({s.Alias})" : s.Name;

        string downKey = $"if:{s.Index}:down";
        bool wasUp = rt.PreviousOper.TryGetValue(s.Index, out var previous) && previous;
        if (!s.AdminUp || s.OperUp)
            Alarms.Limpar(d.Id, downKey);
        else if (wasUp || Alarms.EstaAtivo(d.Id, downKey))
            Alarms.Disparar(d.Id, name, downKey, Severidade.Warning, $"Interface {label} caiu",
                "A interface estava ativa e perdeu o link.");

        string utilKey = $"if:{s.Index}:util";
        if (s.TaxaValida && s.OperUp && s.SpeedBps > 0)
        {
            int streak = rt.HighStreak.GetValueOrDefault(s.Index);
            if (s.UtilPercent >= 80)
            {
                rt.HighStreak[s.Index] = ++streak;
                if (streak >= 2)
                    Alarms.Disparar(d.Id, name, utilKey, Severidade.Warning, $"Utilização alta em {label}",
                        $"{s.UtilPercent:0}% de {s.SpeedText} (entrada {s.InText}, saída {s.OutText}).");
            }
            else if (s.UtilPercent < 70)
            {
                rt.HighStreak[s.Index] = 0;
                Alarms.Limpar(d.Id, utilKey);
            }
        }

        if (!s.ErrosValidos) return;
        string errKey = $"if:{s.Index}:err";
        if (s.ErrorsDelta >= 10)
        {
            rt.QuietStreak[s.Index] = 0;
            Alarms.Disparar(d.Id, name, errKey, Severidade.Warning, $"Erros em {label}",
                $"{s.ErrorsDelta} erros de entrada/saída no último intervalo (cabo, SFP ou duplex incompatível).");
        }
        else if (Alarms.EstaAtivo(d.Id, errKey))
        {
            int quiet = rt.QuietStreak.GetValueOrDefault(s.Index) + 1;
            rt.QuietStreak[s.Index] = quiet;
            if (quiet >= 3) Alarms.Limpar(d.Id, errKey);
        }
    }

    private async Task<double?> LerUsoCpuAsync(DispositivoInventariado d, string name, IPEndPoint endpoint, Runtime rt, CancellationToken ct)
    {
        if (rt.CpuSupported == false) return null;

        try
        {
            var load = await _client.PercorrerAsync(endpoint, d, HrProcessorLoad, ct);
            rt.CpuSupported ??= load.Count > 0;
            if (load.Count == 0) return null;

            double cpu = load.Average(v => (double)v.Value.ComoUInt64());

            if (cpu >= 90)
            {
                if (++rt.CpuStreak >= 2)
                    Alarms.Disparar(d.Id, name, "cpu", Severidade.Warning, "CPU alta", $"Uso médio de CPU em {cpu:0}%.");
            }
            else if (cpu < 80)
            {
                rt.CpuStreak = 0;
                Alarms.Limpar(d.Id, "cpu");
            }
            return cpu;
        }
        catch (ExcecaoSnmp)
        {
            return null;
        }
    }

    private async Task<IReadOnlyList<VizinhoSnmp>> DescobrirVizinhosAsync(
        IPEndPoint endpoint, DispositivoInventariado device, Runtime rt, CancellationToken ct)
    {
        async Task<List<VariavelSnmp>> PercorrerOuVazio(string oid)
        {
            try { return await _client.PercorrerAsync(endpoint, device, oid, ct); }
            catch (Exception ex) when (ex is ExcecaoSnmp or SocketException or IOException) { return []; }
        }

        var result = new List<VizinhoSnmp>();

        var lldpNames = await PercorrerOuVazio(LldpRemSysName);
        if (lldpNames.Count > 0)
        {
            var ports = (await PercorrerOuVazio(LldpRemPortId)).ToDictionary(p => p.Oid[(LldpRemPortId.Length + 1)..], p => p.Value.ComoTexto());
            var localPorts = (await PercorrerOuVazio(LldpLocPortDesc)).ToDictionary(p => p.Oid[(LldpLocPortDesc.Length + 1)..], p => p.Value.ComoTexto());

            foreach (var n in lldpNames)
            {
                string key = n.Oid[(LldpRemSysName.Length + 1)..];
                var parts = key.Split('.');
                string localNumber = parts.Length >= 2 ? parts[1] : "?";
                result.Add(new VizinhoSnmp("LLDP",
                    localPorts.GetValueOrDefault(localNumber, $"porta {localNumber}"),
                    n.Value.ComoTexto(),
                    ports.GetValueOrDefault(key, ""),
                    null));
            }
        }

        var cdpNames = await PercorrerOuVazio(CdpDeviceId);
        if (cdpNames.Count > 0)
        {
            var ports = (await PercorrerOuVazio(CdpDevicePort)).ToDictionary(p => p.Oid[(CdpDevicePort.Length + 1)..], p => p.Value.ComoTexto());
            var addresses = (await PercorrerOuVazio(CdpAddress)).ToDictionary(
                p => p.Oid[(CdpAddress.Length + 1)..],
                p => p.Value.Bytes is { Length: 4 } b ? new IPAddress(b).ToString() : null);

            foreach (var n in cdpNames)
            {
                string key = n.Oid[(CdpDeviceId.Length + 1)..];
                string ifIndex = key.Split('.')[0];
                string local = int.TryParse(ifIndex, out int idx) && rt.Static.TryGetValue(idx, out var st) ? st.Name : $"ifIndex {ifIndex}";
                result.Add(new VizinhoSnmp("CDP", local, n.Value.ComoTexto(), ports.GetValueOrDefault(key, ""), addresses.GetValueOrDefault(key)));
            }
        }

        return result;
    }

    public static async Task<string> TestarAsync(DispositivoInventariado device, CancellationToken ct)
    {
        var ip = IPAddress.TryParse(device.Address, out var parsed)
            ? parsed
            : (await Dns.GetHostAddressesAsync(device.Address, ct)).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)
              ?? throw new ExcecaoSnmp($"Não foi possível resolver \"{device.Address}\".");

        var vars = await new ClienteSnmp().ConsultarAsync(
            new IPEndPoint(ip, device.SnmpPort), device,
            [SysUpTime, SysName, SysDescr], ct, 3000);

        string descr = ObterTexto(vars, SysDescr);
        int cut = descr.IndexOfAny(['\r', '\n']);
        if (cut >= 0) descr = descr[..cut];
        if (descr.Length > 90) descr = descr[..90];

        var ticks = vars.FirstOrDefault(v => v.Oid == SysUpTime)?.Value.ComoUInt64() ?? 0;
        return $"SNMP respondeu: nome \"{ObterTexto(vars, SysName)}\", uptime {FormatarTempoAtivo(ticks)}, {descr}";
    }

    private async Task<IPAddress?> ResolverEnderecoAsync(DispositivoInventariado d, Runtime rt, CancellationToken ct)
    {
        if (rt.Address is not null && DateTime.Now - rt.AddressAt < TimeSpan.FromMinutes(5)) return rt.Address;

        IPAddress? ip = IPAddress.TryParse(d.Address, out var parsed) ? parsed : null;
        if (ip is null)
        {
            try
            {
                var all = await Dns.GetHostAddressesAsync(d.Address, ct);
                ip = all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            }
            catch (SocketException)
            {
                ip = null;
            }
        }

        rt.Address = ip;
        rt.AddressAt = DateTime.Now;
        return ip;
    }

    private static string ObterTexto(IReadOnlyList<VariavelSnmp> vars, string oid) =>
        vars.FirstOrDefault(v => v.Oid == oid)?.Value is { IsMissing: false } value ? value.ComoTexto() : "";

    private static string FormatarTempoAtivo(ulong ticks)
    {
        var t = TimeSpan.FromSeconds(ticks / 100.0);
        return $"{(int)t.TotalDays} d {t.Hours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }
}
