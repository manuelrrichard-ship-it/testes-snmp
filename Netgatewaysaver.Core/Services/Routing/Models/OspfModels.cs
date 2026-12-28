using System.Collections.Generic;

namespace Netgatewaysaver.Services.Routing;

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
    uint? Priority);
