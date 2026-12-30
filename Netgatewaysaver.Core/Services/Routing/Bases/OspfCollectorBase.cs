namespace Netgatewaysaver.Services.Routing;

public abstract class OspfCollectorBase : IOspfCollector
{
    public virtual async Task<OspfLsdbInfo> ColetarLsdbAsync(string host, SnmpCredentials creds)
    {
        using var snmp = SnmpClientFactory.Criar(host, creds);
        var id = await snmp.ConsultarAsync("1.3.6.1.2.1.14.1.1.0");
        var lsas = await LinhaMib.Ler(snmp, "1.3.6.1.2.1.14.4.1");
        var vizinhos = await LinhaMib.Ler(snmp, "1.3.6.1.2.1.14.10.1");
        return new(id?.Data.ToString() ?? "—",
            lsas.Select(r => new OspfLsa(r.Texto(1), r.Texto(2), r.Texto(3), r.Texto(4), r.Texto(5), r.Texto(7), r.Texto(6), r.Bytes(8))).ToArray(),
            vizinhos.Select(r => new OspfNeighbor(r.Texto(3), r.Texto(1), Estado(r.Texto(6)), r.Texto(2), r.Numero(5))).ToArray());
    }
    public static string Estado(string codigo) => codigo switch
    {
        "1" => "Down",
        "2" => "Attempt",
        "3" => "Init",
        "4" => "2-Way",
        "5" => "ExStart",
        "6" => "Exchange",
        "7" => "Loading",
        "8" => "Full",
        _ => "—"
    };
}
