using System.Collections.Generic;

namespace Netgatewaysaver.Services.Routing;

public sealed record BgpSessionInfo(
    uint? LocalAs,
    string LocalRouterId,
    IReadOnlyList<BgpPeer> Peers);

public sealed record BgpPeer(
    string RemoteAddr,
    string State,
    uint? RemoteAs,
    uint? InUpdates,
    uint? OutUpdates,
    uint? InPrefixes,
    uint? OutPrefixes,
    uint? LocalPref,
    uint? FsmEstablishedTransitions,
    string LastError);
