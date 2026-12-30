namespace Netgatewaysaver.Models;

public enum CategoriaDeSensor
{
    Disponibilidade, Interfaces, Hardware, Sistema, Servicos, Roteamento,
    Fluxos, Qualidade, Energia, Ambiente, Optica, GPON, Aplicacao, BancoDeDados
}

public enum TipoDeLimiteDeSensor { MaiorQue, MenorQue, ForaDoIntervalo, IgualA }
public enum EstadoDeSensor { Desconhecido, Saudavel, Aviso, Critico, SemDados, Desativado }

public sealed record DefinicaoDeSensor(
    string Identificador, string Nome, CategoriaDeSensor Categoria, string Descricao,
    UnidadeDeMedida Unidade, TimeSpan IntervaloPadrao, bool SuportaHistorico,
    IReadOnlyList<string> Protocolos, IReadOnlyList<string> Fabricantes,
    string? Template = null);

public sealed record LimiteDeSensor(string Identificador, TipoDeLimiteDeSensor Tipo,
    double Valor, double? ValorSecundario = null, EstadoDeSensor Estado = EstadoDeSensor.Aviso);

public sealed record ConfiguracaoDeSensor(
    Guid Id, string IdentificadorDeDispositivo, string IdentificadorDoSensor,
    bool Ativo, TimeSpan Intervalo, IReadOnlyList<LimiteDeSensor> Limites,
    string? Escopo = null);

public sealed record AmostraDeSensor(Guid SensorId, string IdentificadorDeDispositivo,
    string IdentificadorDoSensor, double Valor, UnidadeDeMedida Unidade,
    DateTimeOffset ColetadoEmUtc, string Origem, bool DadosSimulados = false,
    bool QualidadeValida = true, string? Observacao = null);

public sealed record EstadoAtualDeSensor(Guid SensorId, EstadoDeSensor Estado,
    double? ValorAtual, DateTimeOffset? UltimaColetaUtc, string? Mensagem,
    bool DadosSimulados, int FalhasConsecutivas);

public sealed record ResultadoDeAvaliacaoDeSensor(EstadoDeSensor Estado,
    string Mensagem, LimiteDeSensor? LimiteAcionado);
