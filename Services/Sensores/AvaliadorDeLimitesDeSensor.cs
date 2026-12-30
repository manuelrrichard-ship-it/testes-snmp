using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Sensores;

public static class AvaliadorDeLimitesDeSensor
{
    public static ResultadoDeAvaliacaoDeSensor Avaliar(double valor, IReadOnlyList<LimiteDeSensor> limites)
    {
        if (!double.IsFinite(valor))
            return new(EstadoDeSensor.SemDados, "Valor não finito ou inválido.", null);

        foreach (var limite in limites.OrderByDescending(x => x.Estado))
        {
            bool acionado = limite.Tipo switch
            {
                TipoDeLimiteDeSensor.MaiorQue => valor > limite.Valor,
                TipoDeLimiteDeSensor.MenorQue => valor < limite.Valor,
                TipoDeLimiteDeSensor.IgualA => valor == limite.Valor,
                TipoDeLimiteDeSensor.ForaDoIntervalo => limite.ValorSecundario is { } max && (valor < limite.Valor || valor > max),
                _ => false
            };
            if (acionado)
                return new(limite.Estado, $"Valor {valor:0.###} acionou o limite {limite.Identificador}.", limite);
        }

        return new(EstadoDeSensor.Saudavel, "Valor dentro dos limites configurados.", null);
    }
}
