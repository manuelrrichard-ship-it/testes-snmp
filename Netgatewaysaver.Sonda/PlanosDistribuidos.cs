using System.Text.Json;
using Netgatewaysaver.PostgreSql;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.Sonda;

internal sealed record AjusteDistribuido(Medicao[] Sensores,int Intervalo,int Paralelismo);
internal sealed record PublicacaoDePlano(string Pop,long Revisao,AjusteDistribuido? Documento);
internal sealed record RestauracaoDePlano(string Pop,long RevisaoAtual,long RevisaoOrigem);
internal sealed record EstadoDaDistribuicao(long Aplicada=0,long Disponivel=0,string Estado="local");
internal static class PlanosDistribuidos
{
    internal static async Task<PublicacaoDePlano> LerAsync(NpgsqlConnection conexao,string pop,CancellationToken ct)
    {
        if(!RepositorioDeSondas.Valido(pop))throw new InvalidDataException();
        await using var cmd=new NpgsqlCommand("SELECT revisao,documento::text FROM ngs.planos_pop WHERE pop=$1",conexao);
        cmd.Parameters.AddWithValue(pop);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct))return new(pop,0,null);
        return new(pop,r.GetInt64(0),JsonSerializer.Deserialize<AjusteDistribuido>(r.GetString(1),PlanoDeColeta.Json));
    }
    internal static async Task<PublicacaoDePlano> LerAsync(NpgsqlDataSource fonte,string pop,CancellationToken ct)
    {
        await using var conexao=await fonte.OpenConnectionAsync(ct);
        return await LerAsync(conexao,pop,ct);
    }

    internal static async Task PublicarAsync(NpgsqlDataSource fonte,PublicacaoDePlano p,CancellationToken ct)
    {
        if(!RepositorioDeSondas.Valido(p.Pop)||p.Pop=="local"||p.Revisao<0||p.Revisao>=long.MaxValue-1)
            throw new InvalidDataException("POP ou revisão inválida. O plano local da central é administrado no servidor.");
        if(p.Documento is {} ajuste)
        {
            if(ajuste.Sensores==null||ajuste.Sensores.Any(x=>x==null))throw new InvalidDataException();
            new PlanoDeColeta(p.Pop,"validacao",ajuste.Sensores,ajuste.Intervalo,ajuste.Paralelismo).Validar();
        }
        string json=JsonSerializer.Serialize(p.Documento,PlanoDeColeta.Json);
        if(System.Text.Encoding.UTF8.GetByteCount(json)>1048576)throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            INSERT INTO ngs.planos_pop(pop,revisao,documento)
            SELECT $1,1,$3 WHERE $2=0 OR EXISTS(SELECT 1 FROM ngs.planos_pop WHERE pop=$1)
            ON CONFLICT(pop) DO UPDATE SET revisao=ngs.planos_pop.revisao+1,
                documento=excluded.documento,atualizado=clock_timestamp()
            WHERE ngs.planos_pop.revisao=$2
            """);
        cmd.Parameters.AddWithValue(p.Pop);
        cmd.Parameters.AddWithValue(p.Revisao);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,json);
        if(await cmd.ExecuteNonQueryAsync(ct)!=1)throw new InvalidOperationException("Revisão alterada.");
    }

    internal static async Task<object> HistoricoAsync(NpgsqlDataSource fonte,string pop,CancellationToken ct)
    {
        if(!RepositorioDeSondas.Valido(pop)||pop=="local")throw new InvalidDataException();
        var lista=new List<object>();
        await using var cmd=fonte.CreateCommand("""
            SELECT revisao,publicado,documento='null'::jsonb FROM ngs.historico_planos_pop
            WHERE pop=$1 ORDER BY revisao DESC LIMIT 100
            """);
        cmd.Parameters.AddWithValue(pop);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))lista.Add(new {revisao=r.GetInt64(0),publicado=r.GetDateTime(1),local=r.GetBoolean(2)});
        return lista;
    }

    internal static async Task<PublicacaoDePlano?> RevisaoAsync(NpgsqlDataSource fonte,string pop,long revisao,CancellationToken ct)
    {
        if(!RepositorioDeSondas.Valido(pop)||pop=="local"||revisao<=0)throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            SELECT documento::text FROM ngs.historico_planos_pop WHERE pop=$1 AND revisao=$2
            """);
        cmd.Parameters.AddWithValue(pop);
        cmd.Parameters.AddWithValue(revisao);
        if(await cmd.ExecuteScalarAsync(ct) is not string json)return null;
        return new(pop,revisao,JsonSerializer.Deserialize<AjusteDistribuido>(json,PlanoDeColeta.Json));
    }

    internal static async Task RestaurarAsync(NpgsqlDataSource fonte,RestauracaoDePlano pedido,CancellationToken ct)
    {
        if(pedido.RevisaoOrigem>pedido.RevisaoAtual||pedido.RevisaoAtual<=0)throw new InvalidDataException();
        var anterior=await RevisaoAsync(fonte,pedido.Pop,pedido.RevisaoOrigem,ct)??throw new InvalidDataException("Revisão não encontrada.");
        // Restauração é uma nova revisão; o CAS impede sobrescrever uma publicação concorrente.
        await PublicarAsync(fonte,new(pedido.Pop,pedido.RevisaoAtual,anterior.Documento),ct);
    }

    internal static PlanoDeColeta Aplicar(PlanoDeColeta local,AjusteDistribuido? ajuste,IReadOnlySet<string> alvos)
    {
        if(ajuste==null)return local;
        if(ajuste.Sensores==null || ajuste.Sensores.Any(x=>x==null))throw new InvalidDataException();
        var resultado=local with {Sensores=ajuste.Sensores,Intervalo=ajuste.Intervalo,Paralelismo=ajuste.Paralelismo};
        resultado.Validar();
        foreach(var m in resultado.Sensores)
        {
            bool anterior=local.Sensores.Any(x=>x.Tipo==m.Tipo && x.Alvo==m.Alvo && x.Porta==m.Porta && x.Campo==m.Campo && x.Segredo==m.Segredo);
            if(anterior)continue;
            if(m.Segredo!="")throw new InvalidDataException("Credencial ou recurso não autorizado no plano local.");
            if(m.Tipo is "servico.composto" or "externo.push")continue;
            if(m.Tipo is ("cpu" or "memoria" or "uptime" or "linux.swap" or "windows.fila" or "windows.processos") && m.Alvo=="")continue;
            if(m.Tipo is not ("ping" or "perda" or "jitter" or "tcp" or "dns" or "certificado" or "ntp" or "ssh.banner") ||
                !alvos.Contains(m.Alvo))throw new InvalidDataException("Novo destino ou tipo não autorizado no plano local.");
        }
        return resultado with {DescobrirLocal=false,Equipamentos=null};
    }
}
