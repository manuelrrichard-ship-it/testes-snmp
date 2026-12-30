using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed class AvaliadorDeRegrasDeEvento
{
    public ResultadoDeRegraDeEvento Avaliar(EventoSyslog evento, IEnumerable<RegraDeEvento> regras)
    {
        ArgumentNullException.ThrowIfNull(evento);
        ArgumentNullException.ThrowIfNull(regras);
        foreach (var regra in regras)
        {
            if (!regra.Ativa || regra.Id == Guid.Empty) continue;
            if (!Enum.IsDefined(regra.SeveridadeMaxima) || !Enum.IsDefined(regra.EstadoGerado)) continue;
            if (evento.Severidade > regra.SeveridadeMaxima) continue;
            if (regra.Facilidade is int facilidade && facilidade != evento.Facilidade) continue;
            if (!string.IsNullOrWhiteSpace(regra.Hostname)
                && !string.Equals(regra.Hostname, evento.Hostname, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(regra.TextoContido)
                && !evento.Mensagem.Contains(regra.TextoContido, StringComparison.OrdinalIgnoreCase)) continue;
            return new(true, regra.EstadoGerado, regra.Nome,
                $"Evento correspondeu à regra '{regra.Nome}' (facilidade {evento.Facilidade}, severidade {evento.Severidade}).");
        }
        return new(false, EstadoDeSensor.Desconhecido, null, null);
    }
}
