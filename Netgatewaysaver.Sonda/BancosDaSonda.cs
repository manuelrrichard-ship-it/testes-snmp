using Npgsql;
using System.Reflection;

namespace Netgatewaysaver.Sonda;

internal sealed class BancosDaSonda : IAsyncDisposable
{
    private readonly NpgsqlConnectionStringBuilder cfg;
    private readonly NpgsqlMultiHostDataSource? grupo;
    internal NpgsqlDataSource Fonte {get;}
    public BancosDaSonda(string conexao)
    {
        cfg=new(ColetorDeServicos.ConexaoSegura(conexao));
        if(!cfg.Host!.Contains(',')) { Fonte=NpgsqlDataSource.Create(cfg.ConnectionString);return; }
        cfg.Remove("Target Session Attributes");
        grupo=new NpgsqlDataSourceBuilder(cfg.ConnectionString).BuildMultiHost();
        Fonte=grupo.WithTargetSession(TargetSessionAttributes.ReadWrite);
    }
    internal async Task<NpgsqlConnection> SessaoAsync(CancellationToken ct)
    {
        var atual=new NpgsqlConnectionStringBuilder(cfg.ConnectionString){Pooling=false};
        if(grupo!=null)
        {
            await using var escolhido=await Fonte.OpenConnectionAsync(ct);
            atual.Host=escolhido.Host;
            atual.Port=escolhido.Port;
        }
        var sessao=new NpgsqlConnection(atual.ConnectionString);
        try
        {
            await sessao.OpenAsync(ct);
            await using var verificar=new NpgsqlCommand("SELECT NOT pg_is_in_recovery() AND current_setting('transaction_read_only')='off'",sessao);
            if(await verificar.ExecuteScalarAsync(ct) is not true) throw new IOException("Banco indisponível para escrita.");
            return sessao;
        }
        catch {await sessao.DisposeAsync();throw;}
    }
    public async ValueTask DisposeAsync()
    {
        await Fonte.DisposeAsync();
        if(grupo!=null) await grupo.DisposeAsync();
    }
}

internal static class NosDaRede
{
    public static async Task SinalAsync(NpgsqlConnection conexao,PlanoDeColeta p,bool titular,int pendencias,CancellationToken ct,EstadoDaDistribuicao? estado=null)
    {
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO ngs.nos_coleta(pop,no,titular,intervalo,sensores,pendencias,versao,revisao_aplicada,revisao_disponivel,estado_plano)
            VALUES($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)
            ON CONFLICT(pop,no) DO UPDATE SET titular=excluded.titular,intervalo=excluded.intervalo,
                sensores=excluded.sensores,pendencias=excluded.pendencias,versao=excluded.versao,instante=clock_timestamp(),
                revisao_aplicada=excluded.revisao_aplicada,revisao_disponivel=excluded.revisao_disponivel,estado_plano=excluded.estado_plano
            """,conexao);
        cmd.Parameters.AddWithValue(p.Pop);cmd.Parameters.AddWithValue(p.No);cmd.Parameters.AddWithValue(titular);
        cmd.Parameters.AddWithValue(p.Intervalo);cmd.Parameters.AddWithValue(p.Sensores.Length);cmd.Parameters.AddWithValue(pendencias);
        string versao=typeof(NosDaRede).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]??"";
        cmd.Parameters.AddWithValue(versao);
        estado??=new EstadoDaDistribuicao();
        cmd.Parameters.AddWithValue(estado.Aplicada);
        cmd.Parameters.AddWithValue(estado.Disponivel);
        cmd.Parameters.AddWithValue(estado.Estado);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static async Task<object> ConsultarAsync(NpgsqlDataSource fonte,CancellationToken ct,string? escopoPop=null)
    {
        await using var cmd=fonte.CreateCommand("""
            SELECT pop,no,titular,sensores,pendencias,versao,instante,
                instante BETWEEN now()-make_interval(secs=>CASE WHEN titular THEN intervalo*3 ELSE 30 END) AND now()+interval '5 seconds',revisao_aplicada,revisao_disponivel,estado_plano
            FROM ngs.nos_coleta WHERE ($1::text IS NULL OR pop=$1) ORDER BY pop,no LIMIT 2048
            """);
        cmd.Parameters.Add(new NpgsqlParameter{NpgsqlDbType=NpgsqlTypes.NpgsqlDbType.Text,Value=(object?)escopoPop??DBNull.Value});
        await using var r=await cmd.ExecuteReaderAsync(ct);
        var lista=new List<object>();
        while(await r.ReadAsync(ct)) lista.Add(new {pop=r.GetString(0),no=r.GetString(1),titular=r.GetBoolean(2),
            sensores=r.GetInt32(3),pendencias=r.GetInt32(4),versao=r.GetString(5),instante=r.GetDateTime(6),atual=r.GetBoolean(7),revisaoAplicada=r.GetInt64(8),revisaoDisponivel=r.GetInt64(9),estadoPlano=r.GetString(10)});
        return lista;
    }
}
