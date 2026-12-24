using System.Collections.Generic;
using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public abstract class MplsCollectorBase : IMplsCollector
{
    protected virtual string OidInSegmentLabel     => "1.3.6.1.2.1.10.166.3.2.1.3";
    protected virtual string OidInSegmentInterface => "1.3.6.1.2.1.10.166.3.2.1.6";
    protected virtual string OidInSegmentXcIndex   => "1.3.6.1.2.1.10.166.3.2.1.7";

    protected virtual string OidOutSegmentLabel     => "1.3.6.1.2.1.10.166.3.3.1.3";
    protected virtual string OidOutSegmentNextHop   => "1.3.6.1.2.1.10.166.3.3.1.5";
    protected virtual string OidOutSegmentInterface => "1.3.6.1.2.1.10.166.3.3.1.6";

    public virtual async Task<MplsLsrInfo> CollectAsync(string host, SnmpCredentials creds)
    {
        using var snmp = SnmpClientFactory.Create(host, creds);
        var inSeg  = await CollectInSegmentsAsync(snmp).ConfigureAwait(false);
        var outSeg = await CollectOutSegmentsAsync(snmp).ConfigureAwait(false);
        return new MplsLsrInfo(inSeg, outSeg);
    }

    protected virtual async Task<List<MplsInSegment>> CollectInSegmentsAsync(ISnmpClient snmp)
    {
        var list   = new List<MplsInSegment>();
        var labels = await snmp.WalkAsync(OidInSegmentLabel).ConfigureAwait(false);
        var ifaces = await snmp.WalkAsync(OidInSegmentInterface).ConfigureAwait(false);
        var xcs    = await snmp.WalkAsync(OidInSegmentXcIndex).ConfigureAwait(false);

        for (var i = 0; i < labels.Count; i++)
        {
            var index = ExtractLastIndex(labels[i].Id.ToString());
            list.Add(new MplsInSegment(
                Index:     index,
                Label:     labels[i].AsString(),
                Interface: i < ifaces.Count ? ifaces[i].AsString() : "",
                XcIndex:   i < xcs.Count    ? xcs[i].AsUInt32()    : 0u));
        }
        return list;
    }

    protected virtual async Task<List<MplsOutSegment>> CollectOutSegmentsAsync(ISnmpClient snmp)
    {
        var list     = new List<MplsOutSegment>();
        var labels   = await snmp.WalkAsync(OidOutSegmentLabel).ConfigureAwait(false);
        var nextHops = await snmp.WalkAsync(OidOutSegmentNextHop).ConfigureAwait(false);
        var ifaces   = await snmp.WalkAsync(OidOutSegmentInterface).ConfigureAwait(false);

        for (var i = 0; i < labels.Count; i++)
        {
            var index = ExtractLastIndex(labels[i].Id.ToString());
            list.Add(new MplsOutSegment(
                Index:     index,
                Label:     labels[i].AsString(),
                NextHop:   i < nextHops.Count ? nextHops[i].AsString() : "",
                Interface: i < ifaces.Count   ? ifaces[i].AsString()   : ""));
        }
        return list;
    }

    protected virtual uint ExtractLastIndex(string oid)
    {
        var parts = oid.Split('.');
        return uint.TryParse(parts[^1], out var n) ? n : 0u;
    }
}
