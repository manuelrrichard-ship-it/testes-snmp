namespace Netgatewaysaver.Services.Routing;

public abstract class BgpCollectorBase : IBgpCollector
{
    public virtual async Task<BgpSessionInfo> ColetarAsync(string host, SnmpCredentials creds)
    {
        using var snmp = SnmpClientFactory.Criar(host, creds);
        var local = await snmp.ConsultarAsync("1.3.6.1.2.1.15.2.0");
        var id = await snmp.ConsultarAsync("1.3.6.1.2.1.15.4.0");
        var linhas = await LinhaMib.Ler(snmp, "1.3.6.1.2.1.15.3.1");
        return new(uint.TryParse(local?.Data.ToString(), out uint n) ? n : null, id?.Data.ToString() ?? "—",
            linhas.Select(r => new BgpPeer(r.Indice, r.Numero(2) switch
            {
                1 => "Idle",
                2 => "Connect",
                3 => "Active",
                4 => "OpenSent",
                5 => "OpenConfirm",
                6 => "Established",
                _ => "—"
            }, r.Numero(9), r.Numero(10), r.Numero(11), null, null, null, r.Numero(15), r.Hex(14))).ToArray());
    }
}
