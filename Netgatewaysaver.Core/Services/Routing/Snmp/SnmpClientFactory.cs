using Netgatewaysaver.Services.Routing.Snmp;

namespace Netgatewaysaver.Services.Routing;

public static class SnmpClientFactory
{
    public static ISnmpClient Create(string host, SnmpCredentials creds)
        => new SnmpClient(host, creds);
}
