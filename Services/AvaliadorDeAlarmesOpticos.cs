using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class AvaliadorDeAlarmesOpticos
{
    private readonly AnalisadorDeSaudeOptica _analisador = new();
    private readonly Dictionary<(Guid Elemento, TipoDeMetricaOptica Metrica), EstadoInterno> _estados = new();
    private readonly object _sincronizacao = new();

    public EstadoDeAlarmeOptico Avaliar(LeituraOptica leitura, PoliticaDeAlarmeOptico politica)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        ArgumentNullException.ThrowIfNull(politica);
        ValidarPolitica(leitura, politica);

        var observado = _analisador.Avaliar(leitura, politica.Limites);
        var chave = (leitura.ElementoOpticoId, leitura.Metrica);
        lock (_sincronizacao)
        {
            if (_estados.TryGetValue(chave, out var anterior) && leitura.ColetadoEmUtc <= anterior.UltimaAmostraUtc)
                return anterior.ParaResultado(leitura.ElementoOpticoId, leitura.Metrica, false, "Amostra fora de ordem ou repetida; estado preservado.");

            var atual = _estados.TryGetValue(chave, out anterior)
                ? anterior
                : new EstadoInterno(Severidade.Ok, Severidade.Ok, 0, DateTime.MinValue, DateTime.MinValue);

            if (observado.Severidade == Severidade.Info)
            {
                return atual.ParaResultado(leitura.ElementoOpticoId, leitura.Metrica, false,
                    "Leitura inválida: não altera nem limpa o estado do alarme.");
            }

            if (politica.IntervaloMaximoEntreAmostras is { } intervalo && atual.UltimaAmostraUtc != DateTime.MinValue &&
                leitura.ColetadoEmUtc - atual.UltimaAmostraUtc > intervalo)
            {
                atual = atual with { AmostrasConsecutivas = 0, SeveridadeObservada = atual.SeveridadeAtual };
            }

            var severidadeAlvo = AplicarHisterese(leitura, politica, atual.SeveridadeAtual, observado.Severidade);
            int quantidadeNecessaria = severidadeAlvo == Severidade.Ok
                ? politica.AmostrasParaLimpar
                : politica.AmostrasParaAtivar;
            int consecutivas = severidadeAlvo == atual.SeveridadeObservada
                ? atual.AmostrasConsecutivas + 1
                : 1;
            bool transicao = severidadeAlvo != atual.SeveridadeAtual && consecutivas >= quantidadeNecessaria;
            var severidadeAtual = transicao ? severidadeAlvo : atual.SeveridadeAtual;
            if (severidadeAtual == severidadeAlvo)
                consecutivas = 0;

            var proximo = new EstadoInterno(severidadeAtual, severidadeAlvo, consecutivas,
                leitura.ColetadoEmUtc, leitura.ColetadoEmUtc);
            _estados[chave] = proximo;
            return proximo.ParaResultado(leitura.ElementoOpticoId, leitura.Metrica, transicao, transicao
                ? $"Transição confirmada: {severidadeAtual}. {observado.Mensagem}"
                : $"Estado {severidadeAtual}; observação {severidadeAlvo} aguardando confirmação. {observado.Mensagem}");
        }
    }

    private static Severidade AplicarHisterese(LeituraOptica leitura, PoliticaDeAlarmeOptico politica,
        Severidade atual, Severidade observado)
    {
        if (atual is not (Severidade.Warning or Severidade.Critical) || observado != Severidade.Ok)
            return observado;

        var limite = politica.Limites;
        bool aindaForaDaFaixaDeLimpeza =
            limite.MinimoCritico is { } minC && leitura.Valor < minC + politica.Histerese ||
            limite.MinimoAviso is { } minW && leitura.Valor < minW + politica.Histerese ||
            limite.MaximoAviso is { } maxW && leitura.Valor > maxW - politica.Histerese ||
            limite.MaximoCritico is { } maxC && leitura.Valor > maxC - politica.Histerese;
        return aindaForaDaFaixaDeLimpeza ? atual : Severidade.Ok;
    }

    private static void ValidarPolitica(LeituraOptica leitura, PoliticaDeAlarmeOptico politica)
    {
        if (leitura.ElementoOpticoId == Guid.Empty || leitura.ColetadoEmUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("A leitura precisa identificar um elemento e usar timestamp UTC.", nameof(leitura));
        if (politica.Limites.Metrica != leitura.Metrica)
            throw new ArgumentException("A política não corresponde à métrica da leitura.", nameof(politica));
        if (!string.Equals(leitura.Unidade?.Trim(), politica.Limites.Unidade.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A unidade da leitura não corresponde à unidade dos limites.", nameof(politica));
        if (!double.IsFinite(politica.Histerese) || politica.Histerese < 0 ||
            politica.AmostrasParaAtivar < 1 || politica.AmostrasParaLimpar < 1 ||
            politica.IntervaloMaximoEntreAmostras is { } intervalo && intervalo <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(politica));
        double?[] limites = [politica.Limites.MinimoCritico, politica.Limites.MinimoAviso,
            politica.Limites.MaximoAviso, politica.Limites.MaximoCritico];
        if (limites.Any(x => x.HasValue && !double.IsFinite(x.Value)) ||
            politica.Limites.MinimoCritico is { } minC && politica.Limites.MinimoAviso is { } minW && minC > minW ||
            politica.Limites.MaximoAviso is { } maxW && politica.Limites.MaximoCritico is { } maxC && maxW > maxC ||
            politica.Limites.MinimoCritico is { } minimo && politica.Limites.MaximoCritico is { } maximo && minimo > maximo ||
            politica.Limites.MinimoAviso is { } minimoAviso && politica.Limites.MaximoAviso is { } maximoAviso && minimoAviso > maximoAviso ||
            string.IsNullOrWhiteSpace(politica.Limites.Unidade))
            throw new ArgumentException("Os limites críticos, de aviso ou a unidade estão inconsistentes.", nameof(politica));
    }

    private sealed record EstadoInterno(Severidade SeveridadeAtual, Severidade SeveridadeObservada,
        int AmostrasConsecutivas, DateTime UltimaAmostraUtc, DateTime AtualizadoEmUtc)
    {
        public EstadoDeAlarmeOptico ParaResultado(Guid elemento, TipoDeMetricaOptica metrica, bool transicao, string mensagem) =>
            new(elemento, metrica, SeveridadeAtual, SeveridadeObservada, AmostrasConsecutivas,
                AtualizadoEmUtc, transicao, mensagem);
    }
}
