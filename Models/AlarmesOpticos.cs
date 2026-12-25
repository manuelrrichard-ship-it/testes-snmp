namespace Netgatewaysaver.Models;

public sealed record PoliticaDeAlarmeOptico(
    LimiteDeMetricaOptica Limites,
    double Histerese,
    int AmostrasParaAtivar = 2,
    int AmostrasParaLimpar = 3,
    TimeSpan? IntervaloMaximoEntreAmostras = null);

public sealed record EstadoDeAlarmeOptico(
    Guid ElementoOpticoId,
    TipoDeMetricaOptica Metrica,
    Severidade SeveridadeAtual,
    Severidade SeveridadeObservada,
    int AmostrasConsecutivas,
    DateTime AtualizadoEmUtc,
    bool TransicaoConfirmada,
    string Mensagem);
