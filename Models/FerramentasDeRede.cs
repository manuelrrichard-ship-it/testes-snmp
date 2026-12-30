using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Models;

public sealed record InformacaoDeHost(IPAddress Address, string? Mac, double? RttMs);

public sealed record ResultadoDeDescoberta(IReadOnlyList<InformacaoDeHost> Hosts, bool Clamped, int PrefixUsed);

public enum EstadoDaPorta { Open, Closed, Filtered }

public sealed record PortaAberta(int Port, string Service, string? Banner, string? Note, double RttMs);

public sealed record ResumoDaVerificacao(int Total, int Open, int Closed, int Filtered, TimeSpan Elapsed);

public sealed record TrafegoPorIp(uint Ip, long BytesIn, long BytesOut, long PacketsIn, long PacketsOut, double RateBps);

public sealed record TrafegoPorPorta(string Protocol, int Port, string Service, long Bytes)
{
    public string Label => $"{Port} {Service} ({Protocol})";
    public string BytesText => FormatadorDeBytes.FormatarTamanho(Bytes);
}

public sealed record ConexaoLocalExibida(string Protocol, string Local, string Remote, string State, string Process, int? ProcessId = null);

public partial class HostDescoberto : ObservableObject
{
    public required string Ip { get; init; }
    public required string Mac { get; init; }
    public double? RttMs { get; init; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))]
    private string? _hostname;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))]
    private string _role = "";

    public string Label => Hostname is { Length: > 0 } h
        ? (Role.Length > 0 ? $"{h} ({Role})" : h)
        : (Role.Length > 0 ? Role : "—");

    public string RttText => RttMs is { } r ? $"{r:0}" : "—";
}

public partial class LinhaDeTrafego : ObservableObject
{
    public required uint Key { get; init; }
    public required string Ip { get; init; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))]
    private string? _hostname;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))]
    private string _role = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(InText)), NotifyPropertyChangedFor(nameof(TotalBytes))]
    private long _bytesIn;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(OutText)), NotifyPropertyChangedFor(nameof(TotalBytes))]
    private long _bytesOut;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(RateText))]
    private double _rateBps;

    [ObservableProperty] private long _packets;

    public long TotalBytes => BytesIn + BytesOut;
    public string InText => FormatadorDeBytes.FormatarTamanho(BytesIn);
    public string OutText => FormatadorDeBytes.FormatarTamanho(BytesOut);
    public string RateText => FormatadorDeBytes.FormatarTaxa(RateBps);

    public string Label => Hostname is { Length: > 0 } h
        ? (Role.Length > 0 ? $"{h} ({Role})" : h)
        : (Role.Length > 0 ? Role : "—");

    public void Atualizar(TrafegoPorIp t)
    {
        BytesIn = t.BytesIn;
        BytesOut = t.BytesOut;
        RateBps = t.RateBps;
        Packets = t.PacketsIn + t.PacketsOut;
    }
}
