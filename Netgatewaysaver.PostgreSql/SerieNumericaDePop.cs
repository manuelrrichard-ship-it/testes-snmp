using System.Text.Json;
using System.Text.RegularExpressions;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.PostgreSql;

public sealed record AmostraNumericaDePop(DateTimeOffset Instante,LeituraDePop Leitura);

public sealed partial class RepositorioDeSondas
{
    public async Task<IReadOnlyList<CicloDePop>> UltimoAsync(string pop,CancellationToken ct)
    {
        if(!Valido(pop))throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            SELECT pop,no,intervalo,instante,leituras FROM ngs.ciclos_pop
            WHERE pop=$1 ORDER BY instante DESC LIMIT 1
            """);
        cmd.Parameters.AddWithValue(pop);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct))return [];
        var itens=JsonSerializer.Deserialize<LeituraDePop[]>(r.GetString(4),JsonSerializerOptions.Web)??[];
        return [new(r.GetString(0),r.GetString(1),r.GetInt32(2),r.GetFieldValue<DateTimeOffset>(3),itens)];
    }

    public async Task<IReadOnlyList<AmostraNumericaDePop>> SerieNumericaAsync(string pop,string sensor,
        DateTimeOffset inicio,DateTimeOffset fim,int limite,CancellationToken ct)
    {
        if(!Valido(pop) || !Regex.IsMatch(sensor,@"\A[a-zA-Z0-9._-]{1,96}\z") || fim<=inicio ||
            fim-inicio>TimeSpan.FromDays(31) || limite is <1 or >10000)throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            SELECT c.instante,l.valor::text
            FROM ngs.ciclos_pop c CROSS JOIN LATERAL jsonb_array_elements(c.leituras) AS l(valor)
            WHERE c.pop=$1 AND c.instante BETWEEN $2 AND $3 AND l.valor->>'id'=$4
              AND jsonb_typeof(l.valor->'valor')='number'
              AND l.valor->>'estado' IN ('OK','Aviso','Crítico')
            ORDER BY c.instante DESC LIMIT $5
            """);
        cmd.Parameters.AddWithValue(pop);
        cmd.Parameters.AddWithValue(inicio.ToUniversalTime());
        cmd.Parameters.AddWithValue(fim.ToUniversalTime());
        cmd.Parameters.AddWithValue(sensor);
        cmd.Parameters.AddWithValue(limite);
        cmd.CommandTimeout=20;
        await using var r=await cmd.ExecuteReaderAsync(ct);
        var lista=new List<AmostraNumericaDePop>();
        while(await r.ReadAsync(ct))
        {
            var l=JsonSerializer.Deserialize<LeituraDePop>(r.GetString(1),JsonSerializerOptions.Web);
            if(l!=null && l.Id==sensor)lista.Add(new(r.GetFieldValue<DateTimeOffset>(0),l));
        }
        return lista;
    }
}
