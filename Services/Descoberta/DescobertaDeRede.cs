using System.Collections.Concurrent;
using System.Net;

namespace Netgatewaysaver.Services.Descoberta;

public sealed record AlvoDeDescoberta(IPAddress Endereco, string Perfil, bool Simulado = false);
public sealed record ResultadoDeDescoberta(IPAddress Endereco, bool Alcançavel, string? Nome,
    string? Fabricante, string? Modelo, IReadOnlyList<string> Capacidades, DateTimeOffset ConsultadoEmUtc,
    bool Simulado, string? Falha = null);

public interface IAdaptadorDeDescoberta
{
    Task<ResultadoDeDescoberta> ConsultarAsync(AlvoDeDescoberta alvo, CancellationToken cancellationToken = default);
}

public sealed class OrquestradorDeDescoberta(IAdaptadorDeDescoberta adaptador,
    int concorrenciaMaxima = 16, int timeoutPorAlvoMs = 2500)
{
    public async Task<IReadOnlyList<ResultadoDeDescoberta>> DescobrirAsync(
        IReadOnlyCollection<AlvoDeDescoberta> alvos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(alvos);
        if (alvos.Count > 4096 || concorrenciaMaxima is < 1 or > 128
            || timeoutPorAlvoMs is < 100 or > 30_000)
            throw new ArgumentOutOfRangeException(nameof(alvos));
        if (alvos.Select(x => x.Endereco).Distinct().Count() != alvos.Count)
            throw new ArgumentException("A lista contém endereços duplicados.", nameof(alvos));
        using var limite = new SemaphoreSlim(concorrenciaMaxima);
        var resultados = new ConcurrentBag<ResultadoDeDescoberta>();
        await Task.WhenAll(alvos.Select(async alvo =>
        {
            await limite.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var prazo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                prazo.CancelAfter(timeoutPorAlvoMs);
                try { resultados.Add(await adaptador.ConsultarAsync(alvo, prazo.Token).ConfigureAwait(false)); }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                { resultados.Add(new(alvo.Endereco, false, null, null, null, [], DateTimeOffset.UtcNow, alvo.Simulado, "Tempo limite excedido.")); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                { resultados.Add(new(alvo.Endereco, false, null, null, null, [], DateTimeOffset.UtcNow, alvo.Simulado, ex.GetType().Name)); }
            }
            finally { limite.Release(); }
        })).ConfigureAwait(false);
        return resultados.OrderBy(x => x.Endereco.ToString(), StringComparer.Ordinal).ToArray();
    }
}

public sealed class AdaptadorDeDescobertaSimulada : IAdaptadorDeDescoberta
{
    public Task<ResultadoDeDescoberta> ConsultarAsync(AlvoDeDescoberta alvo, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var resultado = new ResultadoDeDescoberta(alvo.Endereco, true, $"equipamento-{alvo.Endereco}",
            "Simulador", "Dispositivo de laboratório", ["icmp", "snmp-contract", "inventory"],
            DateTimeOffset.UtcNow, true);
        return Task.FromResult(resultado);
    }
}
