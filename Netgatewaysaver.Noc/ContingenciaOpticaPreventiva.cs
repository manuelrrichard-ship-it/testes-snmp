using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoOpticoPreventivo(Guid Canal,Guid? Roteador,string? Rede,string? Prefixo,double? DemandaMbps);
internal sealed record EvidenciaOpticaPreventiva(Guid Sensor,string Nome,string Tipo,string Unidade,double? Valor,double? Limite,string? Direcao,int Amostras,DateTimeOffset? Instante,string Situacao);
internal sealed record RiscoOpticoPreventivo(Guid Canal,string Nome,string Circuito,string Situacao,EvidenciaOpticaPreventiva[] Evidencias,Guid[] Recursos,Guid[] EnlacesMpls,DateTimeOffset Instante);
internal static class ContingenciaOpticaPreventiva
{
    private static readonly HashSet<string> Tipos=new(StringComparer.Ordinal){"optical.rx","optical.tx","optical.osnr","optical.ber","optical.postber","optical.q"};
    internal static async Task<RiscoOpticoPreventivo> AvaliarAsync(Cadastro mapa,CanalOpticoNoc canal,
        IReadOnlyDictionary<Guid,EstadoAtualDeSensor> leituras,IReadOnlyDictionary<Guid,PoliticaEfetiva> regras,IRepositorioDeHistoricoDeSensores historico,DateTimeOffset agora,CancellationToken ct)
    {
        var sensores=mapa.Sondas.Where(s=>canal.Sensores.Contains(s.Id)&&s.Alvo==canal.Alvo&&Tipos.Contains(s.Tipo)).ToArray();
        List<EvidenciaOpticaPreventiva> evidencias=[];
        foreach(var s in sensores)
        {
            ct.ThrowIfCancellationRequested();
            var l=leituras.GetValueOrDefault(s.Id);
            var regra=regras.GetValueOrDefault(s.Id);
            var unidade=CatalogoDeSensores.Obter(s.Tipo)?.Unidade;
            double? minimo=new[]{s.Minimo,s.CriticoMin}.Where(x=>x is double v&&double.IsFinite(v)).DefaultIfEmpty(null).Max();
            double? maximo=new[]{s.Maximo,s.CriticoMax}.Where(x=>x is double v&&double.IsFinite(v)).DefaultIfEmpty(null).Min();
            EvidenciaOpticaPreventiva Linha(string situacao,double? lim=null,string? direcao=null,int n=0)=>new(s.Id,s.Rotulo,s.Tipo,unidade?.ToString()??"",l?.ValorAtual,lim,direcao,n,l?.UltimaColetaUtc,situacao);
            if(regra==null||regra.Pausado||regra.Dependente||l is not {DadosSimulados:false,ValorAtual:double valor,UltimaColetaUtc:DateTimeOffset instante}||
                !double.IsFinite(valor)||instante>agora||instante<agora.AddSeconds(-Math.Max(30,2*regra.Intervalo))||
                l.Estado is not (EstadoDeSensor.Saudavel or EstadoDeSensor.Aviso or EstadoDeSensor.Critico)||unidade==null)
            {evidencias.Add(Linha("Sem amostra atual confiável"));continue;}
            if(minimo==null&&maximo==null||minimo!=null&&maximo!=null&&minimo>=maximo)
            {evidencias.Add(Linha("Limites ausentes ou incoerentes"));continue;}
            bool abaixo=minimo is double min&&valor<min,acima=maximo is double max&&valor>max;
            if(!abaixo&&!acima){evidencias.Add(Linha("Dentro dos limites configurados"));continue;}
            double limite=(abaixo?minimo:maximo)!.Value;string direcao=abaixo?"Abaixo":"Acima";
            if(l.Estado is not (EstadoDeSensor.Aviso or EstadoDeSensor.Critico)){evidencias.Add(Linha("Estado atual não confirma alerta",limite,direcao));continue;}
            var janela=TimeSpan.FromSeconds(Math.Clamp(6L*regra.Intervalo,60,21600));
            var dados=await historico.ConsultarAsync(s.Id,agora-janela,agora,64,ct);
            var recentes=dados.Where(x=>x.SensorId==s.Id&&x.IdentificadorDoSensor==s.Tipo&&!x.DadosSimulados&&x.QualidadeValida&&x.Unidade==unidade&&
                double.IsFinite(x.Valor)&&x.ColetadoEmUtc>=agora-janela&&x.ColetadoEmUtc<=agora).OrderByDescending(x=>x.ColetadoEmUtc).DistinctBy(x=>x.ColetadoEmUtc).Take(3).ToArray();
            int consecutivas=0;
            DateTimeOffset anterior=agora;
            foreach(var amostra in recentes)
            {
                if(anterior-amostra.ColetadoEmUtc>TimeSpan.FromSeconds(Math.Max(30,2*regra.Intervalo))||!(abaixo?amostra.Valor<limite:amostra.Valor>limite))break;
                consecutivas++;anterior=amostra.ColetadoEmUtc;
            }
            bool atualConfirmada=recentes.Length>0&&Math.Abs((recentes[0].ColetadoEmUtc-instante).TotalSeconds)<=Math.Max(5,regra.Intervalo);
            evidencias.Add(Linha(consecutivas>=3&&atualConfirmada?"Degradação persistente":"Violação ainda não confirmada no histórico",limite,direcao,consecutivas));
        }
        var recursos=mapa.Enlaces.Where(e=>e.Engenharia!=null&&!string.IsNullOrWhiteSpace(canal.Circuito)&&
            (e.A==canal.Alvo||e.B==canal.Alvo)&&string.Equals(e.Circuito.Trim(),canal.Circuito.Trim(),StringComparison.OrdinalIgnoreCase)&&
            e.Camada is "DWDM" or "L1").Select(e=>e.Id).ToHashSet();
        var porId=mapa.Enlaces.Where(e=>e.Engenharia!=null).ToDictionary(e=>e.Id);
        bool Vinculado(Enlace e)
        {
            HashSet<Guid> vistos=[];
            while(vistos.Add(e.Id)&&vistos.Count<=16)
            {
                if(recursos.Contains(e.Id))return true;
                if(e.Engenharia!.Suporte is not Guid id||!porId.TryGetValue(id,out var pai))return false;
                e=pai;
            }
            return false;
        }
        var afetados=mapa.Enlaces.Where(e=>e.Camada=="MPLS"&&e.Engenharia!=null&&Vinculado(e)).Select(e=>e.Id).ToArray();
        string situacao=evidencias.Any(x=>x.Situacao=="Degradação persistente")?"Degradação persistente detectada":
            evidencias.Any(x=>x.Situacao=="Violação ainda não confirmada no histórico")?"Acompanhar violação":
            evidencias.Count==0||evidencias.All(x=>x.Situacao!="Dentro dos limites configurados")?"Evidência insuficiente":"Nenhuma degradação persistente demonstrada";
        return new(canal.Id,canal.Nome,canal.Circuito,situacao,evidencias.ToArray(),recursos.ToArray(),afetados,agora);
    }
}
