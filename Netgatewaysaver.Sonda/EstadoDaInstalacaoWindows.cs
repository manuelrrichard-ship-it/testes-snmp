using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

namespace Netgatewaysaver.Sonda;

[SupportedOSPlatform("windows")]
internal static class EstadoDaInstalacaoWindows
{
    internal static async Task<object> ConsultarAsync(CancellationToken ct)
    {
        string raiz=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NetgatewaysaverSonda");
        var plano=PlanoDeColeta.Abrir(Path.Combine(raiz,"plano.json"));
        if(plano.Central||plano.Pop=="local")throw new InvalidDataException("Atualização assistida apenas para sondas de POP.");
        string cofre=Path.Combine(raiz,"segredos.dpapi");
        if(new FileInfo(cofre).Length>1048576)throw new InvalidDataException();
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(cofre),null,DataProtectionScope.LocalMachine);
        Dictionary<string,string> segredos;
        try{segredos=JsonSerializer.Deserialize<Dictionary<string,string>>(bytes)??throw new InvalidDataException();}
        finally{CryptographicOperations.ZeroMemory(bytes);}
        string conexao=segredos.TryGetValue("NGS_SONDA_BANCO",out var c)?c:throw new InvalidDataException();
        segredos.Clear();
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

}
