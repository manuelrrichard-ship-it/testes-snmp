using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Sensores;

public interface IRepositorioDeHistoricoDeSensores
{
    Task RegistrarAsync(AmostraDeSensor amostra, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AmostraDeSensor>> ConsultarAsync(Guid sensorId, DateTimeOffset desdeUtc,
        DateTimeOffset ateUtc, int limite, CancellationToken cancellationToken = default);
}
