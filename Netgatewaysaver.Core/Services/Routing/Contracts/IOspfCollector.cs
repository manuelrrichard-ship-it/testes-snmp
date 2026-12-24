using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public interface IOspfCollector
{
    Task<OspfLsdbInfo> CollectLsdbAsync(string host, SnmpCredentials creds);
}
