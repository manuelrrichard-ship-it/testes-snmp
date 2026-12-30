using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public interface IBgpCollector
{
    Task<BgpSessionInfo> ColetarAsync(string host, SnmpCredentials creds);
}
