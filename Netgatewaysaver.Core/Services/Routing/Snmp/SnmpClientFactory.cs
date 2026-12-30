using Netgatewaysaver.Services.Routing.Snmp;

namespace Netgatewaysaver.Services.Routing;

public static class SnmpClientFactory
{
    public static ISnmpClient Criar(string host, SnmpCredentials creds)
        => new SnmpClient(host, creds);
}
