using System.Text.Json;
using Netgatewaysaver.Models;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.PostgreSql;

public sealed record EstadoDaCentral(string No,long Revisao,DateTimeOffset Instante,EstadoAtualDeSensor[] Estados,string Informacao)
{
    public bool Recente => DateTimeOffset.UtcNow-Instante<TimeSpan.FromSeconds(25) && Instante<=DateTimeOffset.UtcNow.AddSeconds(10);
    public static async Task PublicarAsync(NpgsqlConnection conexao,string no,long revisao,
        IReadOnlyList<EstadoAtualDeSensor> estados,string informacao,CancellationToken ct)
    {
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO ngs.central_ativa(id,no,revisao,estados,informacao) VALUES (1,$1,$2,$3,$4)
            ON CONFLICT(id) DO UPDATE SET no=excluded.no,revisao=excluded.revisao,
                instante=clock_timestamp(),estados=excluded.estados,informacao=excluded.informacao
            """,conexao);
        cmd.Parameters.AddWithValue(no);
        cmd.Parameters.AddWithValue(revisao);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(estados,JsonSerializerOptions.Web));
        cmd.Parameters.AddWithValue(informacao);
        await cmd.ExecuteNonQueryAsync(ct);
    }
    public static async Task<EstadoDaCentral?> LerAsync(NpgsqlDataSource fonte,CancellationToken ct)
    {
        await using var cmd=fonte.CreateCommand("SELECT no,revisao,instante,estados,informacao FROM ngs.central_ativa WHERE id=1");
        await using var r=await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new(r.GetString(0),r.GetInt64(1),r.GetFieldValue<DateTimeOffset>(2),
            JsonSerializer.Deserialize<EstadoAtualDeSensor[]>(r.GetString(3),JsonSerializerOptions.Web)??[],r.GetString(4));
    }
}
