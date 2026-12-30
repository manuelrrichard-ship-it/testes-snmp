using System.Globalization;
using System.Text.RegularExpressions;
using Npgsql;

namespace Netgatewaysaver.PostgreSql;

public sealed record LinhaDiaria(DateOnly Dia,string Tipo,string Unidade,long Registros,long Amostras,
    double? Minimo,double? Maximo,double? Media,long? Ok,long? Aviso,long? Critico,long? SemDados,long? Dependente,long? Pausado);
public sealed record SerieDiaria(DateOnly Desde,DateOnly AteExclusivo,LinhaDiaria[] Linhas,DateOnly[] DiasSemRegistro);

public static class HistoricoDiarioLongo
{
    public static DateOnly Data(string s)=>DateOnly.TryParseExact(s,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var d)?
        d:throw new InvalidDataException("Informe uma data UTC no formato yyyy-MM-dd.");
    public static void Validar(DateOnly de,DateOnly ate)
    {
        if(de<new DateOnly(2000,1,1) || ate<=de || ate.DayNumber-de.DayNumber>500 ||
            ate>DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
            throw new InvalidDataException("Período diário UTC de 1 a 500 dias, sem dias futuros.");
    }
    private static double? Numero(NpgsqlDataReader r,int indice)
    {
        if(r.IsDBNull(indice))return null;
        double v=r.GetDouble(indice);
        return double.IsFinite(v)?v:throw new InvalidDataException("Agregação fora do intervalo numérico.");
    }
    private static long? Contagem(NpgsqlDataReader r,int i)=>r.IsDBNull(i)?null:r.GetInt64(i);
    private static async Task<SerieDiaria> LerAsync(NpgsqlCommand cmd,DateOnly de,DateOnly ate,CancellationToken ct)
    {
        cmd.CommandTimeout=15;
        await using var r=await cmd.ExecuteReaderAsync(ct);
        var linhas=new List<LinhaDiaria>();
        while(await r.ReadAsync(ct))
        {
            if(linhas.Count>=4000)throw new InvalidDataException("Há muitas mudanças de unidade/tipo; reduza o período.");
            linhas.Add(new(r.GetFieldValue<DateOnly>(0),r.GetString(1),r.GetString(2),r.GetInt64(3),r.GetInt64(4),
                Numero(r,5),Numero(r,6),Numero(r,7),Contagem(r,8),Contagem(r,9),Contagem(r,10),
                Contagem(r,11),Contagem(r,12),Contagem(r,13)));
        }
        var dias=linhas.Select(x=>x.Dia).ToHashSet();
        return new(de,ate,linhas.ToArray(),Enumerable.Range(0,ate.DayNumber-de.DayNumber).Select(de.AddDays)
            .Where(d=>!dias.Contains(d)).ToArray());
    }
    private static DateTimeOffset Utc(DateOnly d)=>new(d.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc));

    public static async Task<SerieDiaria> PopAsync(NpgsqlDataSource fonte,string pop,string sensor,
        DateOnly de,DateOnly ate,CancellationToken ct)
    {
        Validar(de,ate);
        if(!RepositorioDeSondas.Valido(pop)||!Regex.IsMatch(sensor,@"\A[A-Za-z0-9._-]{1,96}\z"))throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            WITH parcelas AS (
                SELECT dia,tipo,unidade,registros,amostras,soma,minimo,maximo,ok,aviso,critico,indisponivel,dependente,pausado
                FROM ngs.historico_diario_pop
                WHERE pop=$1 AND sensor=$2 AND dia >= $3 AND dia < $4
                UNION ALL
                SELECT (c.instante AT TIME ZONE 'UTC')::date,l.tipo,l.unidade,
                    count(*),count(l.valor),coalesce(sum(l.valor),0),min(l.valor),max(l.valor),
                    count(*) FILTER(WHERE l.estado='OK'),count(*) FILTER(WHERE l.estado='Aviso'),
                    count(*) FILTER(WHERE l.estado='Crítico'),count(*) FILTER(WHERE l.estado='Sem dados'),
                    count(*) FILTER(WHERE l.estado='Dependente'),count(*) FILTER(WHERE l.estado='Pausado')
                FROM ngs.ciclos_pop c CROSS JOIN LATERAL ngs.leituras_validas_para_diario(c.leituras) l
                WHERE c.pop=$1 AND c.instante >= $5 AND c.instante < $6 AND l.sensor=$2
                GROUP BY 1,2,3
            )
            SELECT dia,tipo,unidade,sum(registros)::bigint,sum(amostras)::bigint,
                min(minimo)::float8,max(maximo)::float8,(sum(soma)/nullif(sum(amostras),0))::float8,
                sum(ok)::bigint,sum(aviso)::bigint,sum(critico)::bigint,sum(indisponivel)::bigint,
                sum(dependente)::bigint,sum(pausado)::bigint
            FROM parcelas GROUP BY 1,2,3 ORDER BY 1,2,3 LIMIT 4001
            """);
        cmd.Parameters.AddWithValue(pop);cmd.Parameters.AddWithValue(sensor);
        cmd.Parameters.AddWithValue(de);cmd.Parameters.AddWithValue(ate);
        cmd.Parameters.AddWithValue(Utc(de));cmd.Parameters.AddWithValue(Utc(ate));
        return await LerAsync(cmd,de,ate,ct);
    }
    public static async Task<SerieDiaria> NocAsync(NpgsqlDataSource fonte,Guid sensor,
        DateOnly de,DateOnly ate,CancellationToken ct)
    {
        Validar(de,ate);
        if(sensor==Guid.Empty)throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            WITH bruto AS (
                SELECT DISTINCT ON(coletado_em) coletado_em,valor::text::numeric AS valor,documento->>'unidade' AS unidade
                FROM ngs.leituras_sensores
                WHERE sensor_id=$1 AND coletado_em >= $4 AND coletado_em < $5
                    AND documento->>'qualidadeValida'='true' AND documento->>'dadosSimulados'='false'
                    AND length(documento->>'unidade')<=128
                ORDER BY coletado_em,origem
            ), parcelas AS (
                SELECT dia,unidade,amostras,soma,minimo,maximo FROM ngs.historico_diario_noc
                WHERE sensor_id=$1 AND dia >= $2 AND dia < $3
                UNION ALL
                SELECT (coletado_em AT TIME ZONE 'UTC')::date,unidade,count(*),sum(valor),min(valor),max(valor)
                FROM bruto GROUP BY 1,2
            )
            SELECT dia,''::text,unidade,sum(amostras)::bigint,sum(amostras)::bigint,
                min(minimo)::float8,max(maximo)::float8,(sum(soma)/nullif(sum(amostras),0))::float8,
                NULL::bigint,NULL::bigint,NULL::bigint,NULL::bigint,NULL::bigint,NULL::bigint
            FROM parcelas GROUP BY 1,2,3 ORDER BY 1,3 LIMIT 4001
            """);
        cmd.Parameters.AddWithValue(sensor);cmd.Parameters.AddWithValue(de);cmd.Parameters.AddWithValue(ate);
        cmd.Parameters.AddWithValue(Utc(de));cmd.Parameters.AddWithValue(Utc(ate));
        return await LerAsync(cmd,de,ate,ct);
    }
}
