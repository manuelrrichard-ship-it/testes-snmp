using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Eventos;

namespace Netgatewaysaver.Services.Painel;

public sealed record ResumoOperacionalNoc(DateTimeOffset GeradoEmUtc, int IncidentesAbertos,
    int IncidentesCriticos, int IncidentesEmAtendimento, int IncidentesSimulados,
    IReadOnlyDictionary<EstadoDeSensor, int> PorSeveridade,
    IReadOnlyList<IncidenteDeRede> IncidentesRecentes);

public sealed class ServicoDeResumoNoc(IRepositorioDeIncidentes repositorio)
{
    private readonly SemaphoreSlim trava = new(1, 1);
    private IReadOnlyList<IncidenteDeRede>? ultimaLista;
    private ResumoOperacionalNoc? ultimoResumo;

    public async Task<ResumoOperacionalNoc> ObterAsync(CancellationToken cancellationToken = default)
    {
        await trava.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var itens = await repositorio.ListarAsync(cancellationToken).ConfigureAwait(false);
            if (ReferenceEquals(itens, ultimaLista) && ultimoResumo is not null) return ultimoResumo;
            var ativos = itens.Where(x => x.Estado is not EstadoDeIncidente.Resolvido and not EstadoDeIncidente.Encerrado).ToArray();
            var grupos = ativos.GroupBy(x => x.Severidade).ToDictionary(x => x.Key, x => x.Count());
            ultimoResumo = new ResumoOperacionalNoc(DateTimeOffset.UtcNow, ativos.Length,
                ativos.Count(x => x.Severidade == EstadoDeSensor.Critico),
                ativos.Count(x => x.Estado == EstadoDeIncidente.EmAtendimento),
                ativos.Count(x => x.DadosSimulados), grupos,
                ativos.OrderByDescending(x => x.AtualizadoEmUtc).Take(20).ToArray());
            ultimaLista = itens;
            return ultimoResumo;
        }
        finally { trava.Release(); }
    }
}
