using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class ValidadorDeTopologiaOptica
{
    public ResultadoDeValidacaoTopologiaOptica Validar(
        IEnumerable<EntidadeDeTransporteOptico> entidades,
        IEnumerable<EnlaceDeTransporteOptico>? enlaces = null)
    {
        ArgumentNullException.ThrowIfNull(entidades);
        var erros = new List<string>();
        var avisos = new List<string>();
        var lista = entidades.ToArray();
        var porId = new Dictionary<Guid, EntidadeDeTransporteOptico>();

        foreach (var entidade in lista)
        {
            if (entidade is null)
            {
                erros.Add("A topologia contém uma entidade nula.");
                continue;
            }
            if (entidade.Id == Guid.Empty || entidade.EquipamentoId == Guid.Empty)
            {
                erros.Add("Toda entidade precisa de identificadores válidos de entidade e equipamento.");
                continue;
            }
            if (!porId.TryAdd(entidade.Id, entidade))
                erros.Add($"Identificador de entidade duplicado: {entidade.Id}.");
            if (string.IsNullOrWhiteSpace(entidade.Identificador))
                erros.Add($"A entidade {entidade.Id} não possui identificador operacional.");
            if (entidade.FrequenciaCentralTerahertz is double frequencia && (!double.IsFinite(frequencia) || frequencia <= 0))
                erros.Add($"Frequência central inválida na entidade {entidade.Identificador}.");
            if (entidade.LarguraDoCanalGigahertz is double largura && (!double.IsFinite(largura) || largura <= 0))
                erros.Add($"Largura de canal inválida na entidade {entidade.Identificador}.");
            if (entidade.CapacidadeBitsPorSegundo is double capacidade && (!double.IsFinite(capacidade) || capacidade <= 0))
                erros.Add($"Capacidade inválida na entidade {entidade.Identificador}.");
            if (entidade.AtualizadaEmUtc != default && entidade.AtualizadaEmUtc.Kind != DateTimeKind.Utc)
                erros.Add($"Timestamp deve estar em UTC na entidade {entidade.Identificador}.");
            if (entidade.Camada is CamadaDeTransporteOptico.OTUk or CamadaDeTransporteOptico.ODUk &&
                string.IsNullOrWhiteSpace(entidade.InterfaceLocal))
                avisos.Add($"A entidade {entidade.Identificador} não informa a interface local.");
        }

        foreach (var entidade in porId.Values)
        {
            if (entidade.EntidadeSuperiorId is not Guid superiorId)
                continue;
            if (!porId.TryGetValue(superiorId, out var superior))
            {
                erros.Add($"Entidade superior {superiorId} não encontrada para {entidade.Identificador}.");
                continue;
            }
            if (superior.Id == entidade.Id)
            {
                erros.Add($"A entidade {entidade.Identificador} não pode ser superior de si mesma.");
                continue;
            }
            if (superior.EquipamentoId != entidade.EquipamentoId)
                erros.Add($"A relação hierárquica de {entidade.Identificador} cruza equipamentos; use um enlace entre equipamentos.");
            if ((int)entidade.Camada != (int)superior.Camada + 1)
                erros.Add($"Hierarquia incompatível: {superior.Camada} não pode conter {entidade.Camada} diretamente.");
        }

        DetectarCiclos(porId, erros);
        ValidarEnlaces(enlaces, porId, erros);
        return new ResultadoDeValidacaoTopologiaOptica(erros.Count == 0, erros, avisos);
    }

    private static void DetectarCiclos(
        IReadOnlyDictionary<Guid, EntidadeDeTransporteOptico> entidades,
        ICollection<string> erros)
    {
        var concluidas = new HashSet<Guid>();
        foreach (var id in entidades.Keys)
        {
            var caminho = new HashSet<Guid>();
            Guid? atual = id;
            while (atual is Guid atualId && entidades.TryGetValue(atualId, out var entidade) && !concluidas.Contains(atualId))
            {
                if (!caminho.Add(atualId))
                {
                    erros.Add($"Ciclo detectado na hierarquia óptica a partir da entidade {atualId}.");
                    break;
                }
                atual = entidade.EntidadeSuperiorId;
            }
            concluidas.UnionWith(caminho);
        }
    }

    private static void ValidarEnlaces(
        IEnumerable<EnlaceDeTransporteOptico>? enlaces,
        IReadOnlyDictionary<Guid, EntidadeDeTransporteOptico> entidades,
        ICollection<string> erros)
    {
        if (enlaces is null)
            return;
        var ids = new HashSet<Guid>();
        foreach (var enlace in enlaces)
        {
            if (enlace is null || enlace.Id == Guid.Empty || !ids.Add(enlace.Id))
            {
                erros.Add("Enlace nulo ou com identificador ausente/duplicado.");
                continue;
            }
            if (enlace.OrigemId == enlace.DestinoId ||
                !entidades.ContainsKey(enlace.OrigemId) || !entidades.ContainsKey(enlace.DestinoId))
                erros.Add($"Enlace {enlace.Identificador} referencia extremidades inválidas.");
            if (enlace.DistanciaKm is double distancia && (!double.IsFinite(distancia) || distancia < 0))
                erros.Add($"Distância inválida no enlace {enlace.Identificador}.");
            if (enlace.AtenuacaoDb is double atenuacao && (!double.IsFinite(atenuacao) || atenuacao < 0))
                erros.Add($"Atenuação inválida no enlace {enlace.Identificador}.");
        }
    }
}
