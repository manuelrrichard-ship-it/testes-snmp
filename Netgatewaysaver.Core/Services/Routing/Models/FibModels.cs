using System.Collections.Generic;

namespace Netgatewaysaver.Services.Routing;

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
    int? InterfaceIndex,
    int? RouteMetric,
    int? RouteType,
    string RouteProto);
