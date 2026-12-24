using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class CalculadorCaminhoMinimo
{

    public CaminhoDeRoteamento? Calcular(
        IEnumerable<LigacaoDeRoteamento> enlaces,
        string origem,
        string destino)
    {
        return MotorDeRoteamento.CalcularCaminhoMinimo(enlaces, origem, destino);
    }
}
