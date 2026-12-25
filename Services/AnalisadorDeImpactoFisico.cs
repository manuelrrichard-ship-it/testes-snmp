using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class AnalisadorDeImpactoFisico
{
    public ResultadoDeImpactoDePorta AnalisarFalhaDePorta(
        Guid portaComFalhaId,
        IEnumerable<PortaFisicaInventariada> portas,
        IEnumerable<ConexaoFisicaInventariada> conexoes,
        IEnumerable<EnlaceInventariado> enlacesLogicos)
    {
        var portasLista = portas.ToArray();
        var conexoesLista = conexoes.ToArray();
        var enlacesLista = enlacesLogicos.ToArray();
        var porta = portasLista.FirstOrDefault(p => p.Id == portaComFalhaId);
        if (porta is null)
            return new ResultadoDeImpactoDePorta(portaComFalhaId, [], [], [], [], ["Porta não encontrada no inventário."]);

        var afetadas = conexoesLista
            .Where(c => c.PortaOrigemId == portaComFalhaId || c.PortaDestinoId == portaComFalhaId)
            .ToArray();
        var circuitos = afetadas
            .Select(c => c.IdentificadorDoCircuito)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var circuitosSet = circuitos.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var enlacesAfetados = enlacesLista
            .Where(e => !string.IsNullOrWhiteSpace(e.Circuito) && circuitosSet.Contains(e.Circuito))
            .Select(e => e.Id)
            .Distinct()
            .ToArray();
        var canais = portasLista
            .Where(p => p.Id == portaComFalhaId || p.ElementoOpticoId == porta.ElementoOpticoId && porta.ElementoOpticoId.HasValue)
            .Select(p => p.IdentificadorDoCanalDwdm)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var avisos = new List<string>();
        if (afetadas.Length == 0)
            avisos.Add("Nenhuma conexão física está cadastrada para esta porta; isso não comprova ausência de conexão física.");
        if (afetadas.Any(c => !c.Confirmada))
            avisos.Add("Parte das conexões identificadas ainda não foi confirmada em campo ou pelo NMS.");
        if (circuitos.Length == 0)
            avisos.Add("Não há identificador de circuito para correlacionar os enlaces lógicos.");
        if (afetadas.Any(c => c.Evidencia == OrigemDeEvidenciaTopologica.Inferencia))
            avisos.Add("Há relações inferidas; trate o impacto como estimativa até validação.");

        return new ResultadoDeImpactoDePorta(
            portaComFalhaId,
            afetadas.Select(c => c.Id).ToArray(),
            circuitos,
            enlacesAfetados,
            canais,
            avisos);
    }
}
