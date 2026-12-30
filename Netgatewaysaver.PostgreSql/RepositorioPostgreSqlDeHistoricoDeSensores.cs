using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Sensores;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.PostgreSql;

public sealed class RepositorioPostgreSqlDeHistoricoDeSensores : IRepositorioDeHistoricoDeSensores
{
    private readonly NpgsqlDataSource fonte;
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public RepositorioPostgreSqlDeHistoricoDeSensores(NpgsqlDataSource fonte)
    {
        this.fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));
    }

    public async Task RegistrarAsync(AmostraDeSensor amostra, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(amostra);
        if (amostra.SensorId == Guid.Empty || string.IsNullOrWhiteSpace(amostra.IdentificadorDoSensor)
            || string.IsNullOrWhiteSpace(amostra.IdentificadorDeDispositivo)
            || string.IsNullOrWhiteSpace(amostra.Origem) || amostra.Origem.Length > 256
            || !double.IsFinite(amostra.Valor) || amostra.ColetadoEmUtc.Offset != TimeSpan.Zero
            || amostra.ColetadoEmUtc < DateTimeOffset.UtcNow.AddDays(-30)
            || !amostra.QualidadeValida || amostra.DadosSimulados)
            throw new ArgumentException("Amostra inválida para persistência operacional.", nameof(amostra));

        const string sql = """
            INSERT INTO ngs.leituras_sensores (sensor_id, coletado_em, origem, valor, documento)
            VALUES (@sensor, @coletado, @origem, @valor, @documento)
            ON CONFLICT (sensor_id, coletado_em, origem) DO NOTHING
            """;
        await using var conexao = await fonte.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("sensor", amostra.SensorId);
        comando.Parameters.AddWithValue("coletado", amostra.ColetadoEmUtc);
        comando.Parameters.AddWithValue("origem", amostra.Origem);
        comando.Parameters.AddWithValue("valor", amostra.Valor);
        comando.Parameters.Add("documento", NpgsqlDbType.Jsonb).Value = JsonSerializer.Serialize(amostra, Opcoes);
        await comando.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AmostraDeSensor>> ConsultarAsync(Guid sensorId, DateTimeOffset desdeUtc,
        DateTimeOffset ateUtc, int limite, CancellationToken cancellationToken = default)
    {
        if (sensorId == Guid.Empty || desdeUtc.Offset != TimeSpan.Zero || ateUtc.Offset != TimeSpan.Zero
            || desdeUtc > ateUtc || limite is < 1 or > 10000 || ateUtc - desdeUtc > TimeSpan.FromDays(31))
            throw new ArgumentException("Período, sensor ou limite inválido.");

        const string sql = """
            SELECT documento FROM ngs.leituras_sensores
            WHERE sensor_id = @sensor AND coletado_em >= @desde AND coletado_em <= @ate
            ORDER BY coletado_em DESC, origem ASC LIMIT @limite
            """;
        await using var conexao = await fonte.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("sensor", sensorId);
        comando.Parameters.AddWithValue("desde", desdeUtc);
        comando.Parameters.AddWithValue("ate", ateUtc);
        comando.Parameters.AddWithValue("limite", limite);
        await using var leitor = await comando.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var itens = new List<AmostraDeSensor>();
        while (await leitor.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var amostra = JsonSerializer.Deserialize<AmostraDeSensor>(leitor.GetString(0), Opcoes)
                ?? throw new JsonException("Amostra inválida no banco de dados.");
            itens.Add(amostra);
        }
        itens.Reverse();
        return itens;
    }

    public async Task<IReadOnlyList<FaixaHorariaNumerica>> ResumirHorasAsync(Guid sensor,DateTimeOffset inicio,DateTimeOffset fim,CancellationToken ct)
    {
        FaixasHorarias.Validar(inicio,fim);
        if(sensor==Guid.Empty)throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            WITH amostras AS (
              SELECT DISTINCT ON(coletado_em) coletado_em,valor::numeric AS valor,documento->>'unidade' AS unidade
              FROM ngs.leituras_sensores
              WHERE sensor_id=$1 AND coletado_em >= $2 AND coletado_em < $3
                AND documento->>'qualidadeValida'='true' AND documento->>'dadosSimulados'='false'
                AND documento->>'unidade' IS NOT NULL
              ORDER BY coletado_em,origem
            )
            SELECT date_bin(interval '1 hour',coletado_em,timestamptz '2000-01-01 UTC'),count(*),avg(valor)::float8,
                   min(unidade),''::text,min(unidade)=max(unidade)
            FROM amostras GROUP BY 1 ORDER BY 1
            """);
        cmd.Parameters.AddWithValue(sensor);
        cmd.Parameters.AddWithValue(inicio);
        cmd.Parameters.AddWithValue(fim);
        return await FaixasHorarias.LerAsync(cmd,ct);
    }

    public async Task<int> ExpurgarAntesDeAsync(DateTimeOffset limiteExclusivoUtc, CancellationToken cancellationToken = default)
    {
        if (limiteExclusivoUtc.Offset != TimeSpan.Zero || limiteExclusivoUtc>DateTimeOffset.UtcNow.AddDays(-30))
            throw new ArgumentException("Use UTC e preserve ao menos 30 dias de dados brutos.", nameof(limiteExclusivoUtc));
        const string sql = "DELETE FROM ngs.leituras_sensores WHERE coletado_em < @limite";
        await using var conexao = await fonte.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("limite", limiteExclusivoUtc);
        return await comando.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
