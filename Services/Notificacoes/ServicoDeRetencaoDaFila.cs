namespace Netgatewaysaver.Services.Notificacoes;

public sealed class ServicoDeRetencaoDaFila(FilaPersistenteDeNotificacoes fila,
    string diretorioArquivo, TimeSpan? retencao = null, TimeSpan? intervalo = null)
{
    public async Task ExecutarAsync(CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fila);
        if (string.IsNullOrWhiteSpace(diretorioArquivo)) throw new ArgumentException("Diretório de arquivo obrigatório.", nameof(diretorioArquivo));
        TimeSpan prazo = retencao ?? TimeSpan.FromDays(90);
        TimeSpan ciclo = intervalo ?? TimeSpan.FromHours(24);
        if (prazo < TimeSpan.FromDays(1) || prazo > TimeSpan.FromDays(3650)
            || ciclo < TimeSpan.FromHours(1) || ciclo > TimeSpan.FromDays(7))
            throw new ArgumentOutOfRangeException(nameof(retencao));
        using var temporizador = new PeriodicTimer(ciclo);
        while (true)
        {
            try
            {
                await fila.ArquivarEExpurgarAsync(diretorioArquivo, prazo, 500, ct: cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException)
            {
                System.Diagnostics.Trace.TraceError("Falha na retenção da fila de notificações: {0}", ex.GetType().Name);
            }
            if (!await temporizador.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false)) break;
        }
    }
}
