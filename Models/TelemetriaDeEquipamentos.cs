namespace Netgatewaysaver.Models;

public enum EstadoOperacionalDeInterface { Desconhecido, Up, Down, AdministrativamenteDesativada, Teste, Dormant, NotPresent, LowerLayerDown }
public enum TipoDeAlarmeNormalizado { Informativo, Aviso, Maior, Critico, Limpo }
public enum UnidadeDeMedida { SemUnidade, BitsPorSegundo, Bytes, PacotesPorSegundo, GrausCelsius, DecibeisMiliwatt, Decibeis, Percentual, Volts, Amperes, Milissegundos }

public sealed record ContextoDeColeta(string IdentificadorDoDispositivo, DateTimeOffset SolicitadoEmUtc,
    TimeSpan JanelaMaximaDeDados, string? Escopo = null);

public sealed record AmostraDeMetricaNormalizada(string Identificador, string Nome, double Valor,
    UnidadeDeMedida Unidade, DateTimeOffset ColetadoEmUtc, string Origem, bool QualidadeValida = true,
    string? Observacao = null);

public sealed record InterfaceNormalizada(string Identificador, string Nome, string? Descricao,
    EstadoOperacionalDeInterface Estado, long? VelocidadeBps, ulong? OctetosRecebidos,
    ulong? OctetosTransmitidos, ulong? ErrosEntrada, ulong? ErrosSaida,
    DateTimeOffset ColetadoEmUtc, string Origem, string? Alias = null,
    int? TipoInterface = null, int? Mtu = null, string? EnderecoFisico = null,
    ulong? UltimaAlteracaoTicks = null, bool Contador64Entrada = false,
    bool Contador64Saida = false, bool VelocidadeSaturada = false, ulong? DescontinuidadeContadoresTicks = null);

public sealed record RotaNormalizada(string Prefixo, string ProximoSalto, string Protocolo,
    int? DistanciaAdministrativa, long? Metrica, string? Comunidade, string? AsPath,
    string? LocalPreference, bool InstaladaNaFib, DateTimeOffset ColetadoEmUtc, string Origem);

public sealed record CanalOpticoNormalizado(string Identificador, string Interface,
    double? FrequenciaThz, double? ComprimentoDeOndaNm, double? PotenciaTxDbm,
    double? PotenciaRxDbm, double? OsnrDb, double? PreFecBer, double? PosFecBer,
    DateTimeOffset ColetadoEmUtc, string Origem, string? PerfilDeLimites = null);

public sealed record AlarmeNormalizado(string Identificador, string ChaveDeCorrelacao,
    string Titulo, string Detalhe, TipoDeAlarmeNormalizado Severidade,
    DateTimeOffset PrimeiroEventoUtc, DateTimeOffset UltimoEventoUtc,
    bool Ativo, string Origem, string? IdentificadorDoElemento = null);

public sealed record ResultadoDeColeta<T>(IReadOnlyList<T> Itens, DateTimeOffset InicioUtc,
    DateTimeOffset FimUtc, string Adaptador, string VersaoDoAdaptador,
    IReadOnlyList<string> Avisos, bool DadosParciais = false);
