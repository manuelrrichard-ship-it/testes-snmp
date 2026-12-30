using System.Net;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Services.Routing.Snmp;

internal sealed class SnmpClient(string host, SnmpCredentials creds) : ISnmpClient
{
    private readonly ClienteSnmp cliente = new();
    private readonly ClienteSnmpV3 v3 = new();
    private IPEndPoint? destino;

    public async Task<IReadOnlyList<Variable>> PercorrerAsync(string oid) => await ExecutarAsync(oid, true);
    public async Task<Variable?> ConsultarAsync(string oid) => (await ExecutarAsync(oid, false)).SingleOrDefault();

    private async Task<Variable[]> ExecutarAsync(string oid, bool percorrer)
    {
        if (!Enum.IsDefined(creds.Version) || creds.TimeoutMs is < 250 or > 60000 || creds.Retries is < 0 or > 3 ||
            (creds.Version == SnmpVersion.V3 ? creds.V3 == null : string.IsNullOrWhiteSpace(creds.Community)))
            throw new ArgumentException("Credenciais ou prazo SNMP inválidos.");
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(creds.CancellationToken);
        prazo.CancelAfter(percorrer ? 90000 : creds.TimeoutMs * (1 + creds.Retries));
        var ct = prazo.Token;
        destino ??= new IPEndPoint((await Dns.GetHostAddressesAsync(host, ct)).First(), creds.Port);
        for (int tentativa = 0; ; tentativa++)
        {
            try
            {
                IReadOnlyList<VariavelSnmp> dados;
                if (creds.Version == SnmpVersion.V3)
                    dados = percorrer ? await v3.PercorrerAsync(destino, creds.V3!, oid, ct)
                        : await v3.ConsultarAsync(destino, creds.V3!, [oid], ct, creds.TimeoutMs);
                else
                    dados = percorrer ? await cliente.PercorrerAsync(destino, (int)creds.Version, creds.Community, oid, ct, creds.TimeoutMs)
                        : await cliente.ConsultarAsync(destino, (int)creds.Version, creds.Community, [oid], ct, creds.TimeoutMs);
                return dados.Where(d => !d.Value.IsMissing).Select(v => new Variable(new ObjectIdentifier(v.Oid), Converter(v.Value))).ToArray();
            }
            catch (ExcecaoSnmp) when (!percorrer && tentativa < creds.Retries && !ct.IsCancellationRequested) { }
        }
    }
    private static ISnmpData Converter(ValorSnmp v) => v.Kind switch
    {
        TipoSnmp.Integer => new Integer32(checked((int)v.Signed)),
        TipoSnmp.Counter32 => new Counter32((uint)v.Unsigned),
        TipoSnmp.Counter64 => new Counter64(v.Unsigned),
        TipoSnmp.Gauge => new Gauge32((uint)v.Unsigned),
        TipoSnmp.TimeTicks => new TimeTicks((uint)v.Unsigned),
        TipoSnmp.IpAddress => new IP(v.Bytes!),
        TipoSnmp.ObjectId => new ObjectIdentifier(v.Oid!),
        TipoSnmp.OctetString or TipoSnmp.Opaque => new OctetString(v.Bytes!),
        _ => throw new ExcecaoSnmp("Tipo SNMP sem conversão.")
    };
    public void Dispose() { }
}
