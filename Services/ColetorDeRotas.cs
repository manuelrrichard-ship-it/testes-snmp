using System.Net;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class ColetorDeRotas
{
    private readonly ClienteSnmp _client = new();

    private const string IpRouteTable = "1.3.6.1.2.1.4.21.1";
    private const string BgpPeerTable = "1.3.6.1.2.1.15.3.1";
    private const string OspfNeighborTable = "1.3.6.1.2.1.14.10.1";
    private const string OspfIfMetricTable = "1.3.6.1.2.1.14.7.1";
    private const string BgpPathAttrTable = "1.3.6.1.2.1.15.6.1";
    private const string EntitySerialTable = "1.3.6.1.2.1.47.1.1.1.1.11";
    private const string BridgeFdbTable = "1.3.6.1.2.1.17.4.3.1";

    public async Task<(List<EntradaDeRota> Routes, List<VizinhoDeRoteamento> BgpPeers, List<LigacaoDeRoteamento> OspfLinks, List<RotaBgp> BgpRoutes, string SerialNumber, List<EntradaMac> MacEntries, List<EstadoDoOid> Oids)> ColetarAsync(
        DispositivoInventariado device, CancellationToken ct)
    {
        if (!IPAddress.TryParse(device.Address, out var address)
            || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            throw new FormatException($"Informe um endereço IPv4 válido para a coleta de roteamento: {device.Address}");
        var endpoint = new IPEndPoint(address, device.SnmpPort);
        var routesTask = _client.PercorrerAsync(endpoint, device, IpRouteTable, ct, maxItems: 2500);
        var bgpTask = _client.PercorrerAsync(endpoint, device, BgpPeerTable, ct, maxItems: 1500);
        var ospfTask = _client.PercorrerAsync(endpoint, device, OspfNeighborTable, ct, maxItems: 1500);
        var metricTask = _client.PercorrerAsync(endpoint, device, OspfIfMetricTable, ct, maxItems: 1000);
        var bgpRoutesTask = _client.PercorrerAsync(endpoint, device, BgpPathAttrTable, ct, maxItems: 5000);
        var serialTask = _client.PercorrerAsync(endpoint, device, EntitySerialTable, ct, maxItems: 300);
        var fdbTask = _client.PercorrerAsync(endpoint, device, BridgeFdbTable, ct, maxItems: 5000);
        await Task.WhenAll(routesTask, bgpTask, ospfTask, metricTask, bgpRoutesTask, serialTask, fdbTask);
        var routeVars = await routesTask; var bgpVars = await bgpTask; var ospfVars = await ospfTask; var metricVars = await metricTask; var bgpRouteVars = await bgpRoutesTask; var serialVars = await serialTask; var fdbVars = await fdbTask;

        var rows = new Dictionary<string, Dictionary<string, ValorSnmp>>();
        foreach (var v in routeVars)
        {
            const string root = IpRouteTable + ".";
            if (!v.Oid.StartsWith(root, StringComparison.Ordinal)) continue;
            var suffix = v.Oid[root.Length..].Split('.');
            if (suffix.Length < 2) continue;
            string column = suffix[0], index = string.Join(".", suffix.Skip(1));
            if (!rows.TryGetValue(index, out var row)) rows[index] = row = new();
            row[column] = v.Value;
        }
        var routes = new List<EntradaDeRota>();
        foreach (var pair in rows)
        {
            var row = pair.Value;
            string dest = row.TryGetValue("1", out var d) ? d.ComoTexto() : pair.Key;
            string next = row.TryGetValue("7", out var n) ? n.ComoTexto() : "";
            string mask = row.TryGetValue("11", out var m) ? m.ComoTexto() : "";
            if (dest.Length == 0 || next.Length == 0) continue;
            int.TryParse(row.TryGetValue("2", out var ix) ? ix.ComoTexto() : "0", out int ifIndex);
            long.TryParse(row.TryGetValue("3", out var mt) ? mt.ComoTexto() : "1", out long metric);
            routes.Add(new EntradaDeRota(device.Name, device.Address, dest, mask, next, ifIndex,
                Math.Max(1, metric), "IP-MIB", IpRouteTable));
        }

        var peerRows = new Dictionary<string, Dictionary<string, ValorSnmp>>();
        foreach (var v in bgpVars)
        {
            const string root = BgpPeerTable + ".";
            if (!v.Oid.StartsWith(root, StringComparison.Ordinal)) continue;
            var suffix = v.Oid[root.Length..].Split('.');
            if (suffix.Length < 5) continue;
            string column = suffix[0], index = string.Join(".", suffix.Skip(1));
            if (!peerRows.TryGetValue(index, out var row)) peerRows[index] = row = new();
            row[column] = v.Value;
        }
        var peers = new List<VizinhoDeRoteamento>();
        foreach (var pair in peerRows)
        {
            var row = pair.Value;
            string peerIp = pair.Key;
            string local = row.TryGetValue("5", out var la) ? la.ComoTexto() : "—";
            string remote = row.TryGetValue("7", out var ra) ? ra.ComoTexto() : peerIp;
            string asn = row.TryGetValue("9", out var av) ? av.ComoTexto() : "—";
            string stateValue = row.TryGetValue("2", out var st) ? st.ComoTexto() : "0";
            string state = stateValue switch { "1" => "Idle", "2" => "Connect", "3" => "Active", "4" => "OpenSent", "5" => "OpenConfirm", "6" => "Established", _ => "Desconhecido" };
            peers.Add(new VizinhoDeRoteamento(device.Name, local, remote, asn, state, BgpPeerTable));
        }

        var bgpRouteRows = new Dictionary<string, Dictionary<string, ValorSnmp>>();
        foreach (var v in bgpRouteVars)
        {
            string root = BgpPathAttrTable + ".";
            if (!v.Oid.StartsWith(root, StringComparison.Ordinal)) continue;
            var suffix = v.Oid[root.Length..].Split('.');
            if (suffix.Length < 10) continue;
            string column = suffix[0], index = string.Join(".", suffix.Skip(1));
            if (!bgpRouteRows.TryGetValue(index, out var row)) bgpRouteRows[index] = row = new();
            row[column] = v.Value;
        }
        var bgpRoutes = new List<RotaBgp>();
        foreach (var pair in bgpRouteRows)
        {
            var parts = pair.Key.Split('.');
            if (parts.Length < 9 || !parts.Take(4).All(x => byte.TryParse(x, out _)) || !parts.Skip(5).Take(4).All(x => byte.TryParse(x, out _))) continue;
            string prefix = string.Join(".", parts.Take(4));
            string prefixLength = parts[4];
            string peerIp = string.Join(".", parts.Skip(5).Take(4));
            var row = pair.Value;
            string nextHop = row.TryGetValue("6", out var nh) ? nh.ComoTexto() : "";
            string asPath = row.TryGetValue("5", out var ap) ? DecodeAsPath(ap.Bytes) : ap?.ComoTexto() ?? "";
            string med = row.TryGetValue("7", out var medv) ? medv.ComoTexto() : "—";
            string localPref = row.TryGetValue("8", out var lp) ? lp.ComoTexto() : "—";
            bool best = row.TryGetValue("13", out var bv) && bv.ComoTexto() == "1";
            bgpRoutes.Add(new RotaBgp(device.Name, peerIp, $"{prefix}/{prefixLength}", nextHop, asPath, med, localPref, best, BgpPathAttrTable));
        }

        var metricValues = metricVars.Where(v => v.Oid.StartsWith(OspfIfMetricTable + ".4.", StringComparison.Ordinal))
            .Select(v => v.Value.ComoUInt64()).Where(v => v > 0).ToList();
        long ospfCost = metricValues.Count > 0 ? (long)Math.Min(metricValues.Min(), (ulong)long.MaxValue) : 0;
        var ospfRows = new Dictionary<string, Dictionary<string, ValorSnmp>>();
        foreach (var v in ospfVars)
        {
            string root = OspfNeighborTable + ".";
            if (!v.Oid.StartsWith(root, StringComparison.Ordinal)) continue;
            var suffix = v.Oid[root.Length..].Split('.');
            if (suffix.Length < 5) continue;
            string column = suffix[0], index = string.Join(".", suffix.Skip(1));
            if (!ospfRows.TryGetValue(index, out var row)) ospfRows[index] = row = new();
            row[column] = v.Value;
        }
        var ospfLinks = new List<LigacaoDeRoteamento>();
        foreach (var pair in ospfRows)
        {
            string[] octets = pair.Key.Split('.');
            if (octets.Length < 4 || !octets.Take(4).All(x => byte.TryParse(x, out _))) continue;
            string neighborIp = string.Join(".", octets.Take(4));
            string state = pair.Value.TryGetValue("6", out var stateValue) ? stateValue.ComoTexto() : "0";
            if (state != "8" || !IPAddress.TryParse(neighborIp, out _) || ospfCost <= 0) continue;
            ospfLinks.Add(new LigacaoDeRoteamento(device.Address, neighborIp, ospfCost, 0, "OSPF"));
        }

        string serial = serialVars.Select(v => v.Value.ComoTexto()).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v) && v != "—") ?? "";
        var fdbRows = new Dictionary<string, Dictionary<string, ValorSnmp>>();
        foreach (var v in fdbVars)
        {
            string root = BridgeFdbTable + ".";
            if (!v.Oid.StartsWith(root, StringComparison.Ordinal)) continue;
            var suffix = v.Oid[root.Length..].Split('.');
            if (suffix.Length < 7) continue;
            string column = suffix[0], index = string.Join(".", suffix.Skip(1));
            if (!fdbRows.TryGetValue(index, out var row)) fdbRows[index] = row = new();
            row[column] = v.Value;
        }
        var macEntries = fdbRows.Select(pair =>
        {
            string mac = pair.Value.TryGetValue("1", out var addressValue) ? addressValue.ComoTexto() : string.Join(":", pair.Key.Split('.').Select(x => byte.TryParse(x, out var b) ? b.ToString("x2") : "00"));
            string port = pair.Value.TryGetValue("2", out var portValue) ? portValue.ComoTexto() : "—";
            string status = pair.Value.TryGetValue("3", out var statusValue) ? statusValue.ComoTexto() : "—";
            return new EntradaMac(device.Name, mac, port, status);
        }).Where(m => m.Mac.Contains(':')).ToList();
        var oidSnapshots = routeVars.Concat(bgpVars).Concat(ospfVars).Concat(metricVars)
            .Concat(bgpRouteVars).Concat(serialVars).Concat(fdbVars)
            .Select(variable => new EstadoDoOid($"{device.Name} ({device.Address})", variable.Oid, variable.Value.ComoTexto()))
            .ToList();

        return (routes, peers, ospfLinks, bgpRoutes, serial, macEntries, oidSnapshots);
    }

    private static string DecodeAsPath(byte[]? bytes)
    {
        if (bytes is null || bytes.Length < 2) return "—";
        var values = new List<string>(); int p = 0;
        while (p + 2 <= bytes.Length)
        {
            byte type = bytes[p++], count = bytes[p++];
            if (p + count * 2 > bytes.Length) return Convert.ToHexString(bytes);
            var segment = new List<string>();
            for (int i = 0; i < count; i++) { int asn = (bytes[p] << 8) | bytes[p + 1]; p += 2; segment.Add(asn.ToString()); }
            values.Add(type == 1 ? "{" + string.Join(",", segment) + "}" : string.Join(" ", segment));
        }
        return values.Count == 0 ? "—" : string.Join(" ", values);
    }
}
