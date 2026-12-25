namespace Netgatewaysaver.Models;

public enum TipoDeRegistroOperacional { Equipamento, Porta, Rota, Alarme, Diagnostico, Trafego, Profissional, Cliente, Circuito, Olt, PortaPon, Cto }
public enum EstadoDeSincronizacao { Pendente, Enviado, Falha, RequerRevisao }

public sealed record RegistroOperacionalExportavel(
    Guid Id, TipoDeRegistroOperacional Tipo, string ChaveTecnica,
    string DadosJson, DateTime AtualizadoEmUtc, string Origem,
    string ClassificacaoDeDados = "Operacional");

public sealed record EventoDeAuditoriaDeIntegracao(
    Guid Id, string Destino, string Operacao, string UsuarioResponsavel,
    DateTime OcorridoEmUtc, int QuantidadeDeRegistros, string HashDoLote,
    EstadoDeSincronizacao Estado, string? Mensagem = null);

public sealed record ItemDeFilaDeIntegracao(
    Guid Id, string Destino, string ChaveDeIdempotencia,
    string VersaoDoEsquema, ReadOnlyMemory<byte> Conteudo,
    int Tentativas, DateTime CriadoEmUtc, DateTime? ProximaTentativaEmUtc,
    EstadoDeSincronizacao Estado);

public sealed record TrechoGeograficoSolicitado(double LatitudeOrigem, double LongitudeOrigem,
    double LatitudeDestino, double LongitudeDestino, string PerfilDeRota);

public sealed record ResultadoDeTrechoGeografico(string Provedor, IReadOnlyList<(double Latitude, double Longitude)> Coordenadas,
    double DistanciaMetros, TimeSpan DuracaoEstimada, DateTime ConsultadoEmUtc, bool RotaViaria);
