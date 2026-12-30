using System.Collections.Concurrent;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Sensores;

public sealed class AgendadorDeSensores
{
    private readonly Func<ConfiguracaoDeSensor, CancellationToken, Task<bool>> _coletar;
    private readonly TimeProvider _tempo;
    private readonly SemaphoreSlim _concorrencia;
    private readonly ConcurrentDictionary<Guid, EstadoAgendamento> _estados = new();
    private readonly ConcurrentDictionary<Guid, byte> _emExecucao = new();

    public AgendadorDeSensores(Func<ConfiguracaoDeSensor, CancellationToken, Task<bool>> coletar,
        int maximoSimultaneo = 32, TimeProvider? tempo = null)
    {
        _coletar = coletar ?? throw new ArgumentNullException(nameof(coletar));
        if (maximoSimultaneo is < 1 or > 512) throw new ArgumentOutOfRangeException(nameof(maximoSimultaneo));
        _concorrencia = new SemaphoreSlim(maximoSimultaneo, maximoSimultaneo);
        _tempo = tempo ?? TimeProvider.System;
    }

    public Task ExecutarAsync(IReadOnlyCollection<ConfiguracaoDeSensor> configuracoes,
        TimeSpan resolucao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuracoes);
        return ExecutarAsync(() => configuracoes, resolucao, cancellationToken);
    }

    public async Task ExecutarAsync(Func<IReadOnlyCollection<ConfiguracaoDeSensor>> obter, TimeSpan resolucao, CancellationToken cancellationToken)
    {
        if (resolucao < TimeSpan.FromMilliseconds(100) || resolucao > TimeSpan.FromMinutes(1))
            throw new ArgumentOutOfRangeException(nameof(resolucao));

        using var temporizador = new PeriodicTimer(resolucao, _tempo);
        var tarefas = new List<Task>();
        try
        {
            do
            {
                tarefas.RemoveAll(t => t.IsCompletedSuccessfully);
                DateTimeOffset agora = _tempo.GetUtcNow();
                var configuracoes = obter();
                var ativos = configuracoes.Select(c => c.Id).ToHashSet();
                foreach (var id in _estados.Keys) if (!ativos.Contains(id)) _estados.TryRemove(id, out _);
                foreach (var configuracao in configuracoes.Where(c => c.Ativo && c.Id != Guid.Empty
                    && c.Intervalo >= TimeSpan.FromSeconds(5) && !string.IsNullOrWhiteSpace(c.IdentificadorDeDispositivo)
                    && !string.IsNullOrWhiteSpace(c.IdentificadorDoSensor) && !_emExecucao.ContainsKey(c.Id))
                    .OrderBy(c => _estados.GetOrAdd(c.Id, _ => new EstadoAgendamento(agora)).ProximaExecucaoUtc))
                {
                    if (_concorrencia.CurrentCount == 0) break;
                    var estado = _estados[configuracao.Id];
                    if (estado.ProximaExecucaoUtc > agora || !_emExecucao.TryAdd(configuracao.Id, 0)) continue;
                    tarefas.Add(ExecutarUmaVezAsync(configuracao, estado, cancellationToken));
                }
            }
            while (await temporizador.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
        }
        finally { await Task.WhenAll(tarefas).ConfigureAwait(false); }
    }

    private async Task ExecutarUmaVezAsync(ConfiguracaoDeSensor configuracao, EstadoAgendamento estado,
        CancellationToken cancellationToken)
    {
        bool adquiriu = false;
        try
        {
            await _concorrencia.WaitAsync(cancellationToken).ConfigureAwait(false);
            adquiriu = true;
            bool sucesso;
            try { sucesso = await _coletar(configuracao, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch { sucesso = false; }

            DateTimeOffset agora = _tempo.GetUtcNow();
            if (sucesso)
            {
                estado.Falhas = 0;
                estado.ProximaExecucaoUtc = agora + configuracao.Intervalo;
            }
            else
            {
                estado.Falhas = Math.Min(estado.Falhas + 1, 10);
                double multiplicador = Math.Min(Math.Pow(2, estado.Falhas), 32);
                estado.ProximaExecucaoUtc = agora + TimeSpan.FromMilliseconds(
                    Math.Min(configuracao.Intervalo.TotalMilliseconds, 1000 * multiplicador));
            }
        }
        finally
        {
            if (adquiriu) _concorrencia.Release();
            _emExecucao.TryRemove(configuracao.Id, out _);
        }
    }

    private sealed class EstadoAgendamento(DateTimeOffset proximaExecucaoUtc)
    {
        public DateTimeOffset ProximaExecucaoUtc { get; set; } = proximaExecucaoUtc;
        public int Falhas { get; set; }
    }
}
