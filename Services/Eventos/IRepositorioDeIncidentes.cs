using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public interface IRepositorioDeIncidentes
{
    Task<IReadOnlyList<IncidenteDeRede>> ListarAsync(CancellationToken cancellationToken = default);
    Task<IncidenteDeRede?> ObterPorIdAsync(Guid incidenteId, CancellationToken cancellationToken = default);
    Task<IncidenteDeRede?> ObterPorEventoAsync(Guid eventoId, CancellationToken cancellationToken = default);
    Task<IncidenteDeRede?> ObterAtivoPorChaveAsync(string chaveDeCorrelacao, CancellationToken cancellationToken = default);
    Task SalvarAsync(IncidenteDeRede incidente, long? versaoEsperada, CancellationToken cancellationToken = default);
}
