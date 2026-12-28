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
        _         => throw new NotSupportedException("Fabricante não cadastrado no coletor de roteamento.")
    };

    public static IOspfCollector CreateOspf(string vendor) => Normalize(vendor) switch
    {
        "cisco"   => new CiscoOspfCollector(),
        "huawei"  => new HuaweiOspfCollector(),
        "juniper" => new JuniperOspfCollector(),
        "nokia"   => new NokiaOspfCollector(),
        "datacom" => new DatacomOspfCollector(),
        _         => throw new NotSupportedException("Fabricante não cadastrado no coletor de roteamento.")
    };

    public static IMplsCollector CreateMpls(string vendor) => Normalize(vendor) switch
    {
        "cisco"   => new CiscoMplsCollector(),
        "huawei"  => new HuaweiMplsCollector(),
        "juniper" => new JuniperMplsCollector(),
        "nokia"   => new NokiaMplsCollector(),
        "datacom" => new DatacomMplsCollector(),
        _         => throw new NotSupportedException("Fabricante não cadastrado no coletor de roteamento.")
    };

    public static IFibCollector CreateFib(string vendor) => Normalize(vendor) switch
    {
        "cisco"   => new CiscoFibCollector(),
        "huawei"  => new HuaweiFibCollector(),
        "juniper" => new JuniperFibCollector(),
        "nokia"   => new NokiaFibCollector(),
        "datacom" => new DatacomFibCollector(),
        _         => throw new NotSupportedException("Fabricante não cadastrado no coletor de roteamento.")
    };

    private static string Normalize(string vendor)
        => vendor?.Trim().ToLowerInvariant() ?? string.Empty;
}
