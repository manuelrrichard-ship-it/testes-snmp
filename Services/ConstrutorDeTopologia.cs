using System.Net;
using System.Net.Sockets;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public static class ConstrutorDeTopologia
{
    private const int MaxFlows = 25;

    public sealed record TaxaDeFluxo(IPAddress Src, IPAddress Dst, long Bytes, double Bps);

    public static GrafoDeTopologia Construir(
        IReadOnlyList<LinhaDeDispositivo> devices,
        InformacaoDeAdaptador? local,
        IReadOnlyList<InformacaoDeVizinho> captureNeighbors,
        IReadOnlyList<TaxaDeFluxo> flows,
        Func<IPAddress, string?> hostname)
    {
        var nodes = new Dictionary<string, NoTopologico>();
        var ipToNode = new Dictionary<string, string>();
        var edges = new Dictionary<string, ArestaTopologica>();

        void AdicionarNo(NoTopologico node)
        {
            if (!nodes.TryGetValue(node.Id, out var old)) nodes[node.Id] = node;
            else if (node.Alarm && !old.Alarm) nodes[node.Id] = old with { Alarm = true };
        }

        void AdicionarAresta(string from, string to, bool isLink, string label, double weight)
        {
            if (from == to) return;
            string key = string.CompareOrdinal(from, to) < 0 ? $"{from}|{to}|{isLink}" : $"{to}|{from}|{isLink}";
            if (edges.TryGetValue(key, out var existing))
                edges[key] = existing with { Weight = existing.Weight + weight, Label = isLink ? existing.Label : label };
            else
                edges[key] = new ArestaTopologica(from, to, isLink, label, weight);
        }

        if (local?.LocalIp is { } localIp)
        {
            AdicionarNo(new NoTopologico("local", "Este computador", localIp.ToString(), TipoDeNoTopologico.Local, false));
            ipToNode[localIp.ToString()] = "local";
        }
        if (local?.Gateway is { } gateway)
        {
            AdicionarNo(new NoTopologico(gateway.ToString(), "Gateway", gateway.ToString(), TipoDeNoTopologico.Gateway, false));
            ipToNode[gateway.ToString()] = gateway.ToString();
            if (nodes.ContainsKey("local")) AdicionarAresta("local", gateway.ToString(), true, local.Name, 0);
        }

        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in devices)
        {
            bool isIp = IPAddress.TryParse(row.Address, out var ip);
            string id = isIp ? ip!.ToString() : $"dev:{row.Id}";
            var kind = row.Type switch
            {
                "Roteador" => TipoDeNoTopologico.Gateway,
                "Switch" or "OLT" or "Transporte óptico" => TipoDeNoTopologico.Switch,
                _ => TipoDeNoTopologico.Device
            };

            bool alarm = row.Status == Alcancabilidade.Offline || row.AlarmCount > 0;
            if (ipToNode.TryGetValue(id, out var existingId)) id = existingId;
            AdicionarNo(new NoTopologico(id, row.Name, row.Address, kind, alarm));
            if (nodes[id].Kind == TipoDeNoTopologico.Gateway && kind == TipoDeNoTopologico.Switch) {                                  }
            else nodes[id] = nodes[id] with { Label = row.Name, Kind = kind, Alarm = alarm };

            if (isIp) ipToNode[ip!.ToString()] = id;
            byName[row.Name] = id;
        }

        foreach (var n in captureNeighbors)
        {
            var ipv4 = n.ManagementIps.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            string id = ipv4 is not null && ipToNode.TryGetValue(ipv4.ToString(), out var known) ? known
                : byName.TryGetValue(n.DeviceId, out var named) ? named
                : ipv4?.ToString() ?? $"nbr:{n.DeviceId}";

            var kind = (n.Capabilities ?? "").Contains("Roteador", StringComparison.OrdinalIgnoreCase) ? TipoDeNoTopologico.Gateway
                : TipoDeNoTopologico.Switch;
            AdicionarNo(new NoTopologico(id, n.DeviceId, ipv4?.ToString() ?? n.Protocol, kind, false));
            if (ipv4 is not null) ipToNode.TryAdd(ipv4.ToString(), id);

            if (nodes.ContainsKey("local"))
                AdicionarAresta("local", id, true, $"{n.Interface} ↔ {n.PortId ?? "?"}", 0);
        }

        foreach (var row in devices)
        {
            if (row.LastSnapshot?.Neighbors is not { Count: > 0 } neighbors) continue;

            string from = ipToNode.GetValueOrDefault(row.Address, byName.GetValueOrDefault(row.Name, $"dev:{row.Id}"));
            if (!nodes.ContainsKey(from)) continue;

            foreach (var n in neighbors)
            {
                string id = n.RemoteIp is not null && ipToNode.TryGetValue(n.RemoteIp, out var byIp) ? byIp
                    : byName.TryGetValue(n.RemoteName, out var byNm) ? byNm
                    : n.RemoteIp ?? $"nbr:{n.RemoteName}";

                AdicionarNo(new NoTopologico(id, n.RemoteName, n.RemoteIp ?? n.Protocol, TipoDeNoTopologico.Switch, false));
                if (n.RemoteIp is not null) ipToNode.TryAdd(n.RemoteIp, id);
                AdicionarAresta(from, id, true, $"{n.LocalPort} ↔ {n.RemotePort}".Trim(' ', '↔'), 0);
            }
        }

        var pairs = new Dictionary<(string, string), (long Bytes, double Bps)>();
        foreach (var f in flows)
        {
            if (EhRuido(f.Src) || EhRuido(f.Dst)) continue;

            string a = NodeFor(f.Src), b = NodeFor(f.Dst);
            if (a == b) continue;

            var key = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
            pairs[key] = pairs.TryGetValue(key, out var acc) ? (acc.Bytes + f.Bytes, acc.Bps + f.Bps) : (f.Bytes, f.Bps);
        }

        foreach (var ((a, b), value) in pairs.OrderByDescending(p => p.Value.Bytes).Take(MaxFlows))
        {
            double weight = value.Bps > 0 ? value.Bps : value.Bytes / 60.0;
            string label = value.Bps > 0 ? FormatadorDeBytes.FormatarTaxa(value.Bps) : FormatadorDeBytes.FormatarTamanho(value.Bytes);
            AdicionarAresta(a, b, false, label, weight);
        }

        return new GrafoDeTopologia(nodes.Values.ToList(), edges.Values.ToList());

        string NodeFor(IPAddress ip)
        {
            string text = ip.ToString();
            if (ipToNode.TryGetValue(text, out var id)) return id;

            if (!PoliticaDeAlvos.EhPermitido(ip))
            {
                AdicionarNo(new NoTopologico("internet", "Internet", "endereços públicos", TipoDeNoTopologico.Internet, false));
                return "internet";
            }

            AdicionarNo(new NoTopologico(text, hostname(ip) ?? text, hostname(ip) is null ? "host" : text, TipoDeNoTopologico.Host, false));
            ipToNode[text] = text;
            return text;
        }
    }

    private static bool EhRuido(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b[0] >= 224 || b[3] == 255 || (b[0] == 0 && b[1] == 0 && b[2] == 0 && b[3] == 0);
    }
}
