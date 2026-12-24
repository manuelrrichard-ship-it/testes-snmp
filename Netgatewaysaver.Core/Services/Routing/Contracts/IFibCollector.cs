using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public interface IFibCollector
{
    Task<FibInfo> CollectAsync(string host, SnmpCredentials creds);
}
