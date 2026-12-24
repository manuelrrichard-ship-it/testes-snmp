namespace Netgatewaysaver.Services.Routing;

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
