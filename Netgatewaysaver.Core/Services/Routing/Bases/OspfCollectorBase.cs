using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Services.Routing;

public abstract class OspfCollectorBase : IOspfCollector
{
    protected virtual string OidRouterId       => "1.3.6.1.2.1.14.1.1";
    protected virtual string OidLsdbAreaId     => "1.3.6.1.2.1.14.4.1.1";
    protected virtual string OidLsdbType       => "1.3.6.1.2.1.14.4.1.2";
    protected virtual string OidLsdbLsid       => "1.3.6.1.2.1.14.4.1.3";
    protected virtual string OidLsdbRouterId   => "1.3.6.1.2.1.14.4.1.4";
    protected virtual string OidLsdbSequence   => "1.3.6.1.2.1.14.4.1.5";
    protected virtual string OidLsdbAge        => "1.3.6.1.2.1.14.4.1.6";
    protected virtual string OidLsdbChecksum   => "1.3.6.1.2.1.14.4.1.7";
    protected virtual string OidLsdbAdvertisement => "1.3.6.1.2.1.14.4.1.8";

    protected virtual string OidNbrAddress     => "1.3.6.1.2.1.14.10.1.1";
    protected virtual string OidNbrRouterId    => "1.3.6.1.2.1.14.10.1.3";
    protected virtual string OidNbrPriority    => "1.3.6.1.2.1.14.10.1.5";
    protected virtual string OidNbrState       => "1.3.6.1.2.1.14.10.1.6";
    protected virtual string OidNbrInterface   => "1.3.6.1.2.1.14.10.1.7";

    public virtual async Task<OspfLsdbInfo> CollectLsdbAsync(string host, SnmpCredentials creds)
    {
        using var snmp = SnmpClientFactory.Create(host, creds);
        var routerId  = await GetStringAsync(snmp, OidRouterId).ConfigureAwait(false);
        var lsas      = await CollectLsasAsync(snmp).ConfigureAwait(false);
        var neighbors = await CollectNeighborsAsync(snmp).ConfigureAwait(false);
        return new OspfLsdbInfo(routerId, lsas, neighbors);
    }

    protected virtual async Task<List<OspfLsa>> CollectLsasAsync(ISnmpClient snmp)
    {
        var list     = new List<OspfLsa>();
        var areaV    = await snmp.WalkAsync(OidLsdbAreaId).ConfigureAwait(false);
        var typeV    = await snmp.WalkAsync(OidLsdbType).ConfigureAwait(false);
        var lsidV    = await snmp.WalkAsync(OidLsdbLsid).ConfigureAwait(false);
        var routerV  = await snmp.WalkAsync(OidLsdbRouterId).ConfigureAwait(false);
        var seqV     = await snmp.WalkAsync(OidLsdbSequence).ConfigureAwait(false);
        var ageV     = await snmp.WalkAsync(OidLsdbAge).ConfigureAwait(false);
        var csumV    = await snmp.WalkAsync(OidLsdbChecksum).ConfigureAwait(false);
        var advV     = await snmp.WalkAsync(OidLsdbAdvertisement).ConfigureAwait(false);

        for (var i = 0; i < areaV.Count; i++)
        {
            list.Add(new OspfLsa(
                AreaId:            areaV[i].AsString(),
                Type:              MapLsaType(i < typeV.Count   ? typeV[i].AsString()   : ""),
                LinkStateId:       i < lsidV.Count   ? lsidV[i].AsString()   : "",
                AdvertisingRouter: i < routerV.Count ? routerV[i].AsString() : "",
                Sequence:          i < seqV.Count    ? seqV[i].AsString()    : "",
                Checksum:          i < csumV.Count   ? csumV[i].AsString()   : "",
                Age:               i < ageV.Count    ? ageV[i].AsString()    : "",
                RawAdvertisement:  i < advV.Count    ? advV[i].AsBytes()     : Array.Empty<byte>()));
        }
        return list;
    }

    protected virtual async Task<List<OspfNeighbor>> CollectNeighborsAsync(ISnmpClient snmp)
    {
        var list    = new List<OspfNeighbor>();
        var routerV = await snmp.WalkAsync(OidNbrRouterId).ConfigureAwait(false);
        var addrV   = await snmp.WalkAsync(OidNbrAddress).ConfigureAwait(false);
        var stateV  = await snmp.WalkAsync(OidNbrState).ConfigureAwait(false);
        var ifV     = await snmp.WalkAsync(OidNbrInterface).ConfigureAwait(false);
        var prioV   = await snmp.WalkAsync(OidNbrPriority).ConfigureAwait(false);

        for (var i = 0; i < routerV.Count; i++)
        {
            list.Add(new OspfNeighbor(
                RouterId:  routerV[i].AsString(),
                Address:   i < addrV.Count  ? addrV[i].AsString()  : "",
                State:     MapNbrState(i < stateV.Count ? stateV[i].AsString() : ""),
                Interface: i < ifV.Count    ? ifV[i].AsString()    : "",
                Priority:  i < prioV.Count  ? prioV[i].AsUInt32()  : 0u));
        }
        return list;
    }

    protected virtual async Task<string> GetStringAsync(ISnmpClient snmp, string oid)
    {
        var v = await snmp.GetAsync(oid).ConfigureAwait(false);
        return v?.AsString() ?? string.Empty;
    }

    protected virtual string MapLsaType(string raw) => raw switch
    {
        "1"  => "RouterLink",
        "2"  => "NetworkLink",
        "3"  => "SummaryLink",
        "4"  => "AsSummaryLink",
        "5"  => "AsExternalLink",
        "6"  => "MulticastLink",
        "7"  => "NssaExternalLink",
        "10" => "AreaOpaqueLink",
        _    => "Unknown"
    };

    protected virtual string MapNbrState(string raw) => raw switch
    {
        "1" => "Down",
        "2" => "Attempt",
        "3" => "Init",
        "4" => "2-Way",
        "5" => "ExchangeStart",
        "6" => "Exchange",
        "7" => "Loading",
        "8" => "Full",
        _   => "Unknown"
    };
}
