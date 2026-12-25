namespace Netgatewaysaver.Models;

public enum EstadoDaLeituraOptica
{
    Aceita,
    Duplicada,
    Rejeitada,
    ForaDaJanelaTemporal,
    UnidadeIncompativel
}

public sealed record LeituraOpticaRecebida(
    LeituraOptica Leitura,
    string IdentificadorDaFonte,
    string IdentificadorDaAmostra,
    DateTime RecebidaEmUtc,
    string? PerfilDoEquipamento = null);

public sealed record ResultadoDeIngestaoOptica(
    IReadOnlyList<LeituraOpticaRecebida> Aceitas,
    IReadOnlyList<(LeituraOpticaRecebida Amostra, EstadoDaLeituraOptica Estado, string Motivo)> Rejeitadas,
    int Duplicadas);

public sealed record EstadoDeTelemetriaOptica(
    Guid ElementoOpticoId,
    TipoDeMetricaOptica Metrica,
    DateTime? UltimaColetaEmUtc,
    bool Desatualizada,
    TimeSpan IdadeDaLeitura,
    int AmostrasRecentes,
    double? VariacaoAbsoluta,
    double? VariacaoPercentual);
