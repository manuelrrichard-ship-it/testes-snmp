using Npgsql;

namespace Netgatewaysaver.Sonda;

internal static class EstadoDaInstalacao
{
    internal static async Task<object> ConsultarAsync(PlanoDeColeta plano,string conexao,CancellationToken ct)
    {
        if(plano.Central||plano.Pop=="local")throw new InvalidDataException("Atualização apenas para sondas de POP.");
        var cfg=new NpgsqlConnectionStringBuilder(ColetorDeServicos.ConexaoSegura(conexao));
        if(cfg.Username!="ngs_pop_"+plano.Pop||cfg.SslMode!=SslMode.VerifyFull)throw new InvalidDataException("Conta ou TLS da sonda inválidos.");
        await using var bancos=new BancosDaSonda(cfg.ConnectionString);
        await using var sessao=await bancos.SessaoAsync(ct);
        await using var cmd=new NpgsqlCommand("""
            SELECT versao,instante,titular,instante BETWEEN now()-make_interval(secs=>CASE WHEN titular THEN intervalo*3 ELSE 30 END) AND now()+interval '5 seconds',
              estado_plano,revisao_aplicada,revisao_disponivel,
              (SELECT count(*) FROM ngs.nos_coleta b WHERE b.pop=a.pop AND b.no<>a.no AND NOT b.titular
               AND b.instante BETWEEN now()-interval '30 seconds' AND now()+interval '5 seconds'
               AND b.estado_plano IN ('aplicado','local') AND b.revisao_aplicada=b.revisao_disponivel),
              (SELECT count(*) FROM ngs.nos_coleta b WHERE b.pop=a.pop AND b.no<>a.no AND b.titular
               AND b.instante BETWEEN now()-make_interval(secs=>b.intervalo*3) AND now()+interval '5 seconds'
               AND b.estado_plano IN ('aplicado','local') AND b.revisao_aplicada=b.revisao_disponivel)
            FROM ngs.nos_coleta a WHERE pop=$1 AND no=$2
            """,sessao);
        cmd.Parameters.AddWithValue(plano.Pop);
        cmd.Parameters.AddWithValue(plano.No);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct))throw new InvalidDataException("Nó ainda não registrado no banco.");
        return new {plano.Pop,plano.No,versao=r.GetString(0),instante=r.GetFieldValue<DateTimeOffset>(1),
            titular=r.GetBoolean(2),atual=r.GetBoolean(3),estadoPlano=r.GetString(4),revisaoAplicada=r.GetInt64(5),
            revisaoDisponivel=r.GetInt64(6),reservasAtuais=r.GetInt64(7),titularesAtuais=r.GetInt64(8)};
    }

    internal static async Task<object> ConsultarLinuxAsync(CancellationToken ct)
    {
        if(!OperatingSystem.IsLinux()||!Console.IsInputRedirected)throw new InvalidDataException();
        var plano=PlanoDeColeta.Abrir("/opt/netgatewaysaver-sonda/plano.json");
        var entrada=new char[8193];
        int lidos=await Console.In.ReadBlockAsync(entrada.AsMemory(),ct);
        try
        {
            if(lidos is <1 or >8192)throw new InvalidDataException("Credencial de instalação inválida.");
            return await ConsultarAsync(plano,new string(entrada,0,lidos),ct);
        }
        finally{Array.Clear(entrada);}
    }
}
