using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public interface IBgpCollector
{
    Task<BgpSessionInfo> CollectAsync(string host, SnmpCredentials creds);
}
