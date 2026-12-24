using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Services.Routing;

public abstract class BgpCollectorBase : IBgpCollector
{
    protected virtual string OidLocalAs           => "1.3.6.1.2.1.15.2";
    protected virtual string OidLocalRouterId     => "1.3.6.1.2.1.15.4";
    protected virtual string OidPeerState         => "1.3.6.1.2.1.15.3.1.2";
    protected virtual string OidPeerFsmTransitions=> "1.3.6.1.2.1.15.3.1.3";
    protected virtual string OidPeerRemoteAs      => "1.3.6.1.2.1.15.3.1.9";
    protected virtual string OidPeerInUpdates     => "1.3.6.1.2.1.15.3.1.10";
    protected virtual string OidPeerOutUpdates    => "1.3.6.1.2.1.15.3.1.11";
    protected virtual string OidPeerInPrefixes    => "1.3.6.1.2.1.15.3.1.12";
    protected virtual string OidPeerOutPrefixes   => "1.3.6.1.2.1.15.3.1.13";
    protected virtual string OidPeerLastError     => "1.3.6.1.2.1.15.3.1.15";
    protected virtual string OidPeerLocalPref     => "1.3.6.1.2.1.15.6.1.8";

    public virtual async Task<BgpSessionInfo> CollectAsync(string host, SnmpCredentials creds)
    {
        using var snmp = SnmpClientFactory.Create(host, creds);
        var localAs = await GetUIntAsync(snmp, OidLocalAs).ConfigureAwait(false);
        var localId = await GetStringAsync(snmp, OidLocalRouterId).ConfigureAwait(false);
        var peers   = await CollectPeersAsync(snmp).ConfigureAwait(false);
        return new BgpSessionInfo(localAs, localId, peers);
    }

    protected virtual async Task<List<BgpPeer>> CollectPeersAsync(ISnmpClient snmp)
    {
        var peers      = new List<BgpPeer>();
        var stateVars  = await snmp.WalkAsync(OidPeerState).ConfigureAwait(false);
        var remoteAsV  = await snmp.WalkAsync(OidPeerRemoteAs).ConfigureAwait(false);
        var inUpdV     = await snmp.WalkAsync(OidPeerInUpdates).ConfigureAwait(false);
        var outUpdV    = await snmp.WalkAsync(OidPeerOutUpdates).ConfigureAwait(false);
        var inPfxV     = await snmp.WalkAsync(OidPeerInPrefixes).ConfigureAwait(false);
        var outPfxV    = await snmp.WalkAsync(OidPeerOutPrefixes).ConfigureAwait(false);
        var fsmV       = await snmp.WalkAsync(OidPeerFsmTransitions).ConfigureAwait(false);
        var errV       = await snmp.WalkAsync(OidPeerLastError).ConfigureAwait(false);

        for (var i = 0; i < stateVars.Count; i++)
        {
            var peerIp = stateVars[i].IndexAfter(OidPeerState);
            var state  = MapState(stateVars[i].AsString());
            var remoteAs = i < remoteAsV.Count ? remoteAsV[i].AsUInt32() : 0u;
            var inUpd    = i < inUpdV.Count    ? inUpdV[i].AsUInt32()    : 0u;
            var outUpd   = i < outUpdV.Count   ? outUpdV[i].AsUInt32()   : 0u;
            var inPfx    = i < inPfxV.Count    ? inPfxV[i].AsUInt32()    : 0u;
            var outPfx   = i < outPfxV.Count   ? outPfxV[i].AsUInt32()   : 0u;
            var fsm      = i < fsmV.Count      ? fsmV[i].AsUInt32()      : 0u;
            var err      = i < errV.Count      ? MapError(errV[i].AsString()) : "";
            var localPref = await GetLocalPrefAsync(snmp, peerIp).ConfigureAwait(false);

            peers.Add(new BgpPeer(peerIp, state, remoteAs, inUpd, outUpd,
                                  inPfx, outPfx, localPref, fsm, err));
        }
        return peers;
    }

    protected virtual async Task<uint> GetLocalPrefAsync(ISnmpClient snmp, string peerIp)
    {
        var v = await snmp.GetAsync($"{OidPeerLocalPref}.{peerIp}").ConfigureAwait(false);
        return v?.AsUInt32() ?? 0u;
    }

    protected virtual async Task<uint> GetUIntAsync(ISnmpClient snmp, string oid)
    {
        var v = await snmp.GetAsync(oid).ConfigureAwait(false);
        return v?.AsUInt32() ?? 0u;
    }

    protected virtual async Task<string> GetStringAsync(ISnmpClient snmp, string oid)
    {
        var v = await snmp.GetAsync(oid).ConfigureAwait(false);
        return v?.AsString() ?? string.Empty;
    }

    protected virtual string MapState(string raw) => raw switch
    {
        "1" => "Idle",
        "2" => "Connect",
        "3" => "Active",
        "4" => "OpenSent",
        "5" => "OpenConfirm",
        "6" => "Established",
        _   => "Unknown"
    };

    protected virtual string MapError(string raw) => raw switch
    {
        "1" => "MessageHeaderError",
        "2" => "OpenMessageError",
        "3" => "UpdateMessageError",
        "4" => "HoldTimerExpired",
        "5" => "FiniteStateMachineError",
        "6" => "Cease",
        _   => string.Empty
    };
}
