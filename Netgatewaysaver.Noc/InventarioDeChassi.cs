using System.Globalization;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed record ComponenteDeChassi(int Indice, long? Pai, long? Posicao, string Classe, string? Nome, string? Descricao,
    string? Fabricante, string? Modelo, string? Serie, string? Hardware, string? Firmware, string? Software, bool? Substituivel, int[] Interfaces);

internal static class InventarioDeChassi
{
    internal const string Entidade = "1.3.6.1.2.1.47.1.1.1.1";
    internal const string Alias = "1.3.6.1.2.1.47.1.3.2.1.2";
    private const string IfIndex = "1.3.6.1.2.1.2.2.1.1.";

    internal static ComponenteDeChassi[] Interpretar(IReadOnlyList<VariavelSnmp> entidades, IReadOnlyList<VariavelSnmp> vinculos)
    {
        Dictionary<int, HashSet<int>> interfaces = [];
        foreach (var v in vinculos)
        {
            if (!v.Oid.StartsWith(Alias + ".", StringComparison.Ordinal) || v.Value.Kind != TipoSnmp.ObjectId ||
                v.Value.Oid is not string destino || !destino.StartsWith(IfIndex, StringComparison.Ordinal)) continue;
            string[] p = v.Oid[(Alias.Length + 1)..].Split('.');
            if (p.Length != 2 || !int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out int fisico) || fisico <= 0 ||
                !int.TryParse(destino[IfIndex.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int iface) || iface <= 0) continue;
            if (!interfaces.TryGetValue(fisico, out var lista)) interfaces[fisico] = lista = [];
            lista.Add(iface);
        }
        return LeitorDeEngenhariaSnmp.Linhas(entidades, Entidade).OrderBy(x => x.Key).Select(x =>
        {
            long? N(int c) => LeitorDeEngenhariaSnmp.Numero(x.Value.GetValueOrDefault(c));
            string? T(int c) => LeitorDeEngenhariaSnmp.Texto(x.Value.GetValueOrDefault(c));
            string classe = N(5) switch
            {
                1 => "Outro", 2 => "Desconhecido", 3 => "Chassi", 4 => "Backplane", 5 => "Contêiner / slot",
                6 => "Fonte", 7 => "Ventilador", 8 => "Sensor", 9 => "Módulo / placa", 10 => "Porta",
                11 => "Stack", 12 => "CPU", 13 => "Bateria", _ => "Não informado"
            };
            return new ComponenteDeChassi(x.Key, N(4), N(6), classe, T(7), T(2), T(12), T(13), T(11), T(8), T(9), T(10),
                N(16) switch { 1 => true, 2 => false, _ => null }, interfaces.GetValueOrDefault(x.Key)?.Order().ToArray() ?? []);
        }).ToArray();
    }

    internal static async Task<object> ConsultarAsync(DispositivoInventariado ativo, EstadoDoDispositivo? snapshot, CancellationToken ct)
    {
        var leitor = new LeitorDeEngenhariaSnmp(ativo);
        var identidade = await leitor.ConsultarAsync(["1.3.6.1.2.1.1.1.0","1.3.6.1.2.1.1.2.0","1.3.6.1.2.1.1.3.0","1.3.6.1.2.1.1.5.0"],"Identidade SNMP",ct);
        var entidade = await leitor.LerAsync(Entidade, "ENTITY-MIB", ct, 8192);
        var alias = await leitor.LerAsync(Alias, "Entidade para interface", ct);
        var itens = Interpretar(entidade, alias);
        var porOid = identidade.Dados.ToDictionary(x => x.Oid, x => x.Value, StringComparer.Ordinal);
        return new
        {
            ativo.Id, nome = ativo.Name, ip = ativo.Address, fabricante = ativo.Vendor, local = ativo.Location,
            origem = "SNMP direto a partir da estação NOC", instante = DateTimeOffset.UtcNow, identidade.DuracaoMs,
            modelo = LeitorDeEngenhariaSnmp.Texto(porOid.GetValueOrDefault("1.3.6.1.2.1.1.1.0")),
            oid = LeitorDeEngenhariaSnmp.Texto(porOid.GetValueOrDefault("1.3.6.1.2.1.1.2.0")),
            nomeSnmp = LeitorDeEngenhariaSnmp.Texto(porOid.GetValueOrDefault("1.3.6.1.2.1.1.5.0")),
            componentes = itens,
            interfaces = snapshot?.Interfaces.Select(i => new { i.Index, i.Name, i.Alias, i.AdminConhecido, i.AdminUp, i.OperUp, i.SpeedText, i.UtilText, i.StatusText }),
            vizinhos = snapshot?.Neighbors,
            instanteInterfaces = snapshot?.At,
            avisos = leitor.Avisos
        };
    }
}
