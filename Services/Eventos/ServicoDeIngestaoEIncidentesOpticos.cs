using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed record ResultadoDeLoteDeIncidentesOpticos(
    ResultadoDeIngestaoOptica Ingestao,
    IReadOnlyList<ResultadoDeIncidenteOptico> Processados,
    IReadOnlyList<(string IdentificadorDaAmostra, string Erro)> Falhas);

public sealed class ServicoDeIngestaoEIncidentesOpticos(
    ProcessadorDeTelemetriaOptica processador,
    IntegradorDeIncidentesOpticos integrador)
{
    public async Task<ResultadoDeLoteDeIncidentesOpticos> ProcessarAsync(
        IEnumerable<LeituraOpticaRecebida> amostras,
        IReadOnlyDictionary<(Guid ElementoOpticoId, TipoDeMetricaOptica Metrica), PoliticaDeAlarmeOptico> politicas,
        IReadOnlyCollection<PortaFisicaInventariada> portas,
        IReadOnlyCollection<ConexaoFisicaInventariada> conexoes,
        IReadOnlyCollection<EnlaceInventariado> enlaces,
        DateTime agoraUtc,
        TimeSpan idadeMaxima,
        TimeSpan toleranciaFutura,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amostras);
        ArgumentNullException.ThrowIfNull(politicas);
        ArgumentNullException.ThrowIfNull(portas);
        ArgumentNullException.ThrowIfNull(conexoes);
        ArgumentNullException.ThrowIfNull(enlaces);
        cancellationToken.ThrowIfCancellationRequested();

        ResultadoDeIngestaoOptica ingestao = processador.ValidarLote(amostras, agoraUtc, idadeMaxima, toleranciaFutura);
        var processados = new List<ResultadoDeIncidenteOptico>();
        var falhas = new List<(string IdentificadorDaAmostra, string Erro)>();

        foreach (LeituraOpticaRecebida amostra in ingestao.Aceitas)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!politicas.TryGetValue((amostra.Leitura.ElementoOpticoId, amostra.Leitura.Metrica), out PoliticaDeAlarmeOptico? politica))
            {
                falhas.Add((amostra.IdentificadorDaAmostra, "Política óptica específica não cadastrada; nenhuma severidade presumida."));
                continue;
            }
            try
            {
                ResultadoDeIncidenteOptico resultado = await integrador.ProcessarAsync(
                    amostra.Leitura, politica, portas, conexoes, enlaces,
                    amostra.IdentificadorDaFonte, cancellationToken).ConfigureAwait(false);
                processados.Add(resultado);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                falhas.Add((amostra.IdentificadorDaAmostra, $"Falha no processamento: {ex.GetType().Name}."));
            }
        }
        return new ResultadoDeLoteDeIncidentesOpticos(ingestao, processados, falhas);
    }
}
