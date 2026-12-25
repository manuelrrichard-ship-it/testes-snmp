namespace Netgatewaysaver.Models;

public enum TipoDeDestinoCorporativo
{
    MicrosoftExcel,
    MicrosoftPowerBi,
    Crm,
    Erp,
    ItSM,
    DataWarehouse,
    ApiGenerica
}

public enum FormatoDeIntercambioDeDados
{
    Csv,
    Json,
    Parquet,
    Xlsx
}

public sealed record CapacidadeDeIntegracao(
    TipoDeDestinoCorporativo Tipo,
    string Nome,
    IReadOnlyList<FormatoDeIntercambioDeDados> FormatosSuportados,
    bool SuportaLeitura,
    bool SuportaEscrita,
    bool SuportaSincronizacaoIncremental);

public sealed record LoteDeDadosCorporativos(
    string NomeDoConjunto,
    string VersaoDoEsquema,
    DateTime GeradoEmUtc,
    FormatoDeIntercambioDeDados Formato,
    string TipoDeConteudo,
    ReadOnlyMemory<byte> Conteudo,
    string HashSha256);

public sealed record ResultadoDeIntegracao(
    bool Sucesso,
    string Codigo,
    string Mensagem,
    DateTime ConcluidoEmUtc,
    string? IdentificadorRemoto = null);
