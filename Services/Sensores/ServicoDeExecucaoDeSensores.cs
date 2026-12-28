using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Sensores;

public interface IColetorDeAmostrasDeSensor
{
    Task<AmostraDeSensor?> ColetarAsync(
        ConfiguracaoDeSensor configuracao,
        CancellationToken cancellationToken = default);
}

public sealed class ServicoDeExecucaoDeSensores
{
    private const int FalhasParaSinalizarSemDados = 3;
    private readonly IColetorDeAmostrasDeSensor _coletor;
    private readonly IRepositorioDeHistoricoDeSensores _historico;
    private readonly MotorDeAlarmes _alarmes;
    private readonly AgendadorDeSensores _agendador;
    private readonly ConcurrentDictionary<Guid, byte> _emColeta = new();
    private readonly ConcurrentDictionary<Guid, EstadoInterno> _estados = new();

    public event Action<EstadoAtualDeSensor>? EstadoAtualizado;

    public ServicoDeExecucaoDeSensores(
        IColetorDeAmostrasDeSensor coletor,
        IRepositorioDeHistoricoDeSensores historico,
        MotorDeAlarmes alarmes,
        int maximoSimultaneo = 32,
        TimeProvider? tempo = null)
    {
        _coletor = coletor ?? throw new ArgumentNullException(nameof(coletor));
        _historico = historico ?? throw new ArgumentNullException(nameof(historico));
        _alarmes = alarmes ?? throw new ArgumentNullException(nameof(alarmes));
        _agendador = new AgendadorDeSensores(ColetarEProcessarAsync, maximoSimultaneo, tempo);
    }

    public Task ExecutarAsync(
        IReadOnlyCollection<ConfiguracaoDeSensor> configuracoes,
        TimeSpan resolucao,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuracoes);
        return _agendador.ExecutarAsync(configuracoes, resolucao, cancellationToken);
    }

    public Task ExecutarAsync(Func<IReadOnlyCollection<ConfiguracaoDeSensor>> obter, CancellationToken ct) =>
        _agendador.ExecutarAsync(obter, TimeSpan.FromSeconds(1), ct);

    public void Remover(Guid id, Guid dispositivo)
    {
        _emColeta.TryRemove(id, out _);
        _estados.TryRemove(id, out _);
        _alarmes.Limpar(dispositivo, $"sensor.sem-dados.{id:N}");
        _alarmes.Limpar(dispositivo, $"sensor.limite.{id:N}");
    }

    public IReadOnlyList<EstadoAtualDeSensor> ConsultarEstados() =>
        _estados.Values
            .Select(x => x.Estado)
            .OrderBy(x => x.UltimaColetaUtc)
            .ToArray();

    internal async Task<bool> ColetarEProcessarAsync(
        ConfiguracaoDeSensor configuracao,
        CancellationToken cancellationToken)
    {
        if (!_emColeta.TryAdd(configuracao.Id, 0)) return false;
        try
        {
            var amostra = await _coletor.ColetarAsync(configuracao, cancellationToken)
                .ConfigureAwait(false);

            if (!_emColeta.ContainsKey(configuracao.Id)) return false;
            if (amostra is null)
                return RegistrarFalha(configuracao, "O coletor não retornou uma amostra.");

            ValidarAmostra(configuracao, amostra);

            await _historico.RegistrarAsync(amostra, cancellationToken).ConfigureAwait(false);

            var avaliacao = AvaliadorDeLimitesDeSensor.Avaliar(amostra.Valor, configuracao.Limites);
            int falhas = 0;
            var estado = new EstadoAtualDeSensor(
                configuracao.Id,
                avaliacao.Estado,
                amostra.Valor,
                amostra.ColetadoEmUtc,
                avaliacao.Mensagem,
                amostra.DadosSimulados,
                falhas);

            _estados[configuracao.Id] = new EstadoInterno(estado, falhas);
            AtualizarAlarme(configuracao, amostra, avaliacao);
            EstadoAtualizado?.Invoke(estado);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return RegistrarFalha(configuracao, ex is OperationCanceledException ? "Tempo esgotado." : ex is InvalidDataException ? ex.Message : $"Coleta indisponível ({ex.GetType().Name}).");
        }
        finally
        {
            if (!_emColeta.TryRemove(configuracao.Id, out _))
                Remover(configuracao.Id, ObterIdDeDispositivo(configuracao.IdentificadorDeDispositivo));
        }
    }

    private bool RegistrarFalha(ConfiguracaoDeSensor configuracao, string mensagem)
    {
        var anterior = _estados.TryGetValue(configuracao.Id, out var atual) ? atual : null;
        int falhas = Math.Min((anterior?.Falhas ?? 0) + 1, int.MaxValue);
        var estado = new EstadoAtualDeSensor(
            configuracao.Id,
            EstadoDeSensor.SemDados,
            null,
            anterior?.Estado.UltimaColetaUtc,
            mensagem,
            anterior?.Estado.DadosSimulados ?? false,
            falhas);

        _estados[configuracao.Id] = new EstadoInterno(estado, falhas);

        if (falhas >= FalhasParaSinalizarSemDados)
        {
            _alarmes.Disparar(
                ObterIdDeDispositivo(configuracao.IdentificadorDeDispositivo),
                configuracao.IdentificadorDeDispositivo,
                $"sensor.sem-dados.{configuracao.Id:N}",
                Severidade.Warning,
                $"Sensor sem dados: {configuracao.IdentificadorDoSensor}",
                $"Falhas consecutivas: {falhas}. Última ocorrência: {mensagem}");
        }

        EstadoAtualizado?.Invoke(estado);
        return false;
    }

    private void AtualizarAlarme(
        ConfiguracaoDeSensor configuracao,
        AmostraDeSensor amostra,
        ResultadoDeAvaliacaoDeSensor avaliacao)
    {
        Guid dispositivoId = ObterIdDeDispositivo(configuracao.IdentificadorDeDispositivo);
        string chaveSemDados = $"sensor.sem-dados.{configuracao.Id:N}";
        _alarmes.Limpar(dispositivoId, chaveSemDados);

        string chaveLimite = $"sensor.limite.{configuracao.Id:N}";
        if (avaliacao.Estado is EstadoDeSensor.Aviso or EstadoDeSensor.Critico)
        {
            Severidade severidade = avaliacao.Estado == EstadoDeSensor.Critico
                ? Severidade.Critical
                : Severidade.Warning;

            _alarmes.Disparar(
                dispositivoId,
                configuracao.IdentificadorDeDispositivo,
                chaveLimite,
                severidade,
                $"Limite de sensor: {configuracao.IdentificadorDoSensor}",
                $"{avaliacao.Mensagem} Valor medido: {amostra.Valor:0.###} {amostra.Unidade}.");
        }
        else
        {
            _alarmes.Limpar(dispositivoId, chaveLimite);
        }
    }

    private static void ValidarAmostra(
        ConfiguracaoDeSensor configuracao,
        AmostraDeSensor amostra)
    {
        if (amostra.SensorId != configuracao.Id
            || !string.Equals(amostra.IdentificadorDeDispositivo, configuracao.IdentificadorDeDispositivo, StringComparison.Ordinal)
            || !string.Equals(amostra.IdentificadorDoSensor, configuracao.IdentificadorDoSensor, StringComparison.Ordinal)
            || !double.IsFinite(amostra.Valor)
            || amostra.ColetadoEmUtc.Offset != TimeSpan.Zero
            || string.IsNullOrWhiteSpace(amostra.Origem)
            || amostra.DadosSimulados || !amostra.QualidadeValida
            || amostra.ColetadoEmUtc > DateTimeOffset.UtcNow.AddSeconds(1)
            || amostra.ColetadoEmUtc < DateTimeOffset.UtcNow.AddMinutes(-1))
        {
            throw new InvalidOperationException("O coletor retornou uma amostra inválida ou incompatível com a configuração.");
        }

        var definicao = CatalogoDeSensores.Obter(configuracao.IdentificadorDoSensor);
        if (definicao is not null && definicao.Unidade != amostra.Unidade)
            throw new InvalidOperationException("A unidade da amostra não corresponde à definição do sensor.");
    }

    private static Guid ObterIdDeDispositivo(string identificador)
    {
        if (Guid.TryParse(identificador, out Guid id) && id != Guid.Empty)
            return id;

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(identificador));
        return new Guid(hash.AsSpan(0, 16));
    }


    private sealed record EstadoInterno(EstadoAtualDeSensor Estado, int Falhas);
}
