using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;

namespace Netgatewaysaver.Sonda;

internal sealed class GatilhosDePop(int intervalo)
{
    private sealed class Janela(PoliticaDePop regra,string unidade)
    {
        public PoliticaDePop Regra=>regra;
        public string Unidade=>unidade;
        public Queue<(DateTimeOffset Em,double Valor)> Pontos {get;}=new();
        public DateTimeOffset Ultimo;
        public double Anterior;
        public double Soma;
    }
    private readonly Dictionary<string,Janela> series=new();
    internal LeituraDePop Processar(LeituraDePop item,PoliticaDePop? p,DateTimeOffset agora)
    {
        if(p==null || p.EmManutencao(agora) || item.Estado is not ("OK" or "Crítico") ||
           item.Valor is not double v || (p.SomaMaxima==null && p.VariacaoMaxima==null))
        {
            series.Remove(item.Id);
            return item;
        }
        if(!series.TryGetValue(item.Id,out var j) || j.Regra!=p || j.Unidade!=item.Unidade ||
            agora<=j.Ultimo || (agora-j.Ultimo).TotalSeconds>intervalo*2.5)
            series[item.Id]=j=new Janela(p,item.Unidade);
        double? delta=j.Ultimo==default?null:Math.Abs(v-j.Anterior);
        j.Anterior=v;
        j.Ultimo=agora;
        var corte=agora.AddSeconds(-p.JanelaSegundos);
        while(j.Pontos.TryPeek(out var ponto) && ponto.Em<=corte) j.Soma-=j.Pontos.Dequeue().Valor;
        if(j.Pontos.Count==0)j.Soma=0;
        if(p.SomaMaxima!=null)
        {
            j.Pontos.Enqueue((agora,v));
            j.Soma+=v;
        }
        if(item.Estado!="OK") return item;
        if(j.Soma>p.SomaMaxima) return item with {Estado="Crítico",Causa=$"Soma de {j.Soma:G6} em até {p.JanelaSegundos} s"};
        if(delta>p.VariacaoMaxima) return item with {Estado="Crítico",Causa=$"Variação absoluta de {delta:G6}"};
        return item;
    }
}
