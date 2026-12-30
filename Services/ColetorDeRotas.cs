using System.Net;
using System.Net.Sockets;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class ColetorDeRotas
{
    private readonly ClienteSnmp _client = new();

    private const string IpRouteTable = "1.3.6.1.2.1.4.21.1";
    private const string IpCidrRouteTable = "1.3.6.1.2.1.4.24.4.1";
    private const string IpAddressTable = "1.3.6.1.2.1.4.20.1";
    private const string BgpPeerTable = "1.3.6.1.2.1.15.3.1";
    private const string OspfNeighborTable = "1.3.6.1.2.1.14.10.1";
    private const string OspfIfMetricTable = "1.3.6.1.2.1.14.8.1";
    private const string BgpPathAttrTable = "1.3.6.1.2.1.15.6.1";
    private const string EntitySerialTable = "1.3.6.1.2.1.47.1.1.1.1.11";
    private const string BridgeFdbTable = "1.3.6.1.2.1.17.4.3.1";
    private const string BridgePortIfIndexTable = "1.3.6.1.2.1.17.1.4.1.2";
    private const string IfNameTable = "1.3.6.1.2.1.31.1.1.1.1";
    private const string IfDescrTable = "1.3.6.1.2.1.2.2.1.2";
    private const string IfHighSpeedTable = "1.3.6.1.2.1.31.1.1.1.15";
    private const string IfSpeedTable = "1.3.6.1.2.1.2.2.1.5";

    public async Task<(List<EntradaDeRota> Routes, List<VizinhoDeRoteamento> BgpPeers, List<LigacaoDeRoteamento> OspfLinks, List<RotaBgp> BgpRoutes, string SerialNumber, List<EntradaMac> MacEntries, List<EstadoDoOid> Oids, int Falhas)> ColetarAsync(
        DispositivoInventariado device, CancellationToken ct)
    {
        if (!IPAddress.TryParse(device.Address, out var address)
            || address.AddressFamily != AddressFamily.InterNetwork)
            throw new FormatException($"Informe um endereço IPv4 válido para a coleta de roteamento: {device.Address}");

        var endpoint = new IPEndPoint(address, device.SnmpPort);
        using var limiteDeConsultas = new SemaphoreSlim(4, 4);

        async Task<List<VariavelSnmp>> Walk(string oid, int maxItems)
        {
            await limiteDeConsultas.WaitAsync(ct);
            try
            {
                return await _client.PercorrerAsync(endpoint, device, oid, ct, maxItems: maxItems);
            }
            finally
            {
                limiteDeConsultas.Release();
            }
        }

        int falhas = 0;
        async Task<List<VariavelSnmp>> WalkOpcional(string oid, int maxItems)
        {
            try
            {
                var dados = await Walk(oid, maxItems);
                if (dados.Count >= maxItems) Interlocked.Increment(ref falhas);
                return dados;
            }
            catch (ExcecaoSnmp) { Interlocked.Increment(ref falhas); return []; }
        }

        var routeTask = WalkOpcional(IpCidrRouteTable, 5000);
        var legacyRouteTask = WalkOpcional(IpRouteTable, 2500);
        var bgpTask = WalkOpcional(BgpPeerTable, 1500);
        var ospfTask = WalkOpcional(OspfNeighborTable, 1500);
        var metricTask = WalkOpcional(OspfIfMetricTable, 1000);
        var ipAddressTask = WalkOpcional(IpAddressTable, 1000);
        var bgpRoutesTask = WalkOpcional(BgpPathAttrTable, 5000);
        var serialTask = WalkOpcional(EntitySerialTable, 300);
        var fdbTask = WalkOpcional(BridgeFdbTable, 5000);
        var bridgePortsTask = WalkOpcional(BridgePortIfIndexTable, 1000);
        var ifNameTask = WalkOpcional(IfNameTable, 1000);
        var ifDescrTask = WalkOpcional(IfDescrTable, 1000);
        var ifHighSpeedTask = WalkOpcional(IfHighSpeedTable, 1000);
        var ifSpeedTask = WalkOpcional(IfSpeedTable, 1000);

        await Task.WhenAll(routeTask, legacyRouteTask, bgpTask, ospfTask, metricTask,
            ipAddressTask, bgpRoutesTask, serialTask, fdbTask, bridgePortsTask,
            ifNameTask, ifDescrTask, ifHighSpeedTask, ifSpeedTask);

        var routeVars = await routeTask;
        var legacyRouteVars = await legacyRouteTask;
        var bgpVars = await bgpTask;
        var ospfVars = await ospfTask;
        var metricVars = await metricTask;
        var ipAddressVars = await ipAddressTask;
        var bgpRouteVars = await bgpRoutesTask;
        var serialVars = await serialTask;
        var fdbVars = await fdbTask;
        var bridgePortVars = await bridgePortsTask;
        var ifNameVars = await ifNameTask;
        var ifDescrVars = await ifDescrTask;
        var ifHighSpeedVars = await ifHighSpeedTask;
        var ifSpeedVars = await ifSpeedTask;

        var routesCidr = LerRotasCidr(device, routeVars);
        var routes = routesCidr.Count > 0
            ? routesCidr
            : LerRotasLegadas(device, legacyRouteVars);

        var peerRows = AgruparLinhas(bgpVars, BgpPeerTable, 5);
        var peers = new List<VizinhoDeRoteamento>();
        foreach (var pair in peerRows)
        {
            var row = pair.Value;
            string peerIp = pair.Key;
            string local = ObterTexto(row, "5", "—");
            string remote = ObterTexto(row, "7", peerIp);
            string asn = ObterTexto(row, "9", "—");
            string stateValue = ObterTexto(row, "2", "0");
            string state = stateValue switch
            {
                "1" => "Idle", "2" => "Connect", "3" => "Active",
                "4" => "OpenSent", "5" => "OpenConfirm", "6" => "Established",
                _ => "Desconhecido"
            };
            peers.Add(new VizinhoDeRoteamento(device.Name, local, remote, asn, state, BgpPeerTable + ".2." + pair.Key));
        }

        var bgpRouteRows = AgruparLinhas(bgpRouteVars, BgpPathAttrTable, 10);
        var bgpRoutes = new List<RotaBgp>();
        foreach (var pair in bgpRouteRows)
        {
            var parts = pair.Key.Split('.');
            if (parts.Length != 9 || !int.TryParse(parts[4], out var bits) || bits is < 0 or > 32 || !parts.Take(4).All(x => byte.TryParse(x, out _))
                || !parts.Skip(5).Take(4).All(x => byte.TryParse(x, out _))) continue;

            string prefix = string.Join(".", parts.Take(4));
            string prefixLength = parts[4];
            string peerIp = string.Join(".", parts.Skip(5).Take(4));
            var row = pair.Value;
            string nextHop = ObterTexto(row, "6", "");
            string asPath = row.TryGetValue("5", out var ap) ? DecodificarCaminhoAs(ap.Bytes) : "—";
            string med = ObterTexto(row, "7", "—");
            if (med == "-1") med = "—";
            string localPref = ObterTexto(row, "8", "—");
            if (localPref == "-1") localPref = "—";
            bool? best = ObterTexto(row, "13", "") switch { "1" => false, "2" => true, _ => null };
            bgpRoutes.Add(new RotaBgp(device.Name, peerIp, $"{prefix}/{prefixLength}", nextHop,
                asPath, med, localPref, best, BgpPathAttrTable + ".6." + pair.Key));
        }

        var ipAddresses = LerEnderecosIpv4(ipAddressVars);
        var ospfMetrics = LerMetricasOspf(metricVars);
        var interfaceNames = LerNomesDeInterface(ifNameVars, ifDescrVars);
        var interfaceSpeeds = LerVelocidadesDeInterface(ifHighSpeedVars, ifSpeedVars);
        var ospfRows = AgruparLinhas(ospfVars, OspfNeighborTable, 5);
        var ospfLinks = new List<LigacaoDeRoteamento>();

        foreach (var pair in ospfRows)
        {
            var index = pair.Key.Split('.');
            if (index.Length < 4 || !index.Take(4).All(x => byte.TryParse(x, out _))) continue;
            string neighborIp = string.Join(".", index.Take(4));
            if (!IPAddress.TryParse(neighborIp, out var neighborAddress)) continue;

            string state = ObterTexto(pair.Value, "6", "0");
            if (state != "8") continue;

            int addressLessIf = index.Length >= 5 && int.TryParse(index[4], out int parsedIf) ? parsedIf : 0;
            var interfaceInfo = ResolverInterfaceDoVizinho(neighborAddress, addressLessIf, ipAddresses, ospfMetrics);
            if (interfaceInfo is null) continue;

            string interfaceName = interfaceNames.GetValueOrDefault(interfaceInfo.Value.IfIndex, $"if{interfaceInfo.Value.IfIndex}");
            double capacity = interfaceSpeeds.GetValueOrDefault(interfaceInfo.Value.IfIndex, 0d);
            ospfLinks.Add(new LigacaoDeRoteamento(device.Address, neighborIp,
                interfaceInfo.Value.Cost, capacity, "OSPF", interfaceInfo.Value.IfIndex, interfaceName,
                ObterTexto(pair.Value, "3", "—"), OspfNeighborTable + ".6." + pair.Key));
        }

        string serial = serialVars.Select(v => v.Value.ComoTexto())
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v) && v != "—") ?? "";

        var bridgePortToIfIndex = LerMapeamentoDePortas(bridgePortVars, BridgePortIfIndexTable);
        var fdbRows = AgruparLinhas(fdbVars, BridgeFdbTable, 7);
        var macEntries = new List<EntradaMac>(fdbRows.Count);
        foreach (var pair in fdbRows)
        {
            string mac = pair.Value.TryGetValue("1", out var addressValue) && addressValue.Bytes is {Length:6} b
                ? string.Join(":", b.Select(x=>x.ToString("X2")))
                : FormatarMacDoIndice(pair.Key);
            string bridgePort = ObterTexto(pair.Value, "2", "0");
            string status = TraduzirStatusFdb(ObterTexto(pair.Value, "3", "—"));
            int ifIndex = int.TryParse(bridgePort, out int portNumber)
                ? bridgePortToIfIndex.GetValueOrDefault(portNumber)
                : 0;
            string interfaceName = ifIndex > 0
                ? interfaceNames.GetValueOrDefault(ifIndex, $"if{ifIndex}")
                : "Não mapeada";

            if (mac.Contains(':'))
                macEntries.Add(new EntradaMac(device.Name, mac, bridgePort, status, ifIndex, interfaceName));
        }

        var oidSnapshots = routeVars.Concat(legacyRouteVars).Concat(bgpVars).Concat(ospfVars)
            .Concat(metricVars).Concat(ipAddressVars).Concat(bgpRouteVars).Concat(serialVars)
            .Concat(fdbVars).Concat(bridgePortVars).Concat(ifNameVars).Concat(ifDescrVars)
            .Concat(ifHighSpeedVars).Concat(ifSpeedVars)
            .Select(variable => new EstadoDoOid($"{device.Name} ({device.Address})",
                variable.Oid, variable.Value.ComoTexto())).ToList();

        if (oidSnapshots.Count == 0) throw new ExcecaoSnmp("Nenhuma tabela SNMP retornou dados.");
        return (routes, peers, ospfLinks, bgpRoutes, serial, macEntries, oidSnapshots, falhas);
    }

    private static List<EntradaDeRota> LerRotasCidr(DispositivoInventariado device, List<VariavelSnmp> variables)
    {
        var rows = AgruparLinhas(variables, IpCidrRouteTable, 13);
        var routes = new List<EntradaDeRota>(rows.Count);
        foreach (var pair in rows)
        {
            var parts = pair.Key.Split('.');
            if (parts.Length != 13 || !parts.Take(8).All(x => byte.TryParse(x, out _))
                || !parts.Skip(9).Take(4).All(x => byte.TryParse(x, out _))) continue;

            string destination = string.Join(".", parts.Take(4));
            string mask = string.Join(".", parts.Skip(4).Take(4));
            string nextHop = string.Join(".", parts.Skip(9).Take(4));
            var row = pair.Value;
            int ifIndex = (int)Math.Clamp(ObterInteiro(row, "5", 0), 0, int.MaxValue);
            int routeType = (int)ObterInteiro(row, "6", 0);
            if (routeType == 2) continue;
            long metricInformada = ObterInteiro(row, "11", -1);
            long? metric = metricInformada >= 0 ? metricInformada : null;
            string protocol = TraduzirProtocoloRota(ObterTexto(row, "7", "0"));
            routes.Add(new EntradaDeRota(device.Name, device.Address, destination, mask,
                nextHop, ifIndex, metric, protocol, IpCidrRouteTable + ".4." + pair.Key));
        }
        return routes;
    }

    private static List<EntradaDeRota> LerRotasLegadas(DispositivoInventariado device, List<VariavelSnmp> variables)
    {
        var rows = AgruparLinhas(variables, IpRouteTable, 2);
        var routes = new List<EntradaDeRota>(rows.Count);
        foreach (var pair in rows)
        {
            string destination = ObterTexto(pair.Value, "1", pair.Key);
            string nextHop = ObterTexto(pair.Value, "7", "");
            string mask = ObterTexto(pair.Value, "11", "");
            if (destination.Length == 0 || nextHop.Length == 0) continue;
            int ifIndex = (int)Math.Clamp(ObterInteiro(pair.Value, "2", 0), 0, int.MaxValue);
            long metricInformada = ObterInteiro(pair.Value, "3", -1);
            long? metric = metricInformada >= 0 ? metricInformada : null;
            routes.Add(new EntradaDeRota(device.Name, device.Address, destination, mask,
                nextHop, ifIndex, metric, "IP-MIB legado", IpRouteTable + ".7." + pair.Key));
        }
        return routes;
    }

    private static Dictionary<string, Dictionary<string, ValorSnmp>> AgruparLinhas(
        IEnumerable<VariavelSnmp> variables, string rootOid, int minimumSuffixLength)
    {
        var rows = new Dictionary<string, Dictionary<string, ValorSnmp>>(StringComparer.Ordinal);
        string prefix = rootOid + ".";
        foreach (var variable in variables)
        {
            if (!variable.Oid.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var suffix = variable.Oid[prefix.Length..].Split('.');
            if (suffix.Length < minimumSuffixLength || suffix.Length < 2) continue;
            string column = suffix[0];
            string index = string.Join(".", suffix.Skip(1));
            if (!rows.TryGetValue(index, out var row)) rows[index] = row = new Dictionary<string, ValorSnmp>();
            row[column] = variable.Value;
        }
        return rows;
    }

    private static List<EnderecoIpv4DeInterface> LerEnderecosIpv4(List<VariavelSnmp> variables)
    {
        var rows = AgruparLinhas(variables, IpAddressTable, 5);
        var result = new List<EnderecoIpv4DeInterface>();
        foreach (var pair in rows)
        {
            if (!TentarLerIpv4(pair.Key, out var address)) continue;
            int ifIndex = (int)Math.Clamp(ObterInteiro(pair.Value, "2", 0), 0, int.MaxValue);
            if (ifIndex <= 0 || !IPAddress.TryParse(ObterTexto(pair.Value, "3", ""), out var mask)) continue;
            result.Add(new EnderecoIpv4DeInterface(address, mask, ifIndex));
        }
        return result;
    }

    private static List<MetricaOspf> LerMetricasOspf(List<VariavelSnmp> variables)
    {
        string prefix = OspfIfMetricTable + ".4.";
        var result = new List<MetricaOspf>();
        foreach (var variable in variables)
        {
            if (!variable.Oid.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var index = variable.Oid[prefix.Length..].Split('.');
            if (index.Length != 6 || !index.Take(4).All(x => byte.TryParse(x, out _))
                || !int.TryParse(index[4], out int addressLessIf)
                || !int.TryParse(index[5], out int tos) || tos != 0) continue;
            if (!IPAddress.TryParse(string.Join(".", index.Take(4)), out var localAddress)) continue;
            ulong cost = variable.Value.ComoUInt64();
            if (cost is 0 or > 0xFFFFFF) continue;
            result.Add(new MetricaOspf(localAddress, addressLessIf, (long)cost));
        }
        return result;
    }

    private static (int IfIndex, long Cost)? ResolverInterfaceDoVizinho(
        IPAddress neighbor, int addressLessIf, List<EnderecoIpv4DeInterface> addresses, List<MetricaOspf> metrics)
    {
        if (addressLessIf > 0)
        {
            var candidates = metrics.Where(m => m.AddressLessIf == addressLessIf).Select(m => m.Cost).Distinct().ToList();
            return candidates.Count == 1 ? (addressLessIf, candidates[0]) : null;
        }

        var matchingAddresses = addresses.Where(a => MesmoPrefixo(neighbor, a.Address, a.Mask)).ToList();
        var ifIndexes = matchingAddresses.Select(a => a.IfIndex).Distinct().ToList();
        if (ifIndexes.Count != 1) return null;

        var localIps = matchingAddresses.Select(a => a.Address.ToString()).ToHashSet(StringComparer.Ordinal);
        var matchingMetrics = metrics.Where(m => m.AddressLessIf == 0 && localIps.Contains(m.LocalAddress.ToString()))
            .Select(m => m.Cost).Distinct().ToList();
        return matchingMetrics.Count == 1 ? (ifIndexes[0], matchingMetrics[0]) : null;
    }

    private static bool MesmoPrefixo(IPAddress first, IPAddress second, IPAddress mask)
    {
        byte[] a = first.GetAddressBytes();
        byte[] b = second.GetAddressBytes();
        byte[] m = mask.GetAddressBytes();
        if (a.Length != 4 || b.Length != 4 || m.Length != 4) return false;
        for (int i = 0; i < 4; i++)
            if ((a[i] & m[i]) != (b[i] & m[i])) return false;
        return true;
    }

    private static Dictionary<int, string> LerNomesDeInterface(
        List<VariavelSnmp> names, List<VariavelSnmp> descriptions)
    {
        var result = IndexarColuna(names, IfNameTable);
        foreach (var pair in IndexarColuna(descriptions, IfDescrTable))
            if (!result.ContainsKey(pair.Key) || string.IsNullOrWhiteSpace(result[pair.Key]))
                result[pair.Key] = pair.Value;
        return result;
    }

    private static Dictionary<int, double> LerVelocidadesDeInterface(
        List<VariavelSnmp> highSpeeds, List<VariavelSnmp> speeds)
    {
        var result = new Dictionary<int, double>();
        foreach (var pair in IndexarColuna(highSpeeds, IfHighSpeedTable))
        {
            if (double.TryParse(pair.Value, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out double mbps) && mbps > 0)
                result[pair.Key] = mbps * 1_000_000d;
        }
        foreach (var pair in IndexarColuna(speeds, IfSpeedTable))
        {
            if (result.ContainsKey(pair.Key)) continue;
            if (double.TryParse(pair.Value, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out double bps) && bps > 0)
                result[pair.Key] = bps;
        }
        return result;
    }

    private static Dictionary<int, string> IndexarColuna(List<VariavelSnmp> variables, string rootOid)
    {
        var result = new Dictionary<int, string>();
        string prefix = rootOid + ".";
        foreach (var variable in variables)
        {
            if (!variable.Oid.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (int.TryParse(variable.Oid[prefix.Length..], out int index) && index > 0)
                result[index] = variable.Value.ComoTexto();
        }
        return result;
    }

    private static Dictionary<int, int> LerMapeamentoDePortas(List<VariavelSnmp> variables, string rootOid)
    {
        var result = new Dictionary<int, int>();
        string prefix = rootOid + ".";
        foreach (var variable in variables)
        {
            if (!variable.Oid.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (!int.TryParse(variable.Oid[prefix.Length..], out int bridgePort) || bridgePort <= 0) continue;
            int ifIndex = (int)Math.Clamp(variable.Value.ComoInt64(), 0, int.MaxValue);
            if (ifIndex > 0) result[bridgePort] = ifIndex;
        }
        return result;
    }

    private static string FormatarMacDoIndice(string index)
    {
        var octets = index.Split('.');
        if (octets.Length != 6 || !octets.All(x => byte.TryParse(x, out _))) return "";
        return string.Join(":", octets.Select(x => byte.Parse(x).ToString("x2")));
    }

    private static string TraduzirStatusFdb(string value) => value switch
    {
        "1" => "other", "2" => "invalid", "3" => "learned", "4" => "self", "5" => "management",
        _ => value
    };

    internal static string TraduzirProtocoloRota(string value) => value switch
    {
        "1" => "other", "2" => "local", "3" => "static/netmgmt", "4" => "ICMP",
        "5" => "EGP", "6" => "GGP", "7" => "HELLO", "8" => "RIP",
        "9" => "IS-IS", "10" => "ES-IS", "11" => "Cisco IGRP", "12" => "BBN SPF IGP",
        "13" => "OSPF", "14" => "BGP", "15" => "IDPR", "16" => "Cisco EIGRP",
        "17" => "DVMRP", "18" => "RPL", "19" => "DHCP", _ => $"Protocolo {value}"
    };

    private static bool TentarLerIpv4(string value, out IPAddress address)
    {
        var parts = value.Split('.');
        if (parts.Length == 4 && parts.All(x => byte.TryParse(x, out _)))
        {
            address = IPAddress.Parse(value);
            return true;
        }
        address = IPAddress.Any;
        return false;
    }

    private static string ObterTexto(Dictionary<string, ValorSnmp> row, string column, string fallback)
        => row.TryGetValue(column, out var value) ? value.ComoTexto() : fallback;

    private static long ObterInteiro(Dictionary<string, ValorSnmp> row, string column, long fallback)
        => row.TryGetValue(column, out var value) ? value.ComoInt64() : fallback;

    private static string DecodificarCaminhoAs(byte[]? bytes)
    {
        if (bytes is null || bytes.Length < 2) return "—";
        var values = new List<string>();
        int position = 0;
        while (position + 2 <= bytes.Length)
        {
            byte type = bytes[position++];
            byte count = bytes[position++];
            if (position + count * 2 > bytes.Length) return Convert.ToHexString(bytes);
            var segment = new List<string>();
            for (int i = 0; i < count; i++)
            {
                int asn = (bytes[position] << 8) | bytes[position + 1];
                position += 2;
                segment.Add(asn.ToString());
            }
            values.Add(type == 1 ? "{" + string.Join(",", segment) + "}" : string.Join(" ", segment));
        }
        return values.Count == 0 ? "—" : string.Join(" ", values);
    }

    private sealed record EnderecoIpv4DeInterface(IPAddress Address, IPAddress Mask, int IfIndex);
    private sealed record MetricaOspf(IPAddress LocalAddress, int AddressLessIf, long Cost);
}
