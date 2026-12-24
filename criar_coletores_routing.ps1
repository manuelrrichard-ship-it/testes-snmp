<#
.SYNOPSIS
    Cria os coletores BGP, OSPF, MPLS e FIB do Netgatewaysaver.

.PARAMETER ProjectRoot
    Caminho da raiz do projeto Netgatewaysaver.Core. Padrao: diretorio atual.
#>

param(
    [string]$ProjectRoot = "."
)

$ErrorActionPreference = "Stop"

$base         = Join-Path $ProjectRoot "Services/Routing"
$snmpDir      = Join-Path $base "Snmp"
$modelsDir    = Join-Path $base "Models"
$contractsDir = Join-Path $base "Contracts"
$basesDir     = Join-Path $base "Bases"
$vendorsDir   = Join-Path $base "Vendors"

Write-Host "Criando estrutura em: $base" -ForegroundColor Cyan
foreach ($d in @($base,$snmpDir,$modelsDir,$contractsDir,$basesDir,$vendorsDir)) {
    New-Item -ItemType Directory -Force -Path $d | Out-Null
}

function New-SourceFile {
    param([string]$Path, [string]$Content)
    $Content | Set-Content -Path $Path -Encoding UTF8
    Write-Host "  + $(Split-Path -Leaf $Path)" -ForegroundColor Green
}

# ================================================================ SNMP INFRA

New-SourceFile "$snmpDir/SnmpCredentials.cs" @'
namespace Netgatewaysaver.Core.Services.Routing;

public enum SnmpVersion { V1, V2c, V3 }

public sealed record SnmpCredentials
{
    public SnmpVersion Version { get; init; } = SnmpVersion.V2c;
    public string Community { get; init; } = "public";
    public int TimeoutMs { get; init; } = 3000;
    public int Retries { get; init; } = 1;
    public int Port { get; init; } = 161;
}
'@

New-SourceFile "$snmpDir/ISnmpClient.cs" @'
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Core.Services.Routing;

public interface ISnmpClient : IDisposable
{
    Task<IReadOnlyList<Variable>> WalkAsync(string oid);
    Task<Variable?> GetAsync(string oid);
}
'@

New-SourceFile "$snmpDir/SnmpClient.cs" @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;

namespace Netgatewaysaver.Core.Services.Routing;

internal sealed class SnmpClient : ISnmpClient
{
    private readonly IPEndPoint _endpoint;
    private readonly SnmpCredentials _creds;
    private readonly VersionCode _versionCode;

    public SnmpClient(string host, SnmpCredentials creds)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Host invalido", nameof(host));

        var ip = Dns.GetHostAddresses(host).FirstOrDefault()
            ?? throw new InvalidOperationException($"Nao foi possivel resolver '{host}'");

        _endpoint = new IPEndPoint(ip, creds.Port);
        _creds = creds;
        _versionCode = creds.Version switch
        {
            SnmpVersion.V1 => VersionCode.V1,
            SnmpVersion.V2c => VersionCode.V2,
            SnmpVersion.V3 => VersionCode.V3,
            _ => VersionCode.V2
        };
    }

    public async Task<IReadOnlyList<Variable>> WalkAsync(string oid)
    {
        if (_creds.Version == SnmpVersion.V3)
            throw new NotSupportedException(
                "v3 nao implementado nesta wrapper. Adapte ISnmpClient para sua infra v3 existente.");

        var result = await Messenger.WalkAsync(
            _versionCode,
            _endpoint,
            new OctetString(_creds.Community),
            new ObjectIdentifier(oid),
            WalkMode.WithinSubtree,
            _creds.TimeoutMs,
            _creds.Retries).ConfigureAwait(false);

        return result ?? (IReadOnlyList<Variable>)Array.Empty<Variable>();
    }

    public async Task<Variable?> GetAsync(string oid)
    {
        if (_creds.Version == SnmpVersion.V3)
            throw new NotSupportedException(
                "v3 nao implementado nesta wrapper. Adapte ISnmpClient para sua infra v3 existente.");

        var vars = new List<Variable> { new Variable(new ObjectIdentifier(oid)) };
        var result = await Messenger.GetAsync(
            _versionCode,
            _endpoint,
            new OctetString(_creds.Community),
            vars,
            _creds.TimeoutMs,
            _creds.Retries).ConfigureAwait(false);

        return result?.FirstOrDefault();
    }

    public void Dispose() { }
}
'@

New-SourceFile "$snmpDir/SnmpClientFactory.cs" @'
namespace Netgatewaysaver.Core.Services.Routing;

public static class SnmpClientFactory
{
    public static ISnmpClient Create(string host, SnmpCredentials creds)
        => new SnmpClient(host, creds);
}
'@

New-SourceFile "$snmpDir/SnmpVariableExtensions.cs" @'
using System;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Core.Services.Routing;

internal static class SnmpVariableExtensions
{
    public static string AsString(this Variable v) => v.Data switch
    {
        OctetString os      => os.ToString(),
        Integer32 i32       => i32.ToInt32().ToString(),
        Gauge32 g           => g.ToUInt32().ToString(),
        Counter32 c         => c.ToUInt32().ToString(),
        TimeTicks t         => t.ToUInt32().ToString(),
        ObjectIdentifier o  => o.ToString(),
        null                => string.Empty,
        _                   => v.Data.ToString()
    };

    public static uint AsUInt32(this Variable v) => v.Data switch
    {
        Integer32 i32 => (uint)i32.ToInt32(),
        Gauge32 g     => g.ToUInt32(),
        Counter32 c   => c.ToUInt32(),
        TimeTicks t   => t.ToUInt32(),
        OctetString os => uint.TryParse(os.ToString(), out var n) ? n : 0u,
        _ => 0u
    };

    public static int AsInt32(this Variable v) => v.Data switch
    {
        Integer32 i32 => i32.ToInt32(),
        Gauge32 g     => (int)g.ToUInt32(),
        Counter32 c   => (int)c.ToUInt32(),
        _ => 0
    };

    public static byte[] AsBytes(this Variable v) => v.Data switch
    {
        OctetString os => os.GetRaw(),
        _ => Array.Empty<byte>()
    };

    public static string IndexAfter(this Variable v, string baseOid)
    {
        var full = v.Id.ToString();
        if (!full.StartsWith(baseOid + ".", StringComparison.Ordinal))
            return string.Empty;
        return full.Substring(baseOid.Length + 1);
    }
}
'@

# ================================================================ MODELS

New-SourceFile "$modelsDir/BgpModels.cs" @'
using System.Collections.Generic;

namespace Netgatewaysaver.Core.Services.Routing;

public sealed record BgpSessionInfo(
    uint LocalAs,
    string LocalRouterId,
    IReadOnlyList<BgpPeer> Peers);

public sealed record BgpPeer(
    string RemoteAddr,
    string State,
    uint RemoteAs,
    uint InUpdates,
    uint OutUpdates,
    uint InPrefixes,
    uint OutPrefixes,
    uint LocalPref,
    uint FsmEstablishedTransitions,
    string LastError);
'@

New-SourceFile "$modelsDir/OspfModels.cs" @'
using System.Collections.Generic;

namespace Netgatewaysaver.Core.Services.Routing;

public sealed record OspfLsdbInfo(
    string RouterId,
    IReadOnlyList<OspfLsa> Lsas,
    IReadOnlyList<OspfNeighbor> Neighbors);

public sealed record OspfLsa(
    string AreaId,
    string Type,
    string LinkStateId,
    string AdvertisingRouter,
    string Sequence,
    string Checksum,
    string Age,
    byte[] RawAdvertisement);

public sealed record OspfNeighbor(
    string RouterId,
    string Address,
    string State,
    string Interface,
    uint Priority);
'@

New-SourceFile "$modelsDir/MplsModels.cs" @'
using System.Collections.Generic;

namespace Netgatewaysaver.Core.Services.Routing;

public sealed record MplsLsrInfo(
    IReadOnlyList<MplsInSegment> InSegments,
    IReadOnlyList<MplsOutSegment> OutSegments);

public sealed record MplsInSegment(
    uint Index,
    string Label,
    string Interface,
    uint XcIndex);

public sealed record MplsOutSegment(
    uint Index,
    string Label,
    string NextHop,
    string Interface);
'@

New-SourceFile "$modelsDir/FibModels.cs" @'
using System.Collections.Generic;

namespace Netgatewaysaver.Core.Services.Routing;

/// <summary>
/// FIB — Forwarding Information Base.
/// Rotas efetivamente instaladas para encaminhamento (plano de dados),
/// distintas da RIB (rotas aprendidas — plano de controle).
/// </summary>
public sealed record FibInfo(
    IReadOnlyList<FibRoute> Routes);

public sealed record FibRoute(
    string Destination,
    int PrefixLength,
    string NextHop,
    int InterfaceIndex,
    int RouteMetric,
    int RouteType,
    string RouteProto);
'@

# ================================================================ CONTRACTS

New-SourceFile "$contractsDir/IBgpCollector.cs" @'
using System.Threading.Tasks;

namespace Netgatewaysaver.Core.Services.Routing;

public interface IBgpCollector
{
    Task<BgpSessionInfo> CollectAsync(string host, SnmpCredentials creds);
}
'@

New-SourceFile "$contractsDir/IOspfCollector.cs" @'
using System.Threading.Tasks;

namespace Netgatewaysaver.Core.Services.Routing;

public interface IOspfCollector
{
    Task<OspfLsdbInfo> CollectLsdbAsync(string host, SnmpCredentials creds);
}
'@

New-SourceFile "$contractsDir/IMplsCollector.cs" @'
using System.Threading.Tasks;

namespace Netgatewaysaver.Core.Services.Routing;

public interface IMplsCollector
{
    Task<MplsLsrInfo> CollectAsync(string host, SnmpCredentials creds);
}
'@

New-SourceFile "$contractsDir/IFibCollector.cs" @'
using System.Threading.Tasks;

namespace Netgatewaysaver.Core.Services.Routing;

public interface IFibCollector
{
    Task<FibInfo> CollectAsync(string host, SnmpCredentials creds);
}
'@

# ================================================================ BASES

New-SourceFile "$basesDir/BgpCollectorBase.cs" @'
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Core.Services.Routing;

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
'@

New-SourceFile "$basesDir/OspfCollectorBase.cs" @'
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Core.Services.Routing;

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
'@

New-SourceFile "$basesDir/MplsCollectorBase.cs" @'
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Netgatewaysaver.Core.Services.Routing;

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
'@

New-SourceFile "$basesDir/FibCollectorBase.cs" @'
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Netgatewaysaver.Core.Services.Routing;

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
'@

# ================================================================ VENDORS

New-SourceFile "$vendorsDir/CiscoCollectors.cs" @'
namespace Netgatewaysaver.Core.Services.Routing;

public sealed class CiscoBgpCollector  : BgpCollectorBase  { }
public sealed class CiscoOspfCollector : OspfCollectorBase { }
public sealed class CiscoMplsCollector : MplsCollectorBase { }
public sealed class CiscoFibCollector  : FibCollectorBase  { }
'@

New-SourceFile "$vendorsDir/HuaweiCollectors.cs" @'
namespace Netgatewaysaver.Core.Services.Routing;

public sealed class HuaweiBgpCollector  : BgpCollectorBase  { }
public sealed class HuaweiOspfCollector : OspfCollectorBase { }
public sealed class HuaweiMplsCollector : MplsCollectorBase { }
public sealed class HuaweiFibCollector  : FibCollectorBase  { }
'@

New-SourceFile "$vendorsDir/JuniperCollectors.cs" @'
namespace Netgatewaysaver.Core.Services.Routing;

public sealed class JuniperBgpCollector  : BgpCollectorBase  { }
public sealed class JuniperOspfCollector : OspfCollectorBase { }
public sealed class JuniperMplsCollector : MplsCollectorBase { }
public sealed class JuniperFibCollector  : FibCollectorBase  { }
'@

New-SourceFile "$vendorsDir/NokiaCollectors.cs" @'
namespace Netgatewaysaver.Core.Services.Routing;

public sealed class NokiaBgpCollector  : BgpCollectorBase  { }
public sealed class NokiaOspfCollector : OspfCollectorBase { }
public sealed class NokiaMplsCollector : MplsCollectorBase { }
public sealed class NokiaFibCollector  : FibCollectorBase  { }
'@

New-SourceFile "$vendorsDir/DatacomCollectors.cs" @'
namespace Netgatewaysaver.Core.Services.Routing;

public sealed class DatacomBgpCollector  : BgpCollectorBase  { }
public sealed class DatacomOspfCollector : OspfCollectorBase { }
public sealed class DatacomMplsCollector : MplsCollectorBase { }
public sealed class DatacomFibCollector  : FibCollectorBase  { }
'@

# ================================================================ FACTORY + SERVICE

New-SourceFile "$base/RoutingCollectorFactory.cs" @'
namespace Netgatewaysaver.Core.Services.Routing;

public static class RoutingCollectorFactory
{
    public static IBgpCollector CreateBgp(string vendor) => Normalize(vendor) switch
    {
        "cisco"   => new CiscoBgpCollector(),
        "huawei"  => new HuaweiBgpCollector(),
        "juniper" => new JuniperBgpCollector(),
        "nokia"   => new NokiaBgpCollector(),
        "datacom" => new DatacomBgpCollector(),
        _         => new CiscoBgpCollector()
    };

    public static IOspfCollector CreateOspf(string vendor) => Normalize(vendor) switch
    {
        "cisco"   => new CiscoOspfCollector(),
        "huawei"  => new HuaweiOspfCollector(),
        "juniper" => new JuniperOspfCollector(),
        "nokia"   => new NokiaOspfCollector(),
        "datacom" => new DatacomOspfCollector(),
        _         => new CiscoOspfCollector()
    };

    public static IMplsCollector CreateMpls(string vendor) => Normalize(vendor) switch
    {
        "cisco"   => new CiscoMplsCollector(),
        "huawei"  => new HuaweiMplsCollector(),
        "juniper" => new JuniperMplsCollector(),
        "nokia"   => new NokiaMplsCollector(),
        "datacom" => new DatacomMplsCollector(),
        _         => new CiscoMplsCollector()
    };

    public static IFibCollector CreateFib(string vendor) => Normalize(vendor) switch
    {
        "cisco"   => new CiscoFibCollector(),
        "huawei"  => new HuaweiFibCollector(),
        "juniper" => new JuniperFibCollector(),
        "nokia"   => new NokiaFibCollector(),
        "datacom" => new DatacomFibCollector(),
        _         => new CiscoFibCollector()
    };

    private static string Normalize(string vendor)
        => vendor?.Trim().ToLowerInvariant() ?? string.Empty;
}
'@

New-SourceFile "$base/RoutingCollectionService.cs" @'
using System.Threading.Tasks;

namespace Netgatewaysaver.Core.Services.Routing;

public sealed class RoutingCollectionService
{
    public sealed record DeviceRoutingSnapshot(
        BgpSessionInfo Bgp,
        OspfLsdbInfo   Ospf,
        MplsLsrInfo    Mpls,
        FibInfo        Fib);

    public async Task<DeviceRoutingSnapshot> CollectAsync(
        string host,
        string vendor,
        SnmpCredentials creds)
    {
        var bgp = await RoutingCollectorFactory.CreateBgp(vendor)
            .CollectAsync(host, creds).ConfigureAwait(false);

        var ospf = await RoutingCollectorFactory.CreateOspf(vendor)
            .CollectLsdbAsync(host, creds).ConfigureAwait(false);

        var mpls = await RoutingCollectorFactory.CreateMpls(vendor)
            .CollectAsync(host, creds).ConfigureAwait(false);

        var fib = await RoutingCollectorFactory.CreateFib(vendor)
            .CollectAsync(host, creds).ConfigureAwait(false);

        return new DeviceRoutingSnapshot(bgp, ospf, mpls, fib);
    }
}
'@

Write-Host ""
Write-Host "OK. Estrutura criada em $base" -ForegroundColor Cyan
Write-Host "Proximo passo: rodar 'dotnet build' no projeto para validar." -ForegroundColor Yellow