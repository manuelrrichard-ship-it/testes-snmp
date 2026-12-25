namespace Netgatewaysaver.Models;

public enum MeioFisicoDePorta
{
    Cobre,
    FibraMonomodo,
    FibraMultimodo,
    CaboTwinax,
    Backplane,
    Virtual,
    Desconhecido
}

public enum EstadoDePorta
{
    Desconhecido,
    Ativa,
    Inativa,
    AdministrativamenteDesativada,
    Indisponivel
}

public enum TipoDeConexaoFisica
{
    Fibra,
    PatchCord,
    CaboDireto,
    Dwdm,
    Otn,
    Backplane,
    Desconhecida
}

public enum SentidoDaConexaoFisica
{
    Unidirecional,
    Bidirecional,
    Desconhecido
}

public sealed record PortaFisicaInventariada(
    Guid Id,
    Guid PontoFisicoPaiId,
    string Nome,
    string Fabricante,
    string Modelo,
    MeioFisicoDePorta MeioFisico,
    string? IfName = null,
    int? IfIndex = null,
    string? Slot = null,
    string? Placa = null,
    string? IdentificadorDaPorta = null,
    string? TipoDeConector = null,
    long? VelocidadeBitsPorSegundo = null,
    EstadoDePorta EstadoAdministrativo = EstadoDePorta.Desconhecido,
    EstadoDePorta EstadoOperacional = EstadoDePorta.Desconhecido,
    Guid? ElementoOpticoId = null,
    string? IdentificadorDoCanalDwdm = null,
    DateTime AtualizadoEmUtc = default);

public sealed record ConexaoFisicaInventariada(
    Guid Id,
    Guid PortaOrigemId,
    Guid PortaDestinoId,
    TipoDeConexaoFisica Tipo,
    SentidoDaConexaoFisica Sentido,
    OrigemDeEvidenciaTopologica Evidencia,
    double Confianca,
    DateTime AtualizadoEmUtc,
    bool Confirmada,
    string? IdentificadorDoCabo = null,
    string? IdentificadorDoCircuito = null,
    int? NumeroDaFibra = null,
    double? DistanciaKm = null,
    double? AtenuacaoDb = null,
    string? Observacao = null);

public sealed record ResultadoDeValidacaoDePortas(
    bool Valido,
    IReadOnlyList<string> Erros,
    IReadOnlyList<string> Avisos);

public sealed record TrechoDoCaminhoFisico(
    Guid ConexaoId,
    Guid PortaOrigemId,
    Guid PortaDestinoId,
    TipoDeConexaoFisica Tipo,
    OrigemDeEvidenciaTopologica Evidencia,
    double Confianca,
    bool Confirmada);

public sealed record ResultadoDeCaminhoFisico(
    bool Encontrado,
    IReadOnlyList<TrechoDoCaminhoFisico> Trechos,
    bool TodosOsTrechosConfirmados,
    double ConfiancaMinima,
    IReadOnlyList<string> Avisos);

public sealed record ResultadoDeImpactoDePorta(
    Guid PortaComFalhaId,
    IReadOnlyList<Guid> ConexoesFisicasAfetadas,
    IReadOnlyList<string> CircuitosAfetados,
    IReadOnlyList<Guid> EnlacesLogicosAfetados,
    IReadOnlyList<string> CanaisDwdmAfetados,
    IReadOnlyList<string> Avisos);
