namespace Netgatewaysaver.Models;

public enum QualidadeDaCorrelacaoOptica { SemVinculo, Inferida, Confirmada }

public sealed record ImpactoDeLeituraOptica(
    Guid ElementoOpticoId,
    TipoDeMetricaOptica Metrica,
    double Valor,
    string Unidade,
    DateTime ColetadoEmUtc,
    IReadOnlyList<Guid> PortasAssociadas,
    IReadOnlyList<Guid> ConexoesFisicas,
    IReadOnlyList<string> Circuitos,
    IReadOnlyList<Guid> EnlacesLogicos,
    IReadOnlyList<string> CanaisDwdm,
    IReadOnlyList<Guid> PortasRemotas,
    QualidadeDaCorrelacaoOptica Qualidade,
    bool RequerConfirmacaoOperacional,
    IReadOnlyList<string> Avisos);
