using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Integracoes;

public interface IConectorCorporativo
{
    CapacidadeDeIntegracao Capacidade { get; }
    Task<ResultadoDeIntegracao> EnviarAsync(LoteDeDadosCorporativos lote, CancellationToken cancellationToken = default);
}

public sealed record MapeamentoDeCampoCorporativo(
    string CampoInterno,
    string CampoExterno,
    bool Obrigatorio,
    string? RegraDeTransformacao = null);

public sealed record ConfiguracaoDeSincronizacaoCorporativa(
    Guid Id,
    TipoDeDestinoCorporativo Destino,
    string NomeDaConexao,
    Uri Endpoint,
    TimeSpan Intervalo,
    bool SincronizacaoIncremental,
    bool Habilitada,
    DateTime CriadaEmUtc);
