using System.Text.RegularExpressions;
using System.Text.Json.Serialization;
using Netgatewaysaver.PostgreSql;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal sealed record PedidoLimitesSensor(string Pop,string Sensor,long Revisao,[property: JsonRequired] double? Min,[property: JsonRequired] double? Max,bool ValidarSomente=false);
internal sealed record AlteracaoLimitesSensor(string Sensor,[property: JsonRequired] double? Min,[property: JsonRequired] double? Max);
internal sealed record PedidoLoteLimites(string Pop,long Revisao,AlteracaoLimitesSensor[] Alteracoes,bool ValidarSomente=false);
internal sealed record LoteAdministrativo(string Pop,long Revisao,SensorAdministrativo[] Sensores,bool Publicado=false);
internal sealed record SensorAdministrativo(string Pop,string Id,string Tipo,string Unidade,long Revisao,double? Min,double? Max,bool Publicado=false);

internal static class AdministracaoDeSensor
{
    private static void Autorizar(ApiDeOperacao.Chave chave,string pop,string sensor)
    {
        if(chave.Perfil!="administracao"||chave.Pop!=null&&chave.Pop!=pop||chave.Sensor!=null&&chave.Sensor!=sensor)
            throw new UnauthorizedAccessException();
        if(!RepositorioDeSondas.Valido(pop)||pop=="local"||sensor==null||!Regex.IsMatch(sensor,@"\A[A-Za-z0-9._-]{1,96}\z"))
            throw new InvalidDataException();
    }

    private static SensorAdministrativo Resumo(string pop,long revisao,Medicao s,bool publicado=false)=>
        new(pop,s.Id,s.Tipo,s.Unidade,revisao,s.Min,s.Max,publicado);

    internal static async Task<SensorAdministrativo?> LerAsync(NpgsqlDataSource fonte,ApiDeOperacao.Chave chave,string pop,string sensor,CancellationToken ct)
    {
        Autorizar(chave,pop,sensor);
        var atual=await PlanosDistribuidos.LerAsync(fonte,pop,ct);
        var s=atual.Documento?.Sensores.SingleOrDefault(x=>x.Id==sensor);
        return s==null?null:Resumo(pop,atual.Revisao,s);
    }

    internal static async Task<LoteAdministrativo> ListarAsync(NpgsqlDataSource fonte,ApiDeOperacao.Chave chave,string pop,CancellationToken ct)
    {
        if(chave.Perfil!="administracao"||chave.Pop!=null&&chave.Pop!=pop)throw new UnauthorizedAccessException();
        if(!RepositorioDeSondas.Valido(pop)||pop=="local")throw new InvalidDataException();
        var atual=await PlanosDistribuidos.LerAsync(fonte,pop,ct);
        var sensores=(atual.Documento?.Sensores??[]).Where(s=>chave.Sensor==null||chave.Sensor==s.Id)
            .Select(s=>Resumo(pop,atual.Revisao,s)).ToArray();
        return new(pop,atual.Revisao,sensores);
    }

    internal static async Task<LoteAdministrativo> EditarLoteAsync(NpgsqlDataSource fonte,ApiDeOperacao.Chave chave,PedidoLoteLimites p,
        Func<string,Task> auditar,CancellationToken ct)
    {
        if(chave.Perfil!="administracao"||chave.Pop!=null&&chave.Pop!=p.Pop)throw new UnauthorizedAccessException();
        if(p.Alteracoes is not {Length:>=1 and <=64}||p.Alteracoes.Any(a=>a==null)||
            p.Alteracoes.Select(a=>a.Sensor).Distinct(StringComparer.Ordinal).Count()!=p.Alteracoes.Length||
            p.Revisao<=0||p.Revisao>=long.MaxValue-1)throw new InvalidDataException("Lote inválido.");
        foreach(var a in p.Alteracoes)
        {
            Autorizar(chave,p.Pop,a.Sensor);
            if(a.Min is double min&&!double.IsFinite(min)||a.Max is double max&&!double.IsFinite(max)||a.Min>a.Max)
                throw new InvalidDataException("Limites inválidos.");
        }
        var atual=await PlanosDistribuidos.LerAsync(fonte,p.Pop,ct);
        if(atual.Revisao!=p.Revisao)throw new InvalidOperationException("Revisão alterada.");
        var existentes=atual.Documento?.Sensores.ToDictionary(s=>s.Id,StringComparer.Ordinal)??throw new InvalidDataException("Plano ausente.");
        var novos=p.Alteracoes.Select(a=>existentes.TryGetValue(a.Sensor,out var sensor)?
            sensor with {Min=a.Min,Max=a.Max}:throw new InvalidDataException("Sensor ausente.")).ToArray();
        var pedido=new EdicaoDePlano(p.Pop,p.Revisao,novos.Select(s=>new OperacaoDePlano("alterar",s.Id,s)).ToArray(),ValidarSomente:p.ValidarSomente);
        var proposta=EditorDePlanoDistribuido.Preparar(pedido,atual);
        if(!p.ValidarSomente)
        {
            foreach(var s in novos)await auditar(p.Pop+"/"+s.Id+"/limites-lote/"+p.Revisao);
            await PlanosDistribuidos.PublicarAsync(fonte,new(p.Pop,p.Revisao,proposta),ct);
        }
        long revisao=p.ValidarSomente?p.Revisao:p.Revisao+1;
        return new(p.Pop,revisao,novos.Select(s=>Resumo(p.Pop,revisao,s,!p.ValidarSomente)).ToArray(),!p.ValidarSomente);
    }

    internal static async Task<SensorAdministrativo> EditarAsync(NpgsqlDataSource fonte,ApiDeOperacao.Chave chave,PedidoLimitesSensor p,
        Func<string,Task> auditar,CancellationToken ct)
    {
        var resultado=await EditarLoteAsync(fonte,chave,new(p.Pop,p.Revisao,[new(p.Sensor,p.Min,p.Max)],p.ValidarSomente),auditar,ct);
        return resultado.Sensores.Single();
    }
}
