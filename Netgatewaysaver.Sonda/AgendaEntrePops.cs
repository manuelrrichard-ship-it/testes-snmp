using System.Text.Json;
using Netgatewaysaver.PostgreSql;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.Sonda;

internal sealed record AgendaEntrePopsPedido(Guid Id,long Revisao,bool Ativo,string Frequencia,int HoraUtc,PedidoEntrePops Modelo,bool EnviarEmail=false);
internal sealed record ExclusaoAgenda(Guid Id,long Revisao);
internal sealed record AgendaEntrePopsRegistro(Guid Id,long Revisao,bool Ativo,string Frequencia,int HoraUtc,PedidoEntrePops Modelo,DateTimeOffset Proxima,DateTimeOffset TentarEm,int Tentativas,bool EnviarEmail);
internal static class AgendaEntrePops
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static readonly ApiDeOperacao.Chave Sistema=new("agenda","administracao",DateTimeOffset.MaxValue);
    private const string Colunas="id,revisao,ativo,frequencia,hora_utc,modelo,proxima,tentar_em,tentativas,enviar_email";

    internal static DateTimeOffset Proximo(string frequencia,int hora,DateTimeOffset agora)
    {
        if(hora is <0 or >23||frequencia is not ("dia" or "semana" or "mes"))throw new InvalidDataException();
        var dia=DateOnly.FromDateTime(agora.UtcDateTime);
        for(int i=0;i<=32;i++,dia=dia.AddDays(1))
        {
            var instante=new DateTimeOffset(dia.ToDateTime(new TimeOnly(hora,0)),TimeSpan.Zero);
            if(instante>agora&&(frequencia=="dia"||frequencia=="semana"&&dia.DayOfWeek==DayOfWeek.Monday||frequencia=="mes"&&dia.Day==1))return instante;
        }
        throw new InvalidDataException();
    }

    private static PedidoEntrePops Materializar(PedidoEntrePops modelo,string frequencia,DateTimeOffset instante)
    {
        if(modelo.Modo=="atual")return modelo;
        var fim=DateOnly.FromDateTime(instante.UtcDateTime);
        var inicio=frequencia switch {"semana"=>fim.AddDays(-7),"mes"=>fim.AddMonths(-1),_=>fim.AddDays(-1)};
        return modelo with {De=inicio,Ate=fim};
    }

    private static AgendaEntrePopsRegistro Ler(NpgsqlDataReader r)=>new(r.GetGuid(0),r.GetInt64(1),r.GetBoolean(2),r.GetString(3),r.GetInt32(4),
        JsonSerializer.Deserialize<PedidoEntrePops>(r.GetString(5),Json)??throw new InvalidDataException(),r.GetFieldValue<DateTimeOffset>(6),r.GetFieldValue<DateTimeOffset>(7),r.GetInt32(8),r.GetBoolean(9));

    internal static async Task<List<AgendaEntrePopsRegistro>> ListarAsync(NpgsqlDataSource fonte,CancellationToken ct)
    {
        await using var cmd=fonte.CreateCommand("SELECT "+Colunas+" FROM ngs.agendas_relatorios ORDER BY proxima,id LIMIT 32");
        await using var r=await cmd.ExecuteReaderAsync(ct);
        var lista=new List<AgendaEntrePopsRegistro>();
        while(await r.ReadAsync(ct))lista.Add(Ler(r));
        return lista;
    }

    internal static async Task<Guid> SalvarAsync(NpgsqlDataSource fonte,AgendaEntrePopsPedido p,CancellationToken ct)
    {
        if(p.Modelo==null||p.Modelo.De!=null||p.Modelo.Ate!=null||p.Revisao<0||(p.Id==Guid.Empty)!=(p.Revisao==0))throw new InvalidDataException();
        var proxima=Proximo(p.Frequencia,p.HoraUtc,DateTimeOffset.UtcNow);
        RelatorioEntrePops.Validar(Materializar(p.Modelo,p.Frequencia,DateTimeOffset.UtcNow),Sistema);
        string json=JsonSerializer.Serialize(p.Modelo,Json);
        if(json.Length>65536)throw new InvalidDataException();
        await using var conn=await fonte.OpenConnectionAsync(ct);
        await using var tx=await conn.BeginTransactionAsync(ct);
        var id=p.Id==Guid.Empty?Guid.NewGuid():p.Id;
        if(p.Revisao==0)
        {
            await using var trava=new NpgsqlCommand("LOCK TABLE ngs.agendas_relatorios IN SHARE ROW EXCLUSIVE MODE",conn,tx);
            await trava.ExecuteNonQueryAsync(ct);
            await using var qtd=new NpgsqlCommand("SELECT count(*) FROM ngs.agendas_relatorios",conn,tx);
            if(await qtd.ExecuteScalarAsync(ct) is long n&&n>=32)throw new InvalidOperationException("Limite de agendas.");
        }
        await using var cmd=new NpgsqlCommand(p.Revisao==0?
            "INSERT INTO ngs.agendas_relatorios(id,revisao,ativo,frequencia,hora_utc,modelo,proxima,tentar_em,enviar_email) VALUES($1,$2+1,$3,$4,$5,$6,$7,$7,$8)":
            "UPDATE ngs.agendas_relatorios SET revisao=revisao+1,ativo=$3,frequencia=$4,hora_utc=$5,modelo=$6,proxima=$7,tentar_em=$7,tentativas=0,enviar_email=$8 WHERE id=$1 AND revisao=$2",conn,tx);
        cmd.Parameters.AddWithValue(id);cmd.Parameters.AddWithValue(p.Revisao);cmd.Parameters.AddWithValue(p.Ativo);
        cmd.Parameters.AddWithValue(p.Frequencia);cmd.Parameters.AddWithValue(p.HoraUtc);cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,json);cmd.Parameters.AddWithValue(proxima);cmd.Parameters.AddWithValue(p.EnviarEmail);
        if(await cmd.ExecuteNonQueryAsync(ct)!=1)throw new InvalidOperationException("Revisão mudou.");
        await tx.CommitAsync(ct);
        return id;
    }

    internal static async Task ExcluirAsync(NpgsqlDataSource fonte,Guid id,long revisao,CancellationToken ct)
    {
        if(id==Guid.Empty||revisao<=0)throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("DELETE FROM ngs.agendas_relatorios WHERE id=$1 AND revisao=$2 AND NOT ativo");
        cmd.Parameters.AddWithValue(id);cmd.Parameters.AddWithValue(revisao);
        if(await cmd.ExecuteNonQueryAsync(ct)!=1)throw new InvalidOperationException("Desative a agenda ou atualize sua revisão.");
    }

    internal static async Task<List<object>> HistoricoAsync(NpgsqlDataSource fonte,Guid id,CancellationToken ct)
    {
        await using var cmd=fonte.CreateCommand("SELECT revisao,instante,concluido,estado,erro,envio_estado,envio_tentativas,envio_erro FROM ngs.execucoes_relatorios WHERE agenda=$1 ORDER BY instante DESC LIMIT 31");
        cmd.Parameters.AddWithValue(id);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        var lista=new List<object>();
        while(await r.ReadAsync(ct))lista.Add(new {revisao=r.GetInt64(0),instante=r.GetFieldValue<DateTimeOffset>(1),concluido=r.GetFieldValue<DateTimeOffset>(2),estado=r.GetString(3),erro=r.IsDBNull(4)?null:r.GetString(4),envioEstado=r.GetString(5),envioTentativas=r.GetInt32(6),envioErro=r.IsDBNull(7)?null:r.GetString(7)});
        return lista;
    }

    internal static async Task<ResultadoEntrePops?> ResultadoAsync(NpgsqlDataSource fonte,Guid id,long revisao,DateTimeOffset instante,CancellationToken ct)
    {
        await using var cmd=fonte.CreateCommand("SELECT resultado FROM ngs.execucoes_relatorios WHERE agenda=$1 AND revisao=$2 AND instante=$3");
        cmd.Parameters.AddWithValue(id);cmd.Parameters.AddWithValue(revisao);cmd.Parameters.AddWithValue(instante.ToUniversalTime());
        return await cmd.ExecuteScalarAsync(ct) is string json?JsonSerializer.Deserialize<ResultadoEntrePops>(json,Json):null;
    }

    internal static async Task RodarAsync(string conexao,CancellationToken ct)
    {
        await using var bancos=new BancosDaSonda(conexao);
        var banco=new RepositorioDeSondas(bancos.Fonte);
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var conn=await bancos.SessaoAsync(ct);
                await using var trava=new NpgsqlCommand("SELECT pg_try_advisory_lock(728194,17)",conn);
                if(await trava.ExecuteScalarAsync(ct) is not true)continue;
                var agendas=new List<AgendaEntrePopsRegistro>();
                await using(var cmd=new NpgsqlCommand("SELECT "+Colunas+" FROM ngs.agendas_relatorios WHERE ativo AND proxima<=now() AND tentar_em<=now() ORDER BY tentar_em,id LIMIT 3",conn))
                await using(var r=await cmd.ExecuteReaderAsync(ct))
                {while(await r.ReadAsync(ct))agendas.Add(Ler(r));}
                foreach(var a in agendas)
                {
                    string? resultado=null,erro=null;
                    try
                    {
                        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
                        prazo.CancelAfter(TimeSpan.FromSeconds(90));
                        var rel=await RelatorioEntrePops.GerarAsync(Materializar(a.Modelo,a.Frequencia,a.Proxima),Sistema,bancos.Fonte,banco,prazo.Token);
                        resultado=JsonSerializer.Serialize(rel,Json);
                        if(System.Text.Encoding.UTF8.GetByteCount(resultado)>2*1024*1024)throw new InvalidDataException();
                    }
                    catch(Exception e) when(!ct.IsCancellationRequested&&e is not OutOfMemoryException)
                    {resultado=null;erro=e.GetType().Name;}
                    bool repetir=resultado==null&&a.Tentativas<2;
                    var agora=DateTimeOffset.UtcNow;
                    var proxima=repetir?a.Proxima:Proximo(a.Frequencia,a.HoraUtc,agora);
                    await using var tx=await conn.BeginTransactionAsync(ct);
                    await using var atualizar=new NpgsqlCommand("UPDATE ngs.agendas_relatorios SET proxima=$1,tentar_em=$2,tentativas=$3 WHERE id=$4 AND revisao=$5 AND proxima=$6 AND ativo",conn,tx);
                    atualizar.Parameters.AddWithValue(proxima);atualizar.Parameters.AddWithValue(repetir?agora.AddMinutes(5):proxima);atualizar.Parameters.AddWithValue(repetir?a.Tentativas+1:0);
                    atualizar.Parameters.AddWithValue(a.Id);atualizar.Parameters.AddWithValue(a.Revisao);atualizar.Parameters.AddWithValue(a.Proxima);
                    if(await atualizar.ExecuteNonQueryAsync(ct)==1&&!repetir)
                    {
                        await using var gravar=new NpgsqlCommand("INSERT INTO ngs.execucoes_relatorios(agenda,revisao,instante,estado,resultado,erro,envio_estado) VALUES($1,$2,$3,$4,$5,$6,$7)",conn,tx);
                        gravar.Parameters.AddWithValue(a.Id);gravar.Parameters.AddWithValue(a.Revisao);gravar.Parameters.AddWithValue(a.Proxima);
                        gravar.Parameters.AddWithValue(resultado==null?"erro":"pronto");
                        gravar.Parameters.AddWithValue(NpgsqlDbType.Jsonb,(object?)resultado??DBNull.Value);
                        gravar.Parameters.AddWithValue(NpgsqlDbType.Text,(object?)erro??DBNull.Value);
                        gravar.Parameters.AddWithValue(a.EnviarEmail&&resultado!=null?"pendente":"nao-solicitado");
                        await gravar.ExecuteNonQueryAsync(ct);
                        await using var limpar=new NpgsqlCommand("""
                            DELETE FROM ngs.execucoes_relatorios WHERE agenda=$1 AND
                            (concluido<now()-interval '90 days' OR (revisao,instante) IN
                                (SELECT revisao,instante FROM ngs.execucoes_relatorios WHERE agenda=$1 ORDER BY instante DESC,revisao DESC OFFSET 31))
                            """,conn,tx);
                        limpar.Parameters.AddWithValue(a.Id);await limpar.ExecuteNonQueryAsync(ct);
                    }
                    await tx.CommitAsync(ct);
                }
                await using var expirar=new NpgsqlCommand("DELETE FROM ngs.execucoes_relatorios WHERE concluido<now()-interval '90 days'",conn);
                await expirar.ExecuteNonQueryAsync(ct);
            }
            catch(Exception e) when(!ct.IsCancellationRequested&&e is not OutOfMemoryException)
            {Console.Error.WriteLine("Agenda de relatórios: "+e.GetType().Name);}
        }while(await timer.WaitForNextTickAsync(ct));
    }
}
