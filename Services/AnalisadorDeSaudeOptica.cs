using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class AnalisadorDeSaudeOptica
{
    public ResultadoDeSaudeOptica Avaliar(LeituraOptica leitura, LimiteDeMetricaOptica limite)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        ArgumentNullException.ThrowIfNull(limite);

        if (leitura.Metrica != limite.Metrica)
            throw new ArgumentException("A métrica da leitura não corresponde ao limite informado.", nameof(limite));

        if (!leitura.ValorValido || !double.IsFinite(leitura.Valor))
            return Criar(leitura, Severidade.Info, "Leitura inválida ou não confiável; valor ignorado.");

        if (limite.MinimoCritico is { } minCritico && leitura.Valor < minCritico)
            return Criar(leitura, Severidade.Critical, $"Abaixo do limite crítico ({minCritico} {limite.Unidade}).");
        if (limite.MaximoCritico is { } maxCritico && leitura.Valor > maxCritico)
            return Criar(leitura, Severidade.Critical, $"Acima do limite crítico ({maxCritico} {limite.Unidade}).");
        if (limite.MinimoAviso is { } minAviso && leitura.Valor < minAviso)
            return Criar(leitura, Severidade.Warning, $"Abaixo do limite de atenção ({minAviso} {limite.Unidade}).");
        if (limite.MaximoAviso is { } maxAviso && leitura.Valor > maxAviso)
            return Criar(leitura, Severidade.Warning, $"Acima do limite de atenção ({maxAviso} {limite.Unidade}).");

        return Criar(leitura, Severidade.Ok, "Dentro dos limites configurados.");
    }

    public OcupacaoDoEspectro CalcularOcupacao(IEnumerable<CanalDwdm> canais)
    {
        ArgumentNullException.ThrowIfNull(canais);
        var lista = canais.ToArray();
        if (lista.Any(c => c is null || !double.IsFinite(c.CapacidadeBitsPorSegundo) || c.CapacidadeBitsPorSegundo < 0))
            throw new ArgumentException("A lista contém canal ou capacidade inválida.", nameof(canais));

        double capacidadeConfigurada = lista.Sum(c => c.CapacidadeBitsPorSegundo);
        var ativos = lista.Where(c => c.Ativo).ToArray();
        double capacidadeAtiva = ativos.Sum(c => c.CapacidadeBitsPorSegundo);
        double ocupacao = capacidadeConfigurada > 0 ? capacidadeAtiva / capacidadeConfigurada * 100 : 0;

        return new OcupacaoDoEspectro(lista.Length, ativos.Length, capacidadeConfigurada,
            capacidadeAtiva, Math.Clamp(ocupacao, 0, 100));
    }

    public static double ConverterFrequenciaParaComprimentoDeOnda(double frequenciaTerahertz)
    {
        if (!double.IsFinite(frequenciaTerahertz) || frequenciaTerahertz <= 0)
            throw new ArgumentOutOfRangeException(nameof(frequenciaTerahertz));
        return 299_792.458 / frequenciaTerahertz;
    }

    public static double ConverterComprimentoDeOndaParaFrequencia(double comprimentoDeOndaNanometros)
    {
        if (!double.IsFinite(comprimentoDeOndaNanometros) || comprimentoDeOndaNanometros <= 0)
            throw new ArgumentOutOfRangeException(nameof(comprimentoDeOndaNanometros));
        return 299_792.458 / comprimentoDeOndaNanometros;
    }

    private static ResultadoDeSaudeOptica Criar(LeituraOptica leitura, Severidade severidade, string mensagem) =>
        new(severidade, leitura.Metrica, leitura.Valor, leitura.Unidade, mensagem, leitura.ColetadoEmUtc);
}
