using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public interface IMplsCollector
{
    Task<MplsLsrInfo> CollectAsync(string host, SnmpCredentials creds);
}
