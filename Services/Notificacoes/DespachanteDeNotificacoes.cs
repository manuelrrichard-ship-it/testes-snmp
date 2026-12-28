namespace Netgatewaysaver.Services.Notificacoes;

public sealed class DespachanteDeNotificacoes(FilaPersistenteDeNotificacoes fila,
    ICanalDeNotificacao canal, int lote = 50, TimeSpan? intervalo = null)
{
    private readonly TimeSpan intervaloExecucao = intervalo ?? TimeSpan.FromSeconds(5);

    public async Task ExecutarAsync(CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fila);
        ArgumentNullException.ThrowIfNull(canal);
        if (lote is < 1 or > 500 || intervaloExecucao < TimeSpan.FromMilliseconds(250)
            || intervaloExecucao > TimeSpan.FromMinutes(5))
            throw new ArgumentOutOfRangeException(nameof(lote));

        using var temporizador = new PeriodicTimer(intervaloExecucao);
        do
        {
            var pendentes = await fila.ObterPendentesAsync(lote, cancellationToken).ConfigureAwait(false);
            foreach (var item in pendentes)
            {
                try
                {
                    await canal.EnviarAsync(item.Notificacao, cancellationToken).ConfigureAwait(false);
                    await fila.RegistrarSucessoAsync(item.Id, item.TokenDeReserva ?? throw new InvalidOperationException("Item sem token de reserva."), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    try { await fila.LiberarReservaAsync(item.Id, item.TokenDeReserva ?? Guid.Empty, CancellationToken.None).ConfigureAwait(false); }
                    catch (InvalidOperationException) { }
                    throw;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
                {
                    try
                    {
                        string erroSeguro = ex.GetType().Name + ": falha na entrega pelo canal configurado.";
                        await fila.RegistrarFalhaAsync(
                                  item.Id,
                                  item.TokenDeReserva ?? Guid.Empty,
                                  erroSeguro,
                                  ct: cancellationToken).ConfigureAwait(false);
                    }
                    catch (InvalidOperationException)
                    {
                        System.Diagnostics.Trace.TraceWarning("Resultado de entrega ignorado: a reserva da notificação expirou ou mudou de proprietário.");
                    }
                }
            }
        } while (await temporizador.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
    }
}
