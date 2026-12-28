using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public interface IRepositorioDeEventosSyslog
{
    Task RegistrarAsync(EventoSyslog evento, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventoSyslog>> ConsultarAsync(DateTimeOffset desdeUtc, DateTimeOffset ateUtc,
        int limite = 1000, CancellationToken cancellationToken = default);
}
