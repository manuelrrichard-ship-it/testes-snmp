namespace Netgatewaysaver.Models;

public enum VersaoNotificacaoSnmp { V1, V2c, V3, Desconhecida }

public sealed record VariavelDeNotificacaoSnmp(string Oid, string Tipo, string Valor);

public sealed record NotificacaoSnmp(
    Guid Id,
    DateTimeOffset RecebidaEmUtc,
    string EnderecoDeOrigem,
    VersaoNotificacaoSnmp Versao,
    string OidDaNotificacao,
    string? NomeDoEquipamento,
    IReadOnlyList<VariavelDeNotificacaoSnmp> Variaveis,
    bool Confirmada,
    bool DadosSimulados = false,
    int? RequestId = null,
    string? EngineIdHex = null,
    string? ContextEngineIdHex = null,
    int? EngineBoots = null,
    string? ContextName = null);

public sealed record ResultadoDeNotificacaoSnmp(
    bool Aceita,
    string? Motivo,
    string? OidDaNotificacao,
    EstadoDeSensor EstadoSugerido);
