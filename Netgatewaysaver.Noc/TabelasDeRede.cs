using System.Net;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Routing;

namespace Netgatewaysaver.Noc;

internal sealed class TabelasDeRede
{
    private const string Ponte = "1.3.6.1.2.1.17.1.4.1.2.";
    private const string Pvid = "1.3.6.1.2.1.17.7.1.4.5.1.1";
    private const string Ospf = "1.3.6.1.2.1.14.10.1.";
    private readonly HashSet<Guid> ativos = [];
    private readonly Dictionary<Guid, DateTimeOffset> anteriores = [];
    public async Task<object> ConsultarAsync(DispositivoInventariado d, CancellationToken cancelamento)
    {
        if (!d.SnmpEnabled || !IPAddress.TryParse(d.Address, out var ip))
            throw new InvalidDataException("A consulta de tabelas requer um equipamento com IPv4 e SNMP habilitado.");
        lock (ativos)
        {
            if (ativos.Count >= 2 || ativos.Contains(d.Id) || anteriores.GetValueOrDefault(d.Id) > DateTimeOffset.UtcNow)
                throw new InvalidDataException("Consulta em andamento ou recente. Aguarde 15 segundos.");
            ativos.Add(d.Id);
            anteriores[d.Id] = DateTimeOffset.UtcNow.AddSeconds(15);
        }
        try
        {
            using var prazo = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
            prazo.CancelAfter(TimeSpan.FromSeconds(90));
            var ct = prazo.Token;
            var r = await new ColetorDeRotas().ColetarAsync(d, ct);
            var falhas = new List<string>();
            var cliente = new ClienteSnmp();
            async Task<List<VariavelSnmp>> Ler(string raiz)
            {
                try
                {
                    var dados = await cliente.PercorrerAsync(new IPEndPoint(ip, d.SnmpPort), d, raiz, ct, 4096);
                    if (dados.Count >= 4096) falhas.Add(raiz + " · limite de leitura");
                    return dados;
                }
                catch (ExcecaoSnmp) { falhas.Add(raiz); return []; }
            }
            var pvid = await Ler(Pvid);
            var entrada = await Ler(MplsCollectorBase.Entrada);
            var saida = await Ler(MplsCollectorBase.Saida);
            var oids = r.Oids.DistinctBy(x => x.Oid).ToDictionary(x => x.Oid, x => x.Value);
            var vlans = pvid.Select(v =>
            {
                string porta = v.Oid[(Pvid.Length + 1)..];
                string? indice = oids.GetValueOrDefault(Ponte + porta);
                return new { porta, indice, nome = oids.GetValueOrDefault("1.3.6.1.2.1.31.1.1.1.1." + indice), vlan = v.Value.ComoTexto(), v.Oid };
            }).ToArray();
            var adjacencias = oids.Where(x => x.Key.StartsWith(Ospf + "6.", StringComparison.Ordinal)).Select(x =>
            {
                string indice = x.Key[(Ospf.Length + 2)..];
                var link = r.OspfLinks.FirstOrDefault(l => l.Oid == x.Key);
                return new
                {
                    peer = string.Join(".", indice.Split('.').Take(4)),
                    routerId = oids.GetValueOrDefault(Ospf + "3." + indice),
                    estado = OspfCollectorBase.Estado(x.Value),
                    interfaceLocal = link?.InterfaceName,
                    custo = link?.Cost,
                    oid = x.Key
                };
            }).ToArray();
            return new
            {
                r.Routes,
                r.BgpPeers,
                r.BgpRoutes,
                r.MacEntries,
                adjacencias,
                vlans,
                mpls = Segmentos(entrada, true).Concat(Segmentos(saida, false)).ToArray(),
                incompletas = r.Falhas + falhas.Count,
                falhas,
                instante = DateTimeOffset.UtcNow
            };
        }
        finally { lock (ativos) ativos.Remove(d.Id); }
    }
    internal static IEnumerable<object> Segmentos(List<VariavelSnmp> dados, bool entrada)
    {
        string raiz = (entrada ? MplsCollectorBase.Entrada : MplsCollectorBase.Saida) + ".";
        foreach (var linha in dados.Where(x => x.Oid.StartsWith(raiz, StringComparison.Ordinal))
            .Select(x => (p: x.Oid[raiz.Length..].Split('.', 2), x.Value)).Where(x => x.p.Length == 2).GroupBy(x => x.p[1]))
        {
            var mapa = linha.DistinctBy(x => x.p[0]).ToDictionary(x => x.p[0], x => x.Value);
            var ip = mapa.GetValueOrDefault("7")?.Bytes;
            var xc = mapa.GetValueOrDefault(entrada ? "7" : "8")?.Bytes;
            string campo = entrada ? "3" : "4";
            yield return new
            {
                sentido = entrada ? "Entrada" : "Saída",
                indice = linha.Key,
                ifIndex = mapa.GetValueOrDefault("2")?.ComoTexto(),
                rotulo = !entrada && mapa.GetValueOrDefault("3")?.ComoTexto() == "2" ?
                    "Sem push" : mapa.GetValueOrDefault(campo)?.ComoTexto(),
                nextHop = !entrada && ip is { Length: 4 or 16 } ? new IPAddress(ip).ToString() : null,
                xc = xc == null ? null : Convert.ToHexString(xc),
                oid = raiz + campo + "." + linha.Key
            };
        }
    }
}
