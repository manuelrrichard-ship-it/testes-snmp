using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.PostgreSql;

public sealed class RepositorioPostgreSqlDeFluxos(NpgsqlDataSource fonte) : IHistoricoDeFluxos
{
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<MinutoDeFluxos>> LerAsync(DateTimeOffset desde, Guid excetoSessao, CancellationToken ct)
    {
        await using var comando = fonte.CreateCommand("""
            SELECT minuto, sum(registros)::bigint, sum(bytes), sum(tcp), sum(udp), sum(ipv6), sum(amostrados)::bigint
            FROM ngs.fluxos_minuto WHERE minuto >= $1 AND sessao <> $2
            GROUP BY minuto ORDER BY minuto
            """);
        comando.Parameters.AddWithValue(desde.ToUniversalTime());
        comando.Parameters.AddWithValue(excetoSessao);
        await using var leitor = await comando.ExecuteReaderAsync(ct);
        List<MinutoDeFluxos> resultado = [];
        while (await leitor.ReadAsync(ct))
            resultado.Add(new(leitor.GetFieldValue<DateTimeOffset>(0), leitor.GetInt64(1), leitor.GetDecimal(2),
                leitor.GetDecimal(3), leitor.GetDecimal(4), leitor.GetDecimal(5), leitor.GetInt64(6)));
        return resultado;
    }

    public async Task GravarAsync(Guid sessao, IReadOnlyList<MinutoDeFluxos> lote, CancellationToken ct)
    {
        if (lote.Count == 0) return;
        await using var comando = fonte.CreateCommand("""
            INSERT INTO ngs.fluxos_minuto AS anterior (minuto, sessao, registros, bytes, tcp, udp, ipv6, amostrados)
            SELECT minuto, $1, registros, bytes, tcp, udp, ipv6, amostrados FROM jsonb_to_recordset($2)
                AS l(minuto timestamptz, registros bigint, bytes numeric, tcp numeric, udp numeric, ipv6 numeric, amostrados bigint)
            ON CONFLICT (minuto, sessao) DO UPDATE SET
                registros = excluded.registros, bytes = excluded.bytes, tcp = excluded.tcp,
                udp = excluded.udp, ipv6 = excluded.ipv6, amostrados = excluded.amostrados
            WHERE anterior.registros < excluded.registros
            """);
        comando.Parameters.AddWithValue(sessao);
        comando.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(lote, Opcoes));
        await comando.ExecuteNonQueryAsync(ct);
    }

    public async Task ExpurgarAsync(DateTimeOffset corte, CancellationToken ct)
    {
        await using var comando = fonte.CreateCommand("DELETE FROM ngs.fluxos_minuto WHERE minuto < $1");
        comando.Parameters.AddWithValue(corte.ToUniversalTime());
        await comando.ExecuteNonQueryAsync(ct);
    }
}
