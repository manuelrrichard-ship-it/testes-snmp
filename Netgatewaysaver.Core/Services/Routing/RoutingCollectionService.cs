using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public sealed class RoutingCollectionService
{
    public sealed record DeviceRoutingSnapshot(
        BgpSessionInfo Bgp,
        OspfLsdbInfo   Ospf,
        MplsLsrInfo    Mpls,
        FibInfo        Fib);

    public async Task<DeviceRoutingSnapshot> ColetarAsync(
        string host,
        string vendor,
        SnmpCredentials creds)
    {
        var bgp = await RoutingCollectorFactory.CriarBgp(vendor)
            .ColetarAsync(host, creds).ConfigureAwait(false);

        var ospf = await RoutingCollectorFactory.CriarOspf(vendor)
            .ColetarLsdbAsync(host, creds).ConfigureAwait(false);

        var mpls = await RoutingCollectorFactory.CriarMpls(vendor)
            .ColetarAsync(host, creds).ConfigureAwait(false);

        var fib = await RoutingCollectorFactory.CriarFib(vendor)
            .ColetarAsync(host, creds).ConfigureAwait(false);

        return new DeviceRoutingSnapshot(bgp, ospf, mpls, fib);
    }
}
