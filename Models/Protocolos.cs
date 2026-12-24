using System.Net;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Models;

public sealed record QuadroDecodificado(
    string Protocol,
    string Source,
    string Destination,
    string Info,
    InformacaoDeVizinho? Neighbor = null,
    IPAddress? HostIp = null,
    string? HostMac = null,
    IPAddress? SrcIp = null,
    IPAddress? DstIp = null);

public sealed record EstadoDoFluxo(IPAddress Src, IPAddress Dst, long Bytes, long Packets);

public sealed record EventoDeQuadro(
    DateTime Time, string Interface, string Protocol, string Source, string Destination, int Length, string Info,
    byte[]? Data = null)
{
    public string TimeText => Time.ToString("HH:mm:ss.fff");
}

public sealed record CampoDePacote(string Layer, string Field, string Value, int Offset, int Length)
{
    public string Bytes => Length <= 0 ? "—" : Length == 1 ? $"{Offset}" : $"{Offset}–{Offset + Length - 1}";
}

public sealed record InformacaoDeVizinho(
    string Interface,
    string Protocol,
    string DeviceId,
    string? PortId,
    string? Platform,
    string? Software,
    string? Capabilities,
    IReadOnlyList<IPAddress> ManagementIps,
    string SourceMac,
    int? Vlan,
    DateTime LastSeen);

public sealed record LinhaDeVizinho(
    string Interface, string Protocol, string Device, string Port, string ManagementIp,
    string Platform, string Capabilities, string Vlan, string Seen, string Mac, string Key);

public sealed record HostObservado(string Interface, IPAddress Ip, string Mac, DateTime LastSeen);

public sealed record LinhaDeProtocolo(string Name, long Packets, long Bytes, double PacketsPerSecond, double Percent)
{
    public string BytesText => FormatadorDeBytes.FormatarTamanho(Bytes);
    public string PpsText => $"{PacketsPerSecond:0}";
    public string PercentText => $"{Percent:0.0}%";
}

public enum TipoDeEventoDeEnlace { Arrived, Removed, Up, Down, Info }

public sealed record EventoDeEnlace(DateTime Time, string Interface, TipoDeEventoDeEnlace Kind, string Message, bool IsWired, bool IsUsb)
{
    public string TimeText => Time.ToString("HH:mm:ss");
}

public sealed record LinhaDeInterface(
    string Name, string Type, string Status, string Speed, string Ipv4, string Mac,
    string DownRate, string UpRate, bool IsUsb, bool IsUp, string Id);
