using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public interface IFibCollector
{
    Task<FibInfo> ColetarAsync(string host, SnmpCredentials creds);
}
