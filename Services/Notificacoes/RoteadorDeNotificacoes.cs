namespace Netgatewaysaver.Services.Notificacoes;

public sealed class RoteadorDeNotificacoes : ICanalDeNotificacao
{
    private readonly IReadOnlyList<RotaDeNotificacao> rotas;

    public RoteadorDeNotificacoes(IEnumerable<RotaDeNotificacao> rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);
        this.rotas = rotas.ToArray();
        if (this.rotas.Count is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(rotas));
        foreach (var rota in this.rotas) rota.Validar();
    }

    public async Task EnviarAsync(NotificacaoOperacional notificacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notificacao);
        var destinos = rotas.Where(x => x.Ativa && x.Severidades.Contains(notificacao.Severidade)
            && (x.Origens.Count == 0 || x.Origens.Contains(notificacao.Origem))
            && (x.Equipes is null || x.Equipes.Count == 0
                || notificacao.EquipeDestino is not null && x.Equipes.Any(equipe =>
                    string.Equals(equipe, notificacao.EquipeDestino, StringComparison.OrdinalIgnoreCase)))).ToArray();
        if (destinos.Length == 0) throw new InvalidOperationException("Nenhuma rota ativa corresponde à origem, severidade e equipe de destino da notificação.");
        var resultados = await Task.WhenAll(destinos.Select(async rota =>
        {
            try { await rota.Canal.EnviarAsync(notificacao, cancellationToken).ConfigureAwait(false); return (Rota: rota.Nome, Erro: (Exception?)null); }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException and not AccessViolationException) { return (Rota: rota.Nome, Erro: ex); }
        })).ConfigureAwait(false);
        var falhas = resultados.Where(x => x.Erro is not null).ToArray();
        if (falhas.Length > 0) throw new AggregateException("Uma ou mais rotas de notificação falharam: " + string.Join(", ", falhas.Select(x => x.Rota)), falhas.Select(x => x.Erro!));
    }
}
