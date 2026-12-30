using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public interface IProcessadorDeNotificacoesSnmp
{
    Task ProcessarAsync(NotificacaoSnmp notificacao, CancellationToken cancellationToken = default);
}

public sealed class ProcessadorDeNotificacoesSnmp(ServicoDeIncidentes incidentes) : IProcessadorDeNotificacoesSnmp
{
    public async Task ProcessarAsync(NotificacaoSnmp notificacao, CancellationToken cancellationToken = default)
    {
        var validacao = NormalizadorDeNotificacoesSnmp.Validar(notificacao);
        if (!validacao.Aceita) throw new ArgumentException(validacao.Motivo, nameof(notificacao));
        var evento = NormalizadorDeNotificacoesSnmp.ConverterParaEvento(notificacao);
        await incidentes.RegistrarEventoAsync(evento, validacao.EstadoSugerido,
            "motor-snmp-notifications", cancellationToken).ConfigureAwait(false);
    }
}
