using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoPreditivo(Guid[] Sensores,int Dias,int HorizonteDias);
internal sealed record PontoPreditivo(DateTimeOffset Instante,double Valor);
internal sealed record ResultadoPreditivo(Guid Id,string Nome,string Unidade,int Horas,int Esperadas,
    double? VariacaoPorDia,double? R2,double? ErroValidacao,double? ErroReferencia,double? Limite,
    DateTimeOffset? CruzamentoUtc,string Situacao,PontoPreditivo[] Observados,PontoPreditivo[] Previstos);
internal static class EngenhariaPreditiva
{
    private sealed record Ajuste(double X,double Y,double B,double R2,double Escala)
    {
        internal double Normalizado(double x)=>Y+B*(x-X);
        internal double Estimar(double x)=>Normalizado(x)*Escala;
    }
    private sealed record Serie(Sonda Sensor,string Unidade,PontoPreditivo[] Pontos,bool Incompleta);
    private static readonly HashSet<string> Tipos=new(StringComparer.Ordinal)
    {
        "icmp.ping","http.response","https.response","snmp.cpu","snmp.memory","snmp.disk","snmp.temperature",
        "snmp.interface.rx","snmp.interface.tx","optical.rx","optical.tx","optical.osnr","optical.ber","optical.postber",
        "optical.temperature","optical.bias","optical.voltage","optical.q","gpon.onu.rx","gpon.onu.tx","gpon.olt.rx",
        "power.battery","power.runtime","power.current","power.voltage","ambient.humidity","snmp.numeric"
    };

    internal static async Task<object> ConsultarAsync(PedidoPreditivo p,Cadastro c,IRepositorioDeHistoricoDeSensores fonte,CancellationToken ct)
    {
        if(p.Sensores is not {Length:>=1 and <=4}||p.Sensores.Distinct().Count()!=p.Sensores.Length||
            p.Dias is not (7 or 14 or 30)||p.HorizonteDias is not (1 or 3 or 7 or 14))
            throw new InvalidDataException("Escolha de 1 a 4 sensores, janela de 7/14/30 dias e horizonte de 1/3/7/14 dias.");
        var selecionados=c.Sondas.Where(s=>p.Sensores.Contains(s.Id)&&Tipos.Contains(s.Tipo)).ToArray();
        if(selecionados.Length!=p.Sensores.Length)throw new InvalidDataException("Sensor não cadastrado ou não suportado para projeção contínua.");
        var agora=DateTimeOffset.UtcNow;
        var fim=new DateTimeOffset(agora.Year,agora.Month,agora.Day,agora.Hour,0,0,TimeSpan.Zero);
        var inicio=fim.AddDays(-p.Dias);
        var series=new List<Serie>();
        foreach(var s in selecionados)
        {
            ct.ThrowIfCancellationRequested();
            IReadOnlyList<FaixaHorariaNumerica> horas;
            bool limitado=false;
            if(fonte is RepositorioPostgreSqlDeHistoricoDeSensores pg)
                horas=await pg.ResumirHorasAsync(s.Id,inicio,fim,ct);
            else
            {
                const int limite=100000;
                var brutas=await fonte.ConsultarAsync(s.Id,inicio,fim,limite,ct);
                limitado=brutas.Count>=limite;
                var dados=brutas.Where(x=>x.SensorId==s.Id&&x.QualidadeValida&&!x.DadosSimulados&&double.IsFinite(x.Valor)&&x.ColetadoEmUtc>=inicio&&x.ColetadoEmUtc<fim)
                    .OrderBy(x=>x.Origem,StringComparer.Ordinal).DistinctBy(x=>x.ColetadoEmUtc).ToArray();
                horas=dados.GroupBy(x=>(int)(x.ColetadoEmUtc-inicio).TotalHours)
                    .Select(g=>new FaixaHorariaNumerica(inicio.AddHours(g.Key),g.LongCount(),Media(g.Select(x=>x.Valor)),
                        g.First().Unidade.ToString(),g.First().IdentificadorDoSensor,
                        g.Select(x=>(x.Unidade,x.IdentificadorDoSensor)).Distinct().Count()==1)).ToArray();
            }
            bool invalida=limitado||horas.Any(x=>!x.Homogenea||!double.IsFinite(x.Media)||x.Amostras<1||x.InicioUtc<inicio||x.InicioUtc>=fim)||
                horas.Select(x=>(x.Unidade,x.Tipo)).Distinct().Count()>1||horas.DistinctBy(x=>x.InicioUtc).Count()!=horas.Count;
            string unidade=string.IsNullOrWhiteSpace(s.UnidadeCanal)?horas.FirstOrDefault()?.Unidade??"":s.UnidadeCanal;
            series.Add(new(s,unidade,invalida?[]:horas.OrderBy(x=>x.InicioUtc).Select(x=>new PontoPreditivo(x.InicioUtc,x.Media)).ToArray(),invalida));
        }
        var resultados=series.Select(serie=>Calcular(serie,inicio,fim,p.HorizonteDias)).ToArray();
        var correlacoes=new List<object>();
        for(int i=0;i<series.Count;i++)
            for(int j=i+1;j<series.Count;j++)
            {
                var a=Variacoes(series[i].Pontos);var b=Variacoes(series[j].Pontos);
                var pares=a.Where(x=>b.ContainsKey(x.Key)).Select(x=>(X:x.Value,Y:b[x.Key])).ToArray();
                double? r=pares.Length>=48?Correlacao(pares):null;
                correlacoes.Add(new {a=series[i].Sensor.Id,b=series[j].Sensor.Id,pares=pares.Length,correlacao=r});
            }
        return new {inicio,fim,horizonteDias=p.HorizonteDias,resultados,correlacoes};
    }
    private static double Media(IEnumerable<double> valores)
    {
        var v=valores.ToArray();
        double escala=v.Max(x=>Math.Abs(x));
        return escala==0?0:v.Average(x=>x/escala)*escala;
    }
    private static Ajuste? Ajustar(PontoPreditivo[] pontos,DateTimeOffset inicio,double escala)
    {
        if(pontos.Length<48)return null;
        var obs=pontos.Select(x=>(X:(x.Instante-inicio).TotalDays,Y:x.Valor/escala)).ToArray();
        double mx=obs.Average(x=>x.X),my=obs.Average(x=>x.Y);
        double sx=obs.Sum(x=>Math.Pow(x.X-mx,2)),sy=obs.Sum(x=>Math.Pow(x.Y-my,2));
        if(sx<=0||sy<=1e-15)return null;
        double cov=obs.Sum(x=>(x.X-mx)*(x.Y-my));
        return new(mx,my,cov/sx,Math.Clamp(cov*cov/(sx*sy),0,1),escala);
    }
    private static ResultadoPreditivo Calcular(Serie serie,DateTimeOffset inicio,DateTimeOffset fim,int horizonte)
    {
        var p=serie.Pontos;int total=(int)(fim-inicio).TotalHours;
        ResultadoPreditivo Falha(string s,double? r=null,double? erro=null,double? referencia=null,double? variacao=null)=>
            new(serie.Sensor.Id,serie.Sensor.Rotulo,serie.Unidade,p.Length,total,variacao,r,erro,referencia,null,null,s,p,[]);
        if(serie.Incompleta)return Falha("Histórico limitado ou unidade/tipo inconsistente.");
        if(p.Length<total*.8||p.Length<72||p[^1].Instante<fim.AddHours(-2))return Falha("Cobertura abaixo de 80% ou série recente insuficiente.");
        int corte=Math.Max(48,(int)(total*.8));var dataCorte=inicio.AddHours(corte);
        var treino=p.Where(x=>x.Instante<dataCorte).ToArray();var teste=p.Where(x=>x.Instante>=dataCorte).ToArray();
        if(treino.Length<corte*.8||teste.Length<Math.Max(24,(total-corte)*.8))return Falha("Treino ou validação sem cobertura suficiente.");
        double escala=p.Max(x=>Math.Abs(x.Valor));if(escala==0)return Falha("Medição constante.");
        var modelo=Ajustar(treino,inicio,escala);if(modelo is null)return Falha("Variação insuficiente para tendência.");
        double erro=teste.Average(x=>Math.Abs(x.Valor/escala-modelo.Normalizado((x.Instante-inicio).TotalDays)));
        double referencia=teste.Average(x=>Math.Abs(x.Valor/escala-treino[^1].Valor/escala));
        if(!double.IsFinite(erro*escala)||!double.IsFinite(referencia*escala))return Falha("Erro fora da faixa numérica.");
        double e=erro*escala,baseErro=referencia*escala;
        if(modelo.R2<.6||erro>=referencia||referencia<=1e-10)
            return Falha("Modelo não aprovado na validação temporal.",modelo.R2,e,baseErro);
        var final=Ajustar(p,inicio,escala);
        if(final is null||final.R2<.6||Math.Sign(final.B)!=Math.Sign(modelo.B)||!double.IsFinite(final.B*escala))
            return Falha("Tendência mudou ou ajuste insuficiente.",modelo.R2,e,baseErro);
        double taxa=final.B*escala;
        int dias=Math.Min(horizonte,(int)(fim-inicio).TotalDays);
        var previsoes=Enumerable.Range(0,dias*24).Select(i=>new PontoPreditivo(fim.AddHours(i),final.Estimar((fim.AddHours(i)-inicio).TotalDays))).ToArray();
        if(previsoes.Any(x=>!double.IsFinite(x.Valor)))return Falha("Projeção fora da faixa numérica.");
        var sensor=serie.Sensor;
        double? limite=taxa>0?sensor.CriticoMax??sensor.Maximo:sensor.CriticoMin??sensor.Minimo;
        DateTimeOffset? cruzamento=null;
        string situacao="Projeção condicional das médias horárias; não é uma garantia.";
        if(limite is double l&&double.IsFinite(l))
        {
            if(taxa>0&&p[^1].Valor>=l||taxa<0&&p[^1].Valor<=l)situacao="Última média horária já atingiu o limite.";
            else
            {
                cruzamento=previsoes.FirstOrDefault(x=>taxa>0?x.Valor>=l:x.Valor<=l)?.Instante;
                if(cruzamento is null)situacao="Nenhum cruzamento projetado dentro do horizonte.";
                else situacao="Possível cruzamento do limite; validar com a operação.";
            }
        }
        else situacao="Sem limite configurado na direção da tendência.";
        return new(sensor.Id,sensor.Rotulo,serie.Unidade,p.Length,total,taxa,final.R2,e,baseErro,limite,cruzamento,situacao,p,previsoes);
    }
    private static Dictionary<DateTimeOffset,double> Variacoes(PontoPreditivo[] p)
    {
        var r=new Dictionary<DateTimeOffset,double>();if(p.Length<2)return r;
        double escala=p.Max(x=>Math.Abs(x.Valor));if(escala==0)return r;
        for(int i=1;i<p.Length;i++)if(p[i].Instante-p[i-1].Instante==TimeSpan.FromHours(1))
            r[p[i].Instante]=p[i].Valor/escala-p[i-1].Valor/escala;
        return r;
    }
    private static double? Correlacao((double X,double Y)[] p)
    {
        double mx=p.Average(x=>x.X),my=p.Average(x=>x.Y);
        double sx=p.Sum(x=>Math.Pow(x.X-mx,2)),sy=p.Sum(x=>Math.Pow(x.Y-my,2));
        if(sx<=1e-15||sy<=1e-15)return null;
        double cov=p.Sum(x=>(x.X-mx)*(x.Y-my));
        return Math.Clamp(cov/Math.Sqrt(sx*sy),-1,1);
    }
}
