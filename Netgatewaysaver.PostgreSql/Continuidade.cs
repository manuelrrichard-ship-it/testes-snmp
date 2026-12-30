using System.Text.Json;
using Netgatewaysaver.Models;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.PostgreSql;

public sealed record PoliticaDePop(string Pop,string Sensor,double? Minimo=null,double? Maximo=null,
    DateTimeOffset? PausaAte=null,string Equipe="",int Atraso=0,int Repetir=0,
    string Dias="",string Inicio="",string Fim="",int FusoMinutos=-180,bool PausarColeta=false,int Escalar=0,
    double? VariacaoMaxima=null,double? SomaMaxima=null,int JanelaSegundos=3600)
{
    private static bool Hora(string valor,out TimeOnly hora) => TimeOnly.TryParseExact(valor,"HH:mm",
        System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out hora);
    internal bool AgendaValida() => Dias!=null && Inicio!=null && Fim!=null && FusoMinutos is >=-720 and <=840 &&
        JanelaSegundos is >=15 and <=86400 &&
        (VariacaoMaxima is not double v || double.IsFinite(v) && v>=0) &&
        (SomaMaxima is not double s || double.IsFinite(s) && s>=0) &&
        Escalar is >=0 and <=604800 && (Dias.Length==0 && Inicio.Length==0 && Fim.Length==0 ||
        Dias.Length is >0 and <=7 && Dias.All(c=>c is >= '1' and <= '7') && Dias.Distinct().Count()==Dias.Length &&
        Hora(Inicio,out var inicio) && Hora(Fim,out var fim) && inicio!=fim);
    public bool EmManutencao(DateTimeOffset agora)
    {
        if (PausaAte>agora) return true;
        if (string.IsNullOrEmpty(Dias) || !Hora(Inicio,out var inicio) || !Hora(Fim,out var fim)) return false;
        var local=agora.ToOffset(TimeSpan.FromMinutes(FusoMinutos));
        var hora=TimeOnly.FromDateTime(local.DateTime);
        if (fim<inicio && hora<fim) local=local.AddDays(-1);
        int dia=local.DayOfWeek==DayOfWeek.Sunday?7:(int)local.DayOfWeek;
        return Dias.Contains((char)('0'+dia)) && (inicio<fim?hora>=inicio && hora<fim:hora>=inicio || hora<fim);
    }
}

public sealed partial class RepositorioDeSondas
{
    public static async Task RegistrarCicloAsync(NpgsqlConnection conexao,CicloDePop ciclo,bool atrasado,CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO ngs.ciclos_pop(pop,no,intervalo,instante,leituras,reenviado)
            SELECT $1,$2,$3,$4,$5,$6 WHERE NOT $6 OR NOT EXISTS
              (SELECT FROM ngs.ciclos_pop WHERE pop=$1 AND no<>$2
              AND instante BETWEEN $4::timestamptz-($3 * interval '0.8 seconds') AND $4::timestamptz+($3 * interval '0.8 seconds'))
            ON CONFLICT DO NOTHING
            """,conexao);
        cmd.Parameters.AddWithValue(ciclo.Pop);
        cmd.Parameters.AddWithValue(ciclo.No);
        cmd.Parameters.AddWithValue(ciclo.Intervalo);
        cmd.Parameters.AddWithValue(ciclo.Instante.ToUniversalTime());
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(ciclo.Leituras,JsonSerializerOptions.Web));
        cmd.Parameters.AddWithValue(atrasado);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task SalvarPoliticaAsync(PoliticaDePop p,CancellationToken ct)
    {
        if (!p.AgendaValida() || !Valido(p.Pop) || string.IsNullOrWhiteSpace(p.Sensor) || p.Sensor.Length>96 ||
            p.Sensor.Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-')) ||
            p.Equipe is null || p.Equipe.Length>96 || p.Equipe.Any(char.IsControl) ||
            p.Minimo>p.Maximo || p.Atraso is <0 or >86400 || p.Repetir is <0 or >604800 ||
            p.Minimo is double min && !double.IsFinite(min) || p.Maximo is double max && !double.IsFinite(max))
            throw new InvalidDataException("Política ou limites inválidos.");
        await using var cmd = fonte.CreateCommand("""
            INSERT INTO ngs.politicas_pop(pop,sensor,documento) VALUES($1,$2,$3)
            ON CONFLICT(pop,sensor) DO UPDATE SET documento=excluded.documento
            """);
        cmd.Parameters.AddWithValue(p.Pop);
        cmd.Parameters.AddWithValue(p.Sensor);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(p,JsonSerializerOptions.Web));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<PoliticaDePop>> PoliticasAsync(string pop,CancellationToken ct)
    {
        if (!Valido(pop)) throw new InvalidDataException("POP inválido.");
        await using var cmd = fonte.CreateCommand("SELECT documento FROM ngs.politicas_pop WHERE pop=$1 ORDER BY sensor");
        cmd.Parameters.AddWithValue(pop);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        List<PoliticaDePop> itens = [];
        while (await r.ReadAsync(ct)) itens.Add(JsonSerializer.Deserialize<PoliticaDePop>(r.GetString(0),JsonSerializerOptions.Web)!);
        return itens;
    }

    public async Task ConsolidarAsync(string pop,DateOnly dia,IReadOnlyList<IndicadorDePop> itens,CancellationToken ct)
    {
        await using var cmd = fonte.CreateCommand("""
            INSERT INTO ngs.resumos_pop(pop,dia,itens) VALUES($1,$2,$3) ON CONFLICT(pop,dia) DO UPDATE SET itens=excluded.itens
            """);
        cmd.Parameters.AddWithValue(pop);
        cmd.Parameters.AddWithValue(dia);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(itens,JsonSerializerOptions.Web));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<IndicadorDePop>> ResumirAsync(string pop,int dias,CancellationToken ct)
    {
        if (!Valido(pop) || dias is not (7 or 30 or 90 or 365)) throw new InvalidDataException("Período ou POP inválido.");
        var fim = DateOnly.FromDateTime(DateTime.UtcNow);
        return await ResumirPeriodoAsync(pop,fim.AddDays(-dias),fim,ct);
    }
    public async Task<List<IndicadorDePop>> ResumirPeriodoAsync(string pop,DateOnly inicio,DateOnly fim,CancellationToken ct)
    {
        int dias=fim.DayNumber-inicio.DayNumber;
        if (!Valido(pop) || dias is <1 or >365 || fim>DateOnly.FromDateTime(DateTime.UtcNow)) throw new InvalidDataException("Período de relatório inválido.");
        await using var cmd = fonte.CreateCommand("""
            SELECT itens FROM ngs.resumos_pop WHERE pop=$1 AND dia >= $2 AND dia < $3 ORDER BY dia
            """);
        cmd.Parameters.AddWithValue(pop);
        cmd.Parameters.AddWithValue(inicio);
        cmd.Parameters.AddWithValue(fim);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        List<IndicadorDePop> itens = [];
        while (await r.ReadAsync(ct))
        {
            if (itens.Count>150000) throw new InvalidDataException("Reduza o período.");
            itens.AddRange(JsonSerializer.Deserialize<IndicadorDePop[]>(r.GetString(0),JsonSerializerOptions.Web) ?? []);
        }
        return itens.GroupBy(i=>i.Id).Select(g=>{
            var validos = g.Where(x=>x.Disponibilidade!=null && x.Cobertura>0).ToArray();
            double peso = validos.Sum(x=>x.Cobertura);
            return new IndicadorDePop(g.Key,g.Sum(x=>x.Amostras),peso==0 ? null :
                validos.Sum(x=>x.Disponibilidade!.Value*x.Cobertura)/peso,peso/dias,g.Last().Ultimo,g.Last().Unidade,null,null);
        }).OrderBy(x=>x.Id).ToList();
    }
}
