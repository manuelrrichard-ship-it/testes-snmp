using Netgatewaysaver.PostgreSql;

namespace Netgatewaysaver.Noc;

internal sealed record HoraPrevista(DateTimeOffset InicioUtc,double MediaPrevista);
internal sealed record ResultadoSazonal(string Periodicidade,int HorasObservadas,int HorasEsperadas,
    double? ErroValidacao,double? ErroReferencia,double? TendenciaPorDia,DateTimeOffset? CruzamentoUtc,
    double? Limite,HoraPrevista[] Horas,string Situacao);

internal static class PrevisaoSazonal
{
    private sealed record Modelo(double[] Nivel,double Inclinacao)
    {
        internal double Estimar(int hora)=>Nivel[hora%Nivel.Length]+Inclinacao*hora;
    }

    internal static (DateTimeOffset Inicio,DateTimeOffset Fim) Alinhar(DateTimeOffset inicio,DateTimeOffset fim)
    {
        static DateTimeOffset Piso(DateTimeOffset d)=>new(d.Year,d.Month,d.Day,d.Hour,0,0,TimeSpan.Zero);
        var a=Piso(inicio);var b=Piso(fim);
        if(a<inicio)a=a.AddHours(1);
        return (a,b);
    }

    private static Modelo? Ajustar((int Hora,double Valor)[] dados,int periodo)
    {
        var fases=dados.GroupBy(x=>x.Hora%periodo).ToDictionary(g=>g.Key,g=>g.ToArray());
        if(fases.Count!=periodo || fases.Values.Any(g=>g.Length<2))return null;
        double cov=0,varx=0;
        foreach(var g in fases.Values)
        {
            double mx=g.Average(x=>x.Hora),my=g.Average(x=>x.Valor);
            cov+=g.Sum(x=>(x.Hora-mx)*(x.Valor-my));
            varx+=g.Sum(x=>Math.Pow(x.Hora-mx,2));
        }
        if(varx<=0)return null;
        double b=cov/varx;
        var a=Enumerable.Range(0,periodo).Select(i=>fases[i].Average(x=>x.Valor-b*x.Hora)).ToArray();
        return double.IsFinite(b)&&a.All(double.IsFinite)?new(a,b):null;
    }

    internal static ResultadoSazonal Calcular(string modo,DateTimeOffset inicio,DateTimeOffset fim,IReadOnlyList<FaixaHorariaNumerica> horas,
        double? minimo,double? maximo,double? ultimo)
    {
        int periodo=modo=="diaria"?24:modo=="semanal"?168:throw new InvalidDataException();
        int total=(int)Math.Max(0,(fim-inicio).TotalHours);
        ResultadoSazonal Falha(string s,double? erro=null,double? referencia=null)=>new(modo,horas.Count,total,erro,referencia,null,null,null,[],s);
        if(total<4*periodo)return Falha("Histórico inferior a quatro ciclos completos.");
        if(horas.Any(x=>!x.Homogenea || !double.IsFinite(x.Media) || x.InicioUtc<inicio || x.InicioUtc>=fim || x.Amostras<1) ||
            horas.Select(x=>(x.Unidade,x.Tipo)).Distinct().Count()>1)return Falha("Tipo ou unidade mudou; não é seguro projetar.");
        if(horas.Count<total*.85)return Falha("Cobertura horária inferior a 85%.");
        double escala=horas.Max(x=>Math.Abs(x.Media));if(escala==0)escala=1;
        var dados=horas.OrderBy(x=>x.InicioUtc).Select(x=>(Hora:(int)(x.InicioUtc-inicio).TotalHours,Valor:x.Media/escala)).ToArray();
        if(dados.Select(x=>x.Hora).Distinct().Count()!=dados.Length)return Falha("Horas repetidas.");
        int corte=total-periodo;
        var treino=dados.Where(x=>x.Hora<corte).ToArray();
        var teste=dados.Where(x=>x.Hora>=corte).ToArray();
        if(treino.Length<corte*.85 || teste.Length<periodo*.85)return Falha("Treino ou validação sem cobertura suficiente.");
        var ajuste=Ajustar(treino,periodo);
        if(ajuste==null)return Falha("Fases da sazonalidade sem repetição suficiente no treino.");
        var referencia=treino.GroupBy(x=>x.Hora%periodo).ToDictionary(g=>g.Key,g=>g.Last().Valor);
        double erro=teste.Average(x=>Math.Abs(x.Valor-ajuste.Estimar(x.Hora)));
        double baseErro=teste.Average(x=>Math.Abs(x.Valor-referencia[x.Hora%periodo]));
        double erroReal=erro*escala,baseReal=baseErro*escala;
        if(!double.IsFinite(erroReal)||!double.IsFinite(baseReal))return Falha("Erro de validação não finito.");
        if(erro>baseErro*1.05+1e-10)return Falha("Modelo não aprovado: erro acima da referência sazonal.",erroReal,baseReal);
        var final=Ajustar(dados,periodo);
        if(final==null)return Falha("Não foi possível reajustar o modelo.",erroReal,baseReal);
        double taxa=24*final.Inclinacao*escala;
        if(!double.IsFinite(taxa))return Falha("Tendência não finita.",erroReal,baseReal);
        var previstas=Enumerable.Range(0,periodo).Select(i=>new HoraPrevista(fim.AddHours(i),final.Estimar(total+i)*escala)).ToArray();
        if(previstas.Any(x=>!double.IsFinite(x.MediaPrevista)))return Falha("Projeção não finita.",erroReal,baseReal);
        DateTimeOffset? cruzamento=null;
        double? limite=null;
        string situacao="Projeção de médias horárias condicionada ao padrão observado; não é SLA.";
        if(minimo.HasValue && ultimo<minimo || maximo.HasValue && ultimo>maximo)
            situacao="Última leitura já fora dos limites; confira o incidente atual.";
        else
        {
            foreach(var x in previstas)
            {
                if(minimo.HasValue && x.MediaPrevista<minimo){cruzamento=x.InicioUtc;limite=minimo;break;}
                if(maximo.HasValue && x.MediaPrevista>maximo){cruzamento=x.InicioUtc;limite=maximo;break;}
            }
        }
        return new(modo,horas.Count,total,erroReal,baseReal,taxa,cruzamento,limite,previstas,situacao);
    }
}
