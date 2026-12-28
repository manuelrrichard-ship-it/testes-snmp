using System.Text.RegularExpressions;
using Npgsql;

namespace Netgatewaysaver.PostgreSql;

public sealed record FaixaHorariaNumerica(DateTimeOffset InicioUtc,long Amostras,double Media,string Unidade,string Tipo,bool Homogenea);

internal static class FaixasHorarias
{
    internal static void Validar(DateTimeOffset inicio,DateTimeOffset fim)
    {
        if(inicio.Offset!=TimeSpan.Zero || fim.Offset!=TimeSpan.Zero || inicio>=fim || fim-inicio>TimeSpan.FromDays(31) ||
            inicio.Ticks%TimeSpan.TicksPerHour!=0 || fim.Ticks%TimeSpan.TicksPerHour!=0)throw new InvalidDataException("Faixas horárias UTC inválidas.");
    }
    internal static async Task<IReadOnlyList<FaixaHorariaNumerica>> LerAsync(NpgsqlCommand cmd,CancellationToken ct)
    {
        cmd.CommandTimeout=15;
        await using var r=await cmd.ExecuteReaderAsync(ct);
        var dados=new List<FaixaHorariaNumerica>();
        while(await r.ReadAsync(ct))
        {
            if(dados.Count>=744)throw new InvalidDataException("Limite de 744 horas.");
            var media=r.GetDouble(2);
            if(!double.IsFinite(media))throw new InvalidDataException("Agregação horária não finita.");
            dados.Add(new(r.GetFieldValue<DateTimeOffset>(0),r.GetInt64(1),media,r.GetString(3),r.GetString(4),r.GetBoolean(5)));
        }
        return dados;
    }
}

public sealed partial class RepositorioDeSondas
{
    public async Task<IReadOnlyList<FaixaHorariaNumerica>> ResumirHorasAsync(string pop,string sensor,DateTimeOffset inicio,DateTimeOffset fim,CancellationToken ct)
    {
        FaixasHorarias.Validar(inicio,fim);
        if(!Valido(pop)||!Regex.IsMatch(sensor,@"\A[a-zA-Z0-9._-]{1,96}\z"))throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            WITH amostras AS (
              SELECT c.instante,(l.valor->>'valor')::numeric AS valor,l.valor->>'unidade' AS unidade,l.valor->>'tipo' AS tipo
              FROM ngs.ciclos_pop c CROSS JOIN LATERAL jsonb_array_elements(c.leituras) AS l(valor)
              WHERE c.pop=$1 AND c.instante >= $2 AND c.instante < $3
                AND l.valor->>'id'=$4 AND l.valor->>'estado' IN ('OK','Aviso','Crítico')
                AND jsonb_typeof(l.valor->'valor')='number' AND jsonb_typeof(l.valor->'unidade')='string'
                AND jsonb_typeof(l.valor->'tipo')='string'
            )
            SELECT date_bin(interval '1 hour',instante,timestamptz '2000-01-01 UTC'),count(*),avg(valor)::float8,
                   min(unidade),min(tipo),min(unidade)=max(unidade) AND min(tipo)=max(tipo)
            FROM amostras GROUP BY 1 ORDER BY 1
            """);
        cmd.Parameters.AddWithValue(pop);
        cmd.Parameters.AddWithValue(inicio);
        cmd.Parameters.AddWithValue(fim);
        cmd.Parameters.AddWithValue(sensor);
        return await FaixasHorarias.LerAsync(cmd,ct);
    }
}
