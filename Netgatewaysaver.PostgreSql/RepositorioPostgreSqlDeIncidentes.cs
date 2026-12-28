using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Eventos;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.PostgreSql;

public sealed class RepositorioPostgreSqlDeIncidentes : IRepositorioDeIncidentes
{
    private readonly NpgsqlDataSource fonte;
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public RepositorioPostgreSqlDeIncidentes(NpgsqlDataSource fonte)
    {
        this.fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));
    }

    public async Task<IReadOnlyList<IncidenteDeRede>> ListarAsync(CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT documento FROM ngs.incidentes_aplicacao ORDER BY atualizado_em DESC LIMIT 10000";
        return await ConsultarAsync(sql, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<IncidenteDeRede>> ListarOperacionaisAsync(int deslocamento, int limite, CancellationToken ct)
    {
        if (deslocamento is < 0 or > 100000 || limite is < 1 or > 501) throw new ArgumentOutOfRangeException(nameof(limite));
        await using var comando = fonte.CreateCommand("""
            SELECT documento FROM ngs.incidentes_aplicacao
            WHERE documento->>'dadosSimulados' = 'false'
            ORDER BY atualizado_em DESC, id ASC LIMIT @limite OFFSET @inicio
            """);
        comando.Parameters.AddWithValue("limite", limite);
        comando.Parameters.AddWithValue("inicio", deslocamento);
        return await LerAsync(comando, ct).ConfigureAwait(false);
    }

    public async Task<IncidenteDeRede?> ObterPorIdAsync(Guid incidenteId, CancellationToken cancellationToken = default)
    {
        if (incidenteId == Guid.Empty) throw new ArgumentException("ID inválido.", nameof(incidenteId));
        const string sql = "SELECT documento FROM ngs.incidentes_aplicacao WHERE id = @valor";
        return (await ConsultarAsync(sql, incidenteId, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
    }

    public async Task<IncidenteDeRede?> ObterPorEventoAsync(Guid eventoId, CancellationToken cancellationToken = default)
    {
        if (eventoId == Guid.Empty) throw new ArgumentException("Evento inválido.", nameof(eventoId));
        const string sql = "SELECT documento FROM ngs.incidentes_aplicacao WHERE documento->'eventosRelacionados' @> @valor::jsonb LIMIT 1";
        return (await ConsultarAsync(sql, JsonSerializer.Serialize(new[] { eventoId }, Opcoes), cancellationToken).ConfigureAwait(false)).FirstOrDefault();
    }

    public async Task<IncidenteDeRede?> ObterAtivoPorChaveAsync(string chaveDeCorrelacao, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(chaveDeCorrelacao) || chaveDeCorrelacao.Length > 512)
            throw new ArgumentException("Chave inválida.", nameof(chaveDeCorrelacao));
        const string sql = "SELECT documento FROM ngs.incidentes_aplicacao WHERE chave_correlacao = @valor AND estado NOT IN (3,4) LIMIT 1";
        return (await ConsultarAsync(sql, chaveDeCorrelacao, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
    }

    public async Task SalvarAsync(IncidenteDeRede incidente, long? versaoEsperada, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(incidente);
        if (incidente.Id == Guid.Empty || string.IsNullOrWhiteSpace(incidente.ChaveDeCorrelacao)
            || incidente.ChaveDeCorrelacao.Length > 512 || incidente.Versao < 1)
            throw new ArgumentException("Incidente inválido.", nameof(incidente));

        await using var conexao = await fonte.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        string sql = versaoEsperada is null
            ? "INSERT INTO ngs.incidentes_aplicacao (id, chave_correlacao, estado, versao, atualizado_em, documento) VALUES (@id,@chave,@estado,@versao,@atualizado,@documento) ON CONFLICT (id) DO NOTHING"
            : "UPDATE ngs.incidentes_aplicacao SET chave_correlacao=@chave, estado=@estado, versao=@versao, atualizado_em=@atualizado, documento=@documento WHERE id=@id AND versao=@esperada";
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("id", incidente.Id);
        comando.Parameters.AddWithValue("chave", incidente.ChaveDeCorrelacao);
        comando.Parameters.AddWithValue("estado", (int)incidente.Estado);
        comando.Parameters.AddWithValue("versao", incidente.Versao);
        comando.Parameters.AddWithValue("atualizado", incidente.AtualizadoEmUtc);
        comando.Parameters.Add("documento", NpgsqlDbType.Jsonb).Value = JsonSerializer.Serialize(incidente, Opcoes);
        if (versaoEsperada is not null)
        {
            if (incidente.Versao != versaoEsperada.Value + 1)
                throw new InvalidOperationException("Versão do incidente inválida.");
            comando.Parameters.AddWithValue("esperada", versaoEsperada.Value);
        }
        else if (incidente.Versao != 1)
            throw new InvalidOperationException("Incidente novo deve iniciar na versão 1.");

        try
        {
            if (await comando.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("Conflito de versão do incidente.");
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new InvalidOperationException("Conflito de correlação: incidente ativo já registrado.", erro);
        }
    }

    private async Task<IReadOnlyList<IncidenteDeRede>> ConsultarAsync(string sql, object? valor, CancellationToken ct)
    {
        await using var conexao = await fonte.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var comando = new NpgsqlCommand(sql, conexao);
        if (valor is not null) comando.Parameters.AddWithValue("valor", valor);
        return await LerAsync(comando, ct).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<IncidenteDeRede>> LerAsync(NpgsqlCommand comando, CancellationToken ct)
    {
        await using var leitor = await comando.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var incidentes = new List<IncidenteDeRede>();
        while (await leitor.ReadAsync(ct).ConfigureAwait(false))
        {
            var incidente = JsonSerializer.Deserialize<IncidenteDeRede>(leitor.GetString(0), Opcoes)
                ?? throw new JsonException("Documento de incidente inválido no banco.");
            incidentes.Add(incidente);
        }
        return incidentes;
    }
}
