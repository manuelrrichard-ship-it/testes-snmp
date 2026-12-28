namespace Netgatewaysaver.Models;

public enum SeveridadeSyslog
{
    Emergencia = 0,
    Alerta = 1,
    Critico = 2,
    Erro = 3,
    Aviso = 4,
    Notificacao = 5,
    Informativo = 6,
    Depuracao = 7
}

public sealed record EventoSyslog(
    Guid Id,
    DateTimeOffset RecebidoEmUtc,
    DateTimeOffset? GeradoEmUtc,
    string EnderecoDeOrigem,
    string? Hostname,
    string? Aplicacao,
    string? IdentificadorDoProcesso,
    string? IdentificadorDaMensagem,
    int Facilidade,
    SeveridadeSyslog Severidade,
    string Mensagem,
    IReadOnlyDictionary<string, string> DadosEstruturados,
    string Formato,
    bool DadosSimulados = false);

public sealed record RegraDeEvento(
    Guid Id,
    string Nome,
    bool Ativa,
    SeveridadeSyslog SeveridadeMaxima,
    int? Facilidade = null,
    string? TextoContido = null,
    string? Hostname = null,
    EstadoDeSensor EstadoGerado = EstadoDeSensor.Aviso);

public sealed record ResultadoDeRegraDeEvento(
    bool Correspondente,
    EstadoDeSensor Estado,
    string? NomeDaRegra,
    string? Motivo);
