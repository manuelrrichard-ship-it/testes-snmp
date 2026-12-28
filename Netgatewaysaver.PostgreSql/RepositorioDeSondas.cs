using System.Text.Json;
using Netgatewaysaver.Models;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.PostgreSql;

public sealed partial class RepositorioDeSondas(NpgsqlDataSource fonte)
{
    public static bool Valido(string? pop) => pop is {Length: >=1 and <=40} && pop.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_');

    public static async Task<bool> AssumirAsync(NpgsqlConnection conexao, string pop, CancellationToken ct)
    {
        if (!Valido(pop)) throw new InvalidDataException("POP inválido.");
        await using var cmd = new NpgsqlCommand("""
            SELECT CASE WHEN current_user = (CASE WHEN $1 = 'local' THEN 'ngs_app' ELSE 'ngs_pop_' || $1 END)
              THEN pg_try_advisory_lock(hashtextextended('ngs/sonda/' || $1,41)) ELSE NULL END
            """,conexao);
        cmd.Parameters.AddWithValue(pop);
        return await cmd.ExecuteScalarAsync(ct) as bool? ?? throw new UnauthorizedAccessException("Conta incompatível com o POP.");
    }

    public static async Task<DateTimeOffset> PublicarAsync(NpgsqlConnection conexao,string pop,string no,int intervalo,LeituraDePop[] leituras,CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("INSERT INTO ngs.ciclos_pop(pop,no,intervalo,leituras) VALUES ($1,$2,$3,$4) RETURNING instante",conexao);
        cmd.Parameters.AddWithValue(pop);
        cmd.Parameters.AddWithValue(no);
        cmd.Parameters.AddWithValue(intervalo);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(leituras,JsonSerializerOptions.Web));
        return new DateTimeOffset((DateTime)(await cmd.ExecuteScalarAsync(ct))!);
    }

    public async Task<IReadOnlyList<CicloDePop>> ConsultarAsync(string? pop,DateTimeOffset inicio,DateTimeOffset fim,CancellationToken ct)
    {
        if (pop != null && (!Valido(pop) || fim <= inicio || fim-inicio > TimeSpan.FromDays(1)))
            throw new InvalidDataException("Confira o POP e o período de até um dia.");
        await using var cmd = fonte.CreateCommand(pop == null ? """
            SELECT DISTINCT ON(pop) pop,no,intervalo,instante,leituras FROM ngs.ciclos_pop ORDER BY pop,instante DESC LIMIT 256
            """ : """
            SELECT pop,no,intervalo,instante,leituras FROM ngs.ciclos_pop
            WHERE pop=$1 AND instante >= $2 AND instante < $3 ORDER BY instante DESC LIMIT 6000
            """);
        if (pop != null)
        {
            cmd.Parameters.AddWithValue(pop);
            cmd.Parameters.AddWithValue(inicio.ToUniversalTime());
            cmd.Parameters.AddWithValue(fim.ToUniversalTime());
        }
        List<CicloDePop> lista = [];
        await using var leitor = await cmd.ExecuteReaderAsync(ct);
        int total = 0;
        while (await leitor.ReadAsync(ct))
        {
            LeituraDePop[] itens;
            try { itens = JsonSerializer.Deserialize<LeituraDePop[]>(leitor.GetString(4),JsonSerializerOptions.Web)!; }
            catch (JsonException) { continue; }
            if ((total += itens.Length) > 400000) throw new InvalidDataException("Reduza o período da consulta.");
            if (itens.Any(l => l == null || string.IsNullOrWhiteSpace(l.Id) || l.Id.Length > 96 || l.Unidade is null || l.Tipo is null ||
                l.Estado is not ("OK" or "Crítico" or "Sem dados" or "Dependente" or "Pausado") || l.Valor is double v && !double.IsFinite(v) ||
                l.Maximo is double m && !double.IsFinite(m)) || itens.DistinctBy(l => l.Id).Count() != itens.Length) continue;
            lista.Add(new(leitor.GetString(0),leitor.GetString(1),leitor.GetInt32(2),leitor.GetFieldValue<DateTimeOffset>(3),itens));
        }
        return lista;
    }
}
