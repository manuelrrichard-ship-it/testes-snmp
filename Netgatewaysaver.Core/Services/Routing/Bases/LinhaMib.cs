using System.Net;
using Lextm.SharpSnmpLib;
namespace Netgatewaysaver.Services.Routing;

internal sealed record LinhaMib(string Indice, Dictionary<string, ISnmpData> Dados)
{
    public string Texto(int coluna) => Dados.GetValueOrDefault(coluna.ToString())?.ToString() ?? "—";
    public uint? Numero(int coluna) => uint.TryParse(Texto(coluna), out uint n) ? n : null;
    public byte[] Bytes(int coluna) => (Dados.GetValueOrDefault(coluna.ToString()) as OctetString)?.GetRaw() ?? [];
    public string Hex(int coluna) => Bytes(coluna) is { Length: > 0 } b ? Convert.ToHexString(b) : "—";
    public string Ip(int coluna) => Bytes(coluna) is { Length: 4 or 16 } b ? new IPAddress(b).ToString() : "—";
    public static async Task<LinhaMib[]> Ler(ISnmpClient snmp, string raiz)
    {
        var dados = await snmp.PercorrerAsync(raiz);
        return dados.Where(v => v.Id.ToString().StartsWith(raiz + ".", StringComparison.Ordinal))
            .Select(v => (partes: v.Id.ToString()[(raiz.Length + 1)..].Split('.', 2), v.Data))
            .Where(v => v.partes.Length == 2).GroupBy(v => v.partes[1])
            .Select(g => new LinhaMib(g.Key, g.ToDictionary(v => v.partes[0], v => v.Data))).ToArray();
    }
}
