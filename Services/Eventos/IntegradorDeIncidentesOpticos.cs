using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed record ResultadoDeIncidenteOptico(
    EstadoDeAlarmeOptico Alarme,
    ImpactoDeLeituraOptica Impacto,
    IncidenteDeRede? Incidente,
    bool ExigeAvaliacaoDeContingencia,
    string Recomendacao)
{
    public ResultadoDePropagacaoOptica? Propagacao { get; init; }
}

public sealed class IntegradorDeIncidentesOpticos(
    AvaliadorDeAlarmesOpticos avaliador,
    CorrelacionadorDeImpactoOptico correlacionador,
    ServicoDeIncidentes incidentes)
{
    public async Task<ResultadoDeIncidenteOptico> ProcessarAsync(
        LeituraOptica leitura,
        PoliticaDeAlarmeOptico politica,
        IEnumerable<PortaFisicaInventariada> portas,
        IEnumerable<ConexaoFisicaInventariada> conexoes,
        IEnumerable<EnlaceInventariado> enlaces,
        string identificadorDaOrigem,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        if (string.IsNullOrWhiteSpace(identificadorDaOrigem) || identificadorDaOrigem.Length > 256)
            throw new ArgumentException("Identificador de origem inválido.", nameof(identificadorDaOrigem));
        cancellationToken.ThrowIfCancellationRequested();

        EstadoDeAlarmeOptico alarme = avaliador.Avaliar(leitura, politica);
        ImpactoDeLeituraOptica impacto = correlacionador.Correlacionar(leitura, portas, conexoes, enlaces);
        ResultadoDePropagacaoOptica propagacao = new PropagadorDeImpactoOptico().Propagar(
            impacto, portas.ToArray(), conexoes.ToArray());
        bool exigeAvaliacao = alarme.SeveridadeAtual is Severidade.Warning or Severidade.Critical;
        string recomendacao = exigeAvaliacao
            ? impacto.Qualidade == QualidadeDaCorrelacaoOptica.Confirmada
                ? "Verificar redundância física, adjacências e capacidade do caminho alternativo; encaminhar decisão ao NOC."
                : "Validar vínculos de topologia e impacto antes de recomendar qualquer contingência."
            : "Manter observação; não há contingência a recomendar a partir deste alarme.";

        if (!alarme.TransicaoConfirmada || !exigeAvaliacao)
            return new ResultadoDeIncidenteOptico(alarme, impacto, null, exigeAvaliacao, recomendacao)
            { Propagacao = propagacao };

        string circuitos = impacto.Circuitos.Count == 0 ? "sem-circuito" : string.Join(",", impacto.Circuitos.Take(20));
        string pontos = string.Join(",", propagacao.Equipamentos.Take(20).Select(e => e.PontoFisicoId.ToString("D")));
        string mensagem = $"Alarme óptico confirmado: {leitura.Metrica}={leitura.Valor:R} {leitura.Unidade}; " +
            $"elemento={leitura.ElementoOpticoId:D}; circuitos={circuitos}; " +
            $"qualidade={impacto.Qualidade}; pontosFisicos={pontos}; {recomendacao}";
        var evento = new EventoSyslog(
            Guid.NewGuid(), new DateTimeOffset(leitura.ColetadoEmUtc), new DateTimeOffset(leitura.ColetadoEmUtc),
            identificadorDaOrigem, null, "netgatewaysaver-optico", null,
            $"optico-{leitura.ElementoOpticoId:N}-{leitura.Metrica}", 16,
            alarme.SeveridadeAtual == Severidade.Critical ? SeveridadeSyslog.Critico : SeveridadeSyslog.Aviso,
            mensagem.Length > 8192 ? mensagem[..8192] : mensagem,
            new Dictionary<string, string> {
                ["elementoOpticoId"] = leitura.ElementoOpticoId.ToString("D"),
                ["metrica"] = leitura.Metrica.ToString(),
                ["qualidadeCorrelacao"] = impacto.Qualidade.ToString(),
                ["circuitos"] = circuitos,
                ["pontosFisicosPotencialmenteAfetados"] = pontos
            }, "interno-optico");
        IncidenteDeRede incidente = await incidentes.RegistrarEventoAsync(evento,
            alarme.SeveridadeAtual == Severidade.Critical ? EstadoDeSensor.Critico : EstadoDeSensor.Aviso,
            "motor-optico", cancellationToken).ConfigureAwait(false);
        return new ResultadoDeIncidenteOptico(alarme, impacto, incidente, true, recomendacao)
        { Propagacao = propagacao };
    }
}
