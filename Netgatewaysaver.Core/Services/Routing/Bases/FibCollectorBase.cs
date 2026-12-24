using System.Collections.Generic;
using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

/// <summary>
/// Coletor de FIB (Forwarding Information Base) via ipCidrRouteTable (RFC 2096).
/// Representa o plano de dados: rotas efetivamente instaladas no encaminhamento.
/// Complementa BGP/OSPF (plano de controle) para detectar divergencias RIB vs FIB.
/// </summary>
public abstract class FibCollectorBase : IFibCollector
{
    protected virtual string OidCidrRouteDest      => "1.3.6.1.2.1.4.24.4.1.1";
    protected virtual string OidCidrRouteMask      => "1.3.6.1.2.1.4.24.4.1.2";
    protected virtual string OidCidrRouteNextHop   => "1.3.6.1.2.1.4.24.4.1.4";
    protected virtual string OidCidrRouteIfIndex   => "1.3.6.1.2.1.4.24.4.1.5";
    protected virtual string OidCidrRouteType      => "1.3.6.1.2.1.4.24.4.1.6";
    protected virtual string OidCidrRouteProto     => "1.3.6.1.2.1.4.24.4.1.7";
    protected virtual string OidCidrRouteMetric    => "1.3.6.1.2.1.4.24.4.1.9";

    public virtual async Task<FibInfo> CollectAsync(string host, SnmpCredentials creds)
    {
        using var snmp = SnmpClientFactory.Create(host, creds);
        var routes = await CollectRoutesAsync(snmp).ConfigureAwait(false);
        return new FibInfo(routes);
    }

    protected virtual async Task<List<FibRoute>> CollectRoutesAsync(ISnmpClient snmp)
    {
        var list    = new List<FibRoute>();
        var destV   = await snmp.WalkAsync(OidCidrRouteDest).ConfigureAwait(false);
        var maskV   = await snmp.WalkAsync(OidCidrRouteMask).ConfigureAwait(false);
        var nextHopV= await snmp.WalkAsync(OidCidrRouteNextHop).ConfigureAwait(false);
        var ifIdxV  = await snmp.WalkAsync(OidCidrRouteIfIndex).ConfigureAwait(false);
        var typeV   = await snmp.WalkAsync(OidCidrRouteType).ConfigureAwait(false);
        var protoV  = await snmp.WalkAsync(OidCidrRouteProto).ConfigureAwait(false);
        var metricV = await snmp.WalkAsync(OidCidrRouteMetric).ConfigureAwait(false);

        for (var i = 0; i < destV.Count; i++)
        {
            var dest   = destV[i].AsString();
            var mask   = i < maskV.Count   ? maskV[i].AsString()   : "0.0.0.0";
            var nextHop= i < nextHopV.Count? nextHopV[i].AsString(): "";
            var ifIdx  = i < ifIdxV.Count  ? ifIdxV[i].AsInt32()   : 0;
            var type   = i < typeV.Count   ? typeV[i].AsInt32()    : 0;
            var proto  = i < protoV.Count  ? protoV[i].AsInt32()   : 0;
            var metric = i < metricV.Count ? metricV[i].AsInt32()  : 0;

            var prefixLen = MaskToPrefixLen(mask);

            list.Add(new FibRoute(
                Destination:   dest,
                PrefixLength:  prefixLen,
                NextHop:       nextHop,
                InterfaceIndex: ifIdx,
                RouteMetric:   metric,
                RouteType:     type,
                RouteProto:    MapRouteProto(proto)));
        }
        return list;
    }

    protected virtual int MaskToPrefixLen(string mask)
    {
        if (string.IsNullOrWhiteSpace(mask)) return 0;
        var parts = mask.Split('.');
        if (parts.Length != 4) return 0;
        var len = 0;
        foreach (var p in parts)
        {
            if (!byte.TryParse(p, out var b)) return 0;
            for (var bit = 7; bit >= 0; bit--)
            {
                if ((b & (1 << bit)) != 0) len++;
                else return len;
            }
        }
        return len;
    }

    protected virtual string MapRouteProto(int proto) => proto switch
    {
        1  => "other",
        2  => "local",
        3  => "netmgmt",
        4  => "icmp",
        8  => "egp",
        9  => "ggp",
        10 => "hello",
        11 => "rip",
        12 => "is-is",
        13 => "es-is",
        14 => "ciscoIgrp",
        15 => "bbnSpfIgp",
        16 => "ospf",
        17 => "bgp",
        18 => "idpr",
        19 => "ciscoEigrp",
        20 => "dvmrp",
        _  => "unknown"
    };
}
