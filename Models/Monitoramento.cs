using CommunityToolkit.Mvvm.ComponentModel;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Models;

public enum Alcancabilidade { Unknown, Online, Offline }

public sealed class DispositivoInventariado
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Type { get; set; } = "Switch";
    public string Vendor { get; set; } = "";
    public string Location { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public bool SnmpEnabled { get; set; } = true;
    public int SnmpPort { get; set; } = 161;

    public int SnmpVersion { get; set; } = 1;

    public string SnmpV3UserName { get; set; } = "";

    public string SnmpV3AuthenticationPassword { get; set; } = "";

    public string SnmpV3PrivacyPassword { get; set; } = "";

    public int PollSeconds { get; set; } = 30;

    public string Community { get; set; } = "";
}

public sealed record EstatisticaDeInterface(
    int Index, string Name, string Alias, bool AdminUp, bool OperUp,
    double SpeedBps, double InBps, double OutBps, long ErrorsDelta)
{
    public double UtilPercent => SpeedBps > 0 ? Math.Min(100, Math.Max(InBps, OutBps) / SpeedBps * 100) : 0;
    public string StatusText => !AdminUp ? "Desativada" : OperUp ? "Ativa" : "Sem link";
    public string SpeedText => SpeedBps > 0 ? FormatadorDeBytes.FormatarTaxa(SpeedBps) : "—";
    public string InText => FormatadorDeBytes.FormatarTaxa(InBps);
    public string OutText => FormatadorDeBytes.FormatarTaxa(OutBps);
    public string UtilText => SpeedBps > 0 ? $"{UtilPercent:0.#}%" : "—";
}

public sealed record VizinhoSnmp(string Protocol, string LocalPort, string RemoteName, string RemotePort, string? RemoteIp);

public sealed record EstadoDoDispositivo(
    Guid Id,
    DateTime At,
    bool Reachable,
    string? Error,
    string SysName,
    string SysDescr,
    TimeSpan? Uptime,
    double? CpuPercent,
    IReadOnlyList<EstatisticaDeInterface> Interfaces,
    double TotalInBps,
    double TotalOutBps,
    int Failures,
    IReadOnlyList<VizinhoSnmp>? Neighbors);

public sealed record LinhaDeAlarme(
    Severidade Severidade, string Device, string Title, string Detail,
    string Since, string Last, int Count, string State);

public sealed record SerieDoGrafico(string Name, double[] Values, string BrushKey);

public partial class LinhaDeDispositivo : ObservableObject
{
    public LinhaDeDispositivo(DispositivoInventariado device) => Device = device;

    public DispositivoInventariado Device { get; private set; }
    public Guid Id => Device.Id;
    public string Name => Device.Name;
    public string Address => Device.Address;
    public string Type => Device.Type;
    public string Vendor => Device.Vendor;
    public string Location => Device.Location;
    public string SerialNumber => Device.SerialNumber;

    public EstadoDoDispositivo? LastSnapshot { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText)), NotifyPropertyChangedFor(nameof(StatusSeverity))]
    private Alcancabilidade _status;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText)), NotifyPropertyChangedFor(nameof(StatusSeverity))]
    private int _failures;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText)), NotifyPropertyChangedFor(nameof(StatusSeverity))]
    private int _alarmCount;

    [ObservableProperty] private string _sysDescr = "";
    [ObservableProperty] private string _uptimeText = "—";
    [ObservableProperty] private string _cpuText = "—";
    [ObservableProperty] private string _interfacesText = "—";
    [ObservableProperty] private string _inText = "—";
    [ObservableProperty] private string _outText = "—";
    [ObservableProperty] private string _lastPollText = "—";
    [ObservableProperty] private string _errorText = "";

    public string StatusText => !Device.SnmpEnabled ? "Sem SNMP"
        : Status switch
        {
            Alcancabilidade.Online => AlarmCount > 0 ? $"Alarme ({AlarmCount})" : "Online",
            Alcancabilidade.Offline => "Offline",
            _ => Failures > 0 ? $"Sem resposta ({Failures})" : "Aguardando"
        };

    public Severidade StatusSeverity => !Device.SnmpEnabled ? Severidade.Info
        : Status switch
        {
            Alcancabilidade.Online => AlarmCount > 0 ? Severidade.Warning : Severidade.Ok,
            Alcancabilidade.Offline => Severidade.Critical,
            _ => Failures > 0 ? Severidade.Warning : Severidade.Info
        };

    public void Replace(DispositivoInventariado device)
    {
        Device = device;
        OnPropertyChanged(string.Empty);
    }

    public void AplicarEstado(EstadoDoDispositivo s, int alarms)
    {
        LastSnapshot = s;
        Failures = s.Failures;
        AlarmCount = alarms;
        LastPollText = s.At.ToString("HH:mm:ss");
        ErrorText = s.Error ?? "";

        if (s.Reachable) Status = Alcancabilidade.Online;
        else if (s.Failures >= 3) Status = Alcancabilidade.Offline;

        if (!s.Reachable) return;

        int firstLine = s.SysDescr.IndexOfAny(['\r', '\n']);
        SysDescr = firstLine >= 0 ? s.SysDescr[..firstLine] : s.SysDescr;
        UptimeText = s.Uptime is { } u ? $"{(int)u.TotalDays} d {u.Hours:00}:{u.Minutes:00}:{u.Seconds:00}" : "—";
        CpuText = s.CpuPercent is { } cpu ? $"{cpu:0}%" : "—";
        InterfacesText = s.Interfaces.Count == 0 ? "—" : $"{s.Interfaces.Count(i => i.OperUp)} de {s.Interfaces.Count} ativas";
        InText = FormatadorDeBytes.FormatarTaxa(s.TotalInBps);
        OutText = FormatadorDeBytes.FormatarTaxa(s.TotalOutBps);
    }
}

public enum TipoDeNoTopologico { Local, Gateway, Switch, Device, Host, Internet }

public sealed record NoTopologico(string Id, string Label, string Sub, TipoDeNoTopologico Kind, bool Alarm);

public sealed record ArestaTopologica(string From, string To, bool IsLink, string Label, double Weight);

public sealed record GrafoDeTopologia(IReadOnlyList<NoTopologico> Nodes, IReadOnlyList<ArestaTopologica> Edges);
