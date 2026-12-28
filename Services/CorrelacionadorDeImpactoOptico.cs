using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class CorrelacionadorDeImpactoOptico
{
    public ImpactoDeLeituraOptica Correlacionar(
        LeituraOptica leitura,
        IEnumerable<PortaFisicaInventariada> portas,
        IEnumerable<ConexaoFisicaInventariada> conexoes,
        IEnumerable<EnlaceInventariado> enlaces)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        ArgumentNullException.ThrowIfNull(portas);
        ArgumentNullException.ThrowIfNull(conexoes);
        ArgumentNullException.ThrowIfNull(enlaces);

        if (leitura.ElementoOpticoId == Guid.Empty || !leitura.ValorValido ||
            !double.IsFinite(leitura.Valor) || leitura.ColetadoEmUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("A leitura óptica deve ser válida, finita e possuir horário UTC.", nameof(leitura));

        var portasLista = portas.ToArray();
        var conexoesLista = conexoes.ToArray();
        var enlacesLista = enlaces.ToArray();
        var avisos = new List<string>();
        var associadas = portasLista.Where(p => p.ElementoOpticoId == leitura.ElementoOpticoId).ToArray();
        var ids = associadas.Select(p => p.Id).ToHashSet();
        var relacionadas = conexoesLista.Where(c => ids.Contains(c.PortaOrigemId) || ids.Contains(c.PortaDestinoId)).ToArray();
        var circuitos = relacionadas.Select(c => c.IdentificadorDoCircuito)
            .Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToArray();
        var circuitosSet = circuitos.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var logicos = enlacesLista.Where(e => !string.IsNullOrWhiteSpace(e.Circuito) && circuitosSet.Contains(e.Circuito))
            .Select(e => e.Id).Distinct().OrderBy(x => x).ToArray();
        var canais = associadas.Select(p => p.IdentificadorDoCanalDwdm)
            .Concat(new[] { leitura.IdentificadorDoCanal })
            .Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToArray();
        var remotas = relacionadas.Select(c => ids.Contains(c.PortaOrigemId) ? c.PortaDestinoId : c.PortaOrigemId)
            .Distinct().OrderBy(x => x).ToArray();

        if (associadas.Length == 0)
            avisos.Add("Elemento óptico sem porta associada: não é possível determinar o circuito afetado.");
        if (associadas.Length > 1)
            avisos.Add("Elemento óptico associado a múltiplas portas: verificar a identidade da interface e do transceptor.");
        if (relacionadas.Length == 0 && associadas.Length > 0)
            avisos.Add("Porta sem conexão física cadastrada: a ausência de inventário não comprova isolamento.");
        if (relacionadas.Any(c => !c.Confirmada || c.Evidencia == OrigemDeEvidenciaTopologica.Inferencia))
            avisos.Add("Existem conexões não confirmadas ou inferidas; o impacto precisa de validação.");
        if (circuitos.Length == 0)
            avisos.Add("Nenhum identificador de circuito associado à medição.");
        if (circuitos.Length > 0 && logicos.Length == 0)
            avisos.Add("Circuitos físicos sem correspondência no inventário de enlaces lógicos.");
        if (remotas.Any(id => portasLista.All(p => p.Id != id)))
            avisos.Add("Há portas remotas não cadastradas no inventário.");

        var qualidade = relacionadas.Length == 0 || associadas.Length == 0
            ? QualidadeDaCorrelacaoOptica.SemVinculo
            : associadas.Length == 1 && relacionadas.All(c => c.Confirmada && c.Evidencia != OrigemDeEvidenciaTopologica.Inferencia)
                ? QualidadeDaCorrelacaoOptica.Confirmada : QualidadeDaCorrelacaoOptica.Inferida;

        avisos.Add("A medição não comprova indisponibilidade de serviços nem autoriza alterações automáticas em BGP, OSPF ou MPLS.");

        return new ImpactoDeLeituraOptica(
            leitura.ElementoOpticoId, leitura.Metrica, leitura.Valor, leitura.Unidade, leitura.ColetadoEmUtc,
            associadas.Select(p => p.Id).OrderBy(x => x).ToArray(),
            relacionadas.Select(c => c.Id).Distinct().OrderBy(x => x).ToArray(),
            circuitos, logicos, canais, remotas, qualidade, true, avisos);
    }
}
