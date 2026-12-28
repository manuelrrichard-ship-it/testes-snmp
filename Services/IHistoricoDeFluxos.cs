using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public interface IHistoricoDeFluxos
{
    Task<IReadOnlyList<MinutoDeFluxos>> LerAsync(DateTimeOffset desde, Guid excetoSessao, CancellationToken ct);
    Task GravarAsync(Guid sessao, IReadOnlyList<MinutoDeFluxos> lote, CancellationToken ct);
    Task ExpurgarAsync(DateTimeOffset corte, CancellationToken ct);
}
