using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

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
