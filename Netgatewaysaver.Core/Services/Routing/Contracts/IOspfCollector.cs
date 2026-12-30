using System.Threading.Tasks;

namespace Netgatewaysaver.Services.Routing;

public interface IOspfCollector
{
    Task<OspfLsdbInfo> ColetarLsdbAsync(string host, SnmpCredentials creds);
}
