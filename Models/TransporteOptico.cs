namespace Netgatewaysaver.Models;

public enum TipoDeElementoOptico
{
    Transceptor,
    Transponder,
    MuxDemux,
    Amplificador,
    Olt,
    Odf,
    Outro
}

public enum TipoDeMetricaOptica
{
    PotenciaTxDbm,
    PotenciaRxDbm,
    TemperaturaCelsius,
    CorrenteBiasMilliampere,
    TensaoVolts,
    ComprimentoDeOndaNanometros,
    FrequenciaTerahertz,
    OsnrDb,
    QFactorDb,
    BerPreFec,
    BerPosFec,
    FecCorrigidos,
    FecNaoCorrigiveis,
    PotenciaTotalDbm,
    AtenuacaoDb,
    DispersaoPsNm,
    CapacidadeBitsPorSegundo
}

public sealed record ElementoOpticoInventariado(
    Guid Id,
    Guid EquipamentoId,
    string Nome,
    TipoDeElementoOptico Tipo,
    string Fabricante,
    string Modelo,
    string NumeroDeSerie,
    string Interface,
    string? PartNumber = null);

public sealed record LeituraOptica(
    Guid ElementoOpticoId,
    TipoDeMetricaOptica Metrica,
    double Valor,
    string Unidade,
    DateTime ColetadoEmUtc,
    string Origem,
    string? IdentificadorDoCanal = null,
    string? Oid = null,
    bool ValorValido = true);

public sealed record CanalDwdm(
    string Identificador,
    double FrequenciaTerahertz,
    double ComprimentoDeOndaNanometros,
    double LarguraDoCanalGigahertz,
    double CapacidadeBitsPorSegundo,
    string ModuladoPor,
    bool Ativo);

public sealed record LimiteDeMetricaOptica(
    TipoDeMetricaOptica Metrica,
    double? MinimoCritico,
    double? MinimoAviso,
    double? MaximoAviso,
    double? MaximoCritico,
    string Unidade);

public sealed record ResultadoDeSaudeOptica(
    Severidade Severidade,
    TipoDeMetricaOptica Metrica,
    double Valor,
    string Unidade,
    string Mensagem,
    DateTime ColetadoEmUtc);

public sealed record OcupacaoDoEspectro(
    int CanaisConfigurados,
    int CanaisAtivos,
    double CapacidadeConfiguradaBitsPorSegundo,
    double CapacidadeAtivaBitsPorSegundo,
    double OcupacaoPercentual);
