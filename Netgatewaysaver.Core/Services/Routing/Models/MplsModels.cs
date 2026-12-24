using System.Collections.Generic;

namespace Netgatewaysaver.Services.Routing;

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
