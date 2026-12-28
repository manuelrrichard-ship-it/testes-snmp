namespace Netgatewaysaver.Services.Routing;

public abstract class MplsCollectorBase : IMplsCollector
{
    public const string Entrada = "1.3.6.1.2.1.10.166.2.1.4.1";
    public const string Saida = "1.3.6.1.2.1.10.166.2.1.7.1";
    public virtual async Task<MplsLsrInfo> CollectAsync(string host, SnmpCredentials creds)
    {
        using var snmp = SnmpClientFactory.Create(host, creds);
        var entradas = await LinhaMib.Ler(snmp, Entrada);
        var saidas = await LinhaMib.Ler(snmp, Saida);
        return new(entradas.Select(r => new MplsInSegment(r.Indice, r.Texto(3), r.Texto(2), r.Hex(7))).ToArray(),
            saidas.Select(r => new MplsOutSegment(r.Indice, r.Numero(3) == 2 ? "POP" : r.Texto(4), r.Ip(7), r.Texto(2), r.Hex(8))).ToArray());
    }
}
