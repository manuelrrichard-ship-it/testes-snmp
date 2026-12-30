using System.Text.Json;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Sensores;

public sealed class RepositorioJsonDeHistoricoDeSensores : IRepositorioDeHistoricoDeSensores
{
    private readonly string _caminho;
    private readonly SemaphoreSlim _trava = new(1, 1);
    private readonly JsonSerializerOptions _opcoes = new() { WriteIndented = false };

    public RepositorioJsonDeHistoricoDeSensores(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho)) throw new ArgumentException("Caminho obrigatório.", nameof(caminho));
        _caminho = Path.GetFullPath(caminho);
    }

    public async Task RegistrarAsync(AmostraDeSensor amostra, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amostra);
        if (amostra.SensorId == Guid.Empty || string.IsNullOrWhiteSpace(amostra.IdentificadorDoSensor)
            || string.IsNullOrWhiteSpace(amostra.IdentificadorDeDispositivo) || !double.IsFinite(amostra.Valor)
            || amostra.ColetadoEmUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Amostra inválida.", nameof(amostra));

        await _trava.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var itens = await LerAsync(cancellationToken).ConfigureAwait(false);
            if (itens.Count >= 1_000_000) throw new InvalidOperationException("Limite de histórico JSON atingido; aplique retenção ou agregação.");
            if (!itens.Any(x => x.SensorId == amostra.SensorId && x.ColetadoEmUtc == amostra.ColetadoEmUtc && x.Origem == amostra.Origem))
                itens.Add(amostra);
            await GravarAtomicoAsync(itens, cancellationToken).ConfigureAwait(false);
        }
        finally { _trava.Release(); }
    }

    public async Task<IReadOnlyList<AmostraDeSensor>> ConsultarAsync(Guid sensorId, DateTimeOffset desdeUtc,
        DateTimeOffset ateUtc, int limite, CancellationToken cancellationToken = default)
    {
        if (sensorId == Guid.Empty || desdeUtc.Offset != TimeSpan.Zero || ateUtc.Offset != TimeSpan.Zero
            || desdeUtc > ateUtc || limite is < 1 or > 100_000) throw new ArgumentOutOfRangeException(nameof(limite));
        await _trava.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return (await LerAsync(cancellationToken).ConfigureAwait(false))
                .Where(x => x.SensorId == sensorId && x.ColetadoEmUtc >= desdeUtc && x.ColetadoEmUtc <= ateUtc)
                .OrderByDescending(x => x.ColetadoEmUtc).Take(limite).ToArray();
        }
        finally { _trava.Release(); }
    }

    private async Task<List<AmostraDeSensor>> LerAsync(CancellationToken ct)
    {
        if (!File.Exists(_caminho)) return [];
        await using var fluxo = new FileStream(_caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        return await JsonSerializer.DeserializeAsync<List<AmostraDeSensor>>(fluxo, _opcoes, ct).ConfigureAwait(false) ?? [];
    }

    private async Task GravarAtomicoAsync(List<AmostraDeSensor> itens, CancellationToken ct)
    {
        string? pasta = Path.GetDirectoryName(_caminho);
        if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);
        string temporario = _caminho + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var fluxo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                await JsonSerializer.SerializeAsync(fluxo, itens, _opcoes, ct).ConfigureAwait(false);
            File.Move(temporario, _caminho, true);
        }
        finally { if (File.Exists(temporario)) File.Delete(temporario); }
    }
}
