namespace Netgatewaysaver.Models;

public sealed record EntradaDeRota(string Device, string DeviceIp, string Destination, string Mask,
    string NextHop, int IfIndex, long? Metric, string Protocol, string Oid);

public sealed record LigacaoDeRoteamento(string From, string To, long Cost, double CapacityBps, string Protocol, int InterfaceIndex = 0, string InterfaceName = "", string RouterId = "", string Oid = "")
{
    public string CapacityText => CapacityBps > 0 && double.IsFinite(CapacityBps)
        ? $"{CapacityBps / 1_000_000d:0.##} Mbps"
        : "Não informada";
}
public sealed record CaminhoDeRoteamento(IReadOnlyList<string> Nodes, long TotalCost, double BottleneckBps, string Protocol)
{
    public string PathText => string.Join("  →  ", Nodes);
    public string CapacityText => BottleneckBps > 0 ? $"{BottleneckBps / 1_000_000:0.##} Mbps" : "Não informada";
}

public sealed record EntradaMac(string Device, string Mac, string PortIndex, string Status, int InterfaceIndex = 0, string InterfaceName = "");

public sealed record RotaBgp(string Device, string PeerAddress, string Prefix, string NextHop, string AsPath, string Med, string LocalPref, bool? IsBest, string Oid);

public sealed record VizinhoDeRoteamento(string Device, string LocalAddress, string PeerAddress, string AsNumber,
    string State, string Oid);

public sealed record EstadoDoOid(string Device, string Oid, string Value);
public sealed record NoOid(string Name, string Oid, string Value, IReadOnlyList<NoOid> Children);
public sealed record ResultadoDaBuscaDeRede(string Kind, string Value, string Device, string Detail);
