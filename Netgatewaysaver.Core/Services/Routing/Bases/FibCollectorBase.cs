namespace Netgatewaysaver.Services.Routing;

public abstract class FibCollectorBase : IFibCollector
{
    public virtual async Task<FibInfo> CollectAsync(string host, SnmpCredentials creds)
    {
        using var snmp = SnmpClientFactory.Create(host, creds);
        var linhas = await LinhaMib.Ler(snmp, "1.3.6.1.2.1.4.24.4.1");
        var rotas = new List<FibRoute>();
        foreach (var r in linhas)
        {
            var a = r.Indice.Split('.');
            if (a.Length != 13 || !a.All(v => byte.TryParse(v, out _)) || r.Numero(6) == 2) continue;
            var bits = string.Concat(a.Skip(4).Take(4).Select(v => Convert.ToString(byte.Parse(v), 2).PadLeft(8, '0')));
            if (bits.Contains("01", StringComparison.Ordinal)) continue;
            rotas.Add(new(string.Join(".", a.Take(4)), bits.Count(c => c == '1'), string.Join(".", a.Skip(9)),
                (int?)r.Numero(5), (int?)r.Numero(11), (int?)r.Numero(6), ColetorDeRotas.TraduzirProtocoloRota(r.Texto(7))));
        }
        return new(rotas);
    }
}
