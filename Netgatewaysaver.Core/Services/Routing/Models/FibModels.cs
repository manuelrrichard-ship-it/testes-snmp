using System.Collections.Generic;

namespace Netgatewaysaver.Services.Routing;

public sealed record FibInfo(
    IReadOnlyList<FibRoute> Routes);

public sealed record FibRoute(
    string Destination,
    int PrefixLength,
    string NextHop,
    int? InterfaceIndex,
    int? RouteMetric,
    int? RouteType,
    string RouteProto);
