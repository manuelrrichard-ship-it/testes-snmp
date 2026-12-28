namespace Netgatewaysaver.Models;

public enum EstadoDeIncidente
{
    Aberto,
    Reconhecido,
    EmAtendimento,
    Resolvido,
    Encerrado
}

public sealed record RegistroDeHistoricoDeIncidente(
    DateTimeOffset EmUtc,
    string Ator,
    string Acao,
    string? Observacao);

public sealed record IncidenteDeRede(
    Guid Id,
    string ChaveDeCorrelacao,
    string Titulo,
    string Descricao,
    EstadoDeSensor Severidade,
    EstadoDeIncidente Estado,
    DateTimeOffset CriadoEmUtc,
    DateTimeOffset AtualizadoEmUtc,
    DateTimeOffset? ResolvidoEmUtc,
    int QuantidadeDeEventos,
    bool DadosSimulados,
    long Versao,
    IReadOnlyList<Guid> EventosRelacionados,
    IReadOnlyList<RegistroDeHistoricoDeIncidente> Historico);
