namespace Netgatewaysaver.Models;

public enum CamadaDeTransporteOptico
{
    OTSn,
    OMSn,
    OCh,
    OTUk,
    ODUk
}

public sealed record EntidadeDeTransporteOptico(
    Guid Id,
    Guid EquipamentoId,
    string Identificador,
    CamadaDeTransporteOptico Camada,
    Guid? EntidadeSuperiorId = null,
    string? InterfaceLocal = null,
    string? InterfaceRemota = null,
    string? IdentificadorDoCanal = null,
    double? FrequenciaCentralTerahertz = null,
    double? LarguraDoCanalGigahertz = null,
    double? CapacidadeBitsPorSegundo = null,
    bool Ativa = true,
    DateTime AtualizadaEmUtc = default);

public sealed record EnlaceDeTransporteOptico(
    Guid Id,
    Guid OrigemId,
    Guid DestinoId,
    string Identificador,
    double? DistanciaKm = null,
    double? AtenuacaoDb = null,
    bool Protegido = false);

public sealed record ResultadoDeValidacaoTopologiaOptica(
    bool Valida,
    IReadOnlyList<string> Erros,
    IReadOnlyList<string> Avisos);
