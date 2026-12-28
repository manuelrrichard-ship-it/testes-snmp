using System.Collections.Generic;

namespace Netgatewaysaver.Services.Routing;

public sealed record MplsLsrInfo(
    IReadOnlyList<MplsInSegment> InSegments,
    IReadOnlyList<MplsOutSegment> OutSegments);

public sealed record MplsInSegment(
    string Index,
    string Label,
    string Interface,
    string XcIndex);

public sealed record MplsOutSegment(
    string Index,
    string Label,
    string NextHop,
    string Interface, string XcIndex);
