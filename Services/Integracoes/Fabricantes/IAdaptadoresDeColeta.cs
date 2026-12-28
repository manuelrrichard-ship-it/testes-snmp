using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Integracoes.Fabricantes;

public interface IAdaptadorDeInterfaces
{
    Task<ResultadoDeColeta<InterfaceNormalizada>> ColetarInterfacesAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default);
}

public interface IAdaptadorDeMetricas
{
    Task<ResultadoDeColeta<AmostraDeMetricaNormalizada>> ColetarMetricasAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default);
}

public interface IAdaptadorDeRotasNormalizadas
{
    Task<ResultadoDeColeta<RotaNormalizada>> ColetarRotasAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default);
}

public interface IAdaptadorDeCanaisOpticos
{
    Task<ResultadoDeColeta<CanalOpticoNormalizado>> ColetarCanaisOpticosAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default);
}

public interface IAdaptadorDeAlarmes
{
    Task<ResultadoDeColeta<AlarmeNormalizado>> ColetarAlarmesAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default);
}

public sealed class ExecutorDeColetasMultifabricante
{
    private readonly IRegistroDeAdaptadoresDeEquipamento _registro;
    private readonly SemaphoreSlim _limiteDeConcorrencia;

    public ExecutorDeColetasMultifabricante(IRegistroDeAdaptadoresDeEquipamento registro,
        int maximoDeColetasSimultaneas = 16)
    {
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        if (maximoDeColetasSimultaneas is < 1 or > 512)
            throw new ArgumentOutOfRangeException(nameof(maximoDeColetasSimultaneas));
        _limiteDeConcorrencia = new SemaphoreSlim(maximoDeColetasSimultaneas, maximoDeColetasSimultaneas);
    }

    public async Task<T> ExecutarAsync<T>(IdentidadeDeEquipamento identidade,
        ContextoDeConexaoDeEquipamento conexao,
        Func<IAdaptadorDeEquipamento, CancellationToken, Task<T>> operacao,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identidade);
        ArgumentNullException.ThrowIfNull(conexao);
        ArgumentNullException.ThrowIfNull(operacao);
        if (conexao.Timeout <= TimeSpan.Zero || conexao.Timeout > TimeSpan.FromMinutes(5))
            throw new ArgumentOutOfRangeException(nameof(conexao), "Timeout deve estar entre maior que zero e cinco minutos.");

        var adaptador = _registro.Selecionar(identidade)
            ?? throw new NotSupportedException($"Nenhum adaptador reconhece {identidade.Fabricante}/{identidade.Familia}/{identidade.Modelo}.");

        await _limiteDeConcorrencia.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(conexao.Timeout);
            return await operacao(adaptador, timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            _limiteDeConcorrencia.Release();
        }
    }
}
