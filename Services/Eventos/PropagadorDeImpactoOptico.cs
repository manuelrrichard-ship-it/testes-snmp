using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed record EquipamentoPotencialmenteAfetado(
    Guid PontoFisicoId,
    IReadOnlyList<Guid> Portas,
    bool VinculoConfirmado);

public sealed record ResultadoDePropagacaoOptica(
    IReadOnlyList<EquipamentoPotencialmenteAfetado> Equipamentos,
    IReadOnlyList<Guid> PortasSemCadastro,
    IReadOnlyList<string> Avisos);

public sealed class PropagadorDeImpactoOptico
{
    public ResultadoDePropagacaoOptica Propagar(
        ImpactoDeLeituraOptica impacto,
        IReadOnlyCollection<PortaFisicaInventariada> portas,
        IReadOnlyCollection<ConexaoFisicaInventariada> conexoes)
    {
        ArgumentNullException.ThrowIfNull(impacto);
        ArgumentNullException.ThrowIfNull(portas);
        ArgumentNullException.ThrowIfNull(conexoes);

        var indice = portas.Where(p => p.Id != Guid.Empty)
            .GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
        var idsAssociados = impacto.PortasAssociadas.ToHashSet();
        var idsConexoes = impacto.ConexoesFisicas.ToHashSet();
        var idsCircuitos = impacto.Circuitos.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var atingidas = new Dictionary<Guid, bool>();
        foreach (Guid id in idsAssociados)
            atingidas[id] = true;

        foreach (ConexaoFisicaInventariada conexao in conexoes)
        {
            if (!idsConexoes.Contains(conexao.Id) ||
                (!idsAssociados.Contains(conexao.PortaOrigemId) && !idsAssociados.Contains(conexao.PortaDestinoId)))
                continue;
            bool confirmado = conexao.Confirmada && conexao.Evidencia != OrigemDeEvidenciaTopologica.Inferencia;
            foreach (Guid id in new[] { conexao.PortaOrigemId, conexao.PortaDestinoId })
                atingidas[id] = atingidas.TryGetValue(id, out bool anterior) ? anterior && confirmado : confirmado;
        }

        var ausentes = atingidas.Keys.Where(id => !indice.ContainsKey(id)).OrderBy(id => id).ToArray();
        var equipamentos = atingidas.Where(p => indice.ContainsKey(p.Key))
            .GroupBy(p => indice[p.Key].PontoFisicoPaiId)
            .Where(g => g.Key != Guid.Empty)
            .Select(g => new EquipamentoPotencialmenteAfetado(g.Key,
                g.Select(p => p.Key).OrderBy(id => id).ToArray(),
                g.All(p => p.Value) && impacto.Qualidade == QualidadeDaCorrelacaoOptica.Confirmada))
            .OrderBy(e => e.PontoFisicoId).ToArray();
        var avisos = new List<string>();
        if (ausentes.Length > 0) avisos.Add("Existem portas relacionadas sem cadastro físico.");
        if (idsCircuitos.Count == 0) avisos.Add("Nenhum circuito identificado; propagação limitada a conexões diretas.");
        avisos.Add("Equipamentos potencialmente afetados são derivados do inventário, não de testes de indisponibilidade ou da FIB.");
        return new ResultadoDePropagacaoOptica(equipamentos, ausentes, avisos);
    }
}
