using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public interface IMplsCollector
{
    Task<MplsLsrInfo> ColetarAsync(string host, SnmpCredentials creds);
}
