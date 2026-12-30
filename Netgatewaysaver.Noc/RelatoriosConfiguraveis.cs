using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;
using System.Text.RegularExpressions;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoDeRelatorio(Guid[] Sensores,DateTimeOffset DesdeUtc,DateTimeOffset AteUtc,int Faixas=24,bool Prever=false,string Sazonalidade="");
internal sealed record FaixaDeRelatorio(DateTimeOffset InicioUtc,DateTimeOffset FimUtc,int Amostras,double? Media);
internal sealed record TendenciaDeRelatorio(double VariacaoPorDia,double R2,double? Limite,DateTimeOffset? PrevisaoUtc,string Situacao);
internal sealed record LinhaDeRelatorio(string Sensor,string Nome,string Unidade,int Amostras,bool Limitado,
    DateTimeOffset? PrimeiraUtc,DateTimeOffset? UltimaUtc,double? Minimo,double? Maximo,double? Media,double? P95,double? Ultimo,
    double FaixasComDadosPercentual,FaixaDeRelatorio[] Faixas,TendenciaDeRelatorio? Tendencia,ResultadoSazonal? Sazonal=null);
internal sealed record RelatorioConfiguravel(DateTimeOffset DesdeUtc,DateTimeOffset AteUtc,DateTimeOffset GeradoUtc,LinhaDeRelatorio[] Sensores);

internal sealed record PedidoDeRelatorioPop(string Pop,string[] Sensores,DateTimeOffset DesdeUtc,DateTimeOffset AteUtc,int Faixas=24,bool Prever=false,string Sazonalidade="");
internal sealed record ValorDeRelatorio(DateTimeOffset Instante,double Valor);
internal static class RelatoriosConfiguraveis
{
    private const int Limite=10000;
    private static readonly SemaphoreSlim consultas=new(2);
    internal static async Task<RelatorioConfiguravel> GerarAsync(PedidoDeRelatorio p,Cadastro mapa,IRepositorioDeHistoricoDeSensores fonte,CancellationToken ct)
    {
        if(p.Sazonalidade is not ("" or "diaria" or "semanal") || p.Sazonalidade!="" && p.Sensores is not {Length:>=1 and <=4})
            throw new InvalidDataException("Sazonalidade: escolha diária/semanal e até 4 sensores.");
        var inicio=p.DesdeUtc.ToUniversalTime();
        var fim=p.AteUtc.ToUniversalTime();
        if(p.Sensores is not {Length:>=1 and <=12} || p.Sensores.Distinct().Count()!=p.Sensores.Length ||
            fim> DateTimeOffset.UtcNow.AddMinutes(1) || inicio>=fim || fim-inicio<TimeSpan.FromHours(1) ||
            fim-inicio>TimeSpan.FromDays(31) || p.Faixas is not (12 or 24 or 48 or 96))
            throw new InvalidDataException("Relatório: 1 a 12 sensores, janela de 1 h a 31 dias e 12/24/48/96 faixas.");
        var cadastrados=mapa.Sondas.ToDictionary(x=>x.Id);
        if(p.Sensores.Any(id=>!cadastrados.ContainsKey(id)))throw new InvalidDataException("Sensor não cadastrado.");
        if(!await consultas.WaitAsync(0,ct))throw new InvalidDataException("Aguarde a geração de relatórios.");
        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(40));
        try
        {
            var linhas=new List<LinhaDeRelatorio>();
            foreach(var id in p.Sensores)
            {
                var s=cadastrados[id];
                var brutas=await fonte.ConsultarAsync(id,inicio,fim,Limite,prazo.Token);
                bool limitado=brutas.Count>=Limite;
                var dados=brutas.Where(a=>a.SensorId==id && a.QualidadeValida && !a.DadosSimulados && double.IsFinite(a.Valor) &&
                    a.ColetadoEmUtc>=inicio && a.ColetadoEmUtc<=fim)
                    .OrderBy(a=>a.ColetadoEmUtc).ThenBy(a=>a.Origem,StringComparer.Ordinal).GroupBy(a=>a.ColetadoEmUtc)
                    .Select(g=>g.First()).ToArray();
                if(dados.Select(a=>a.Unidade).Distinct().Count()>1)throw new InvalidDataException("Unidades incompatíveis dentro da série.");
                string unidade=s.UnidadeCanal!=""?s.UnidadeCanal:dados.Length>0?dados[0].Unidade.ToString():"";
                var serie=dados.Select(a=>new ValorDeRelatorio(a.ColetadoEmUtc,a.Valor)).ToArray();
                var linha=Calcular(s.Id.ToString(),s.Rotulo,unidade,s.CriticoMin??s.Minimo,s.CriticoMax??s.Maximo,
                    p.Faixas,p.Prever,inicio,fim,serie,limitado);
                if(p.Sazonalidade!="")
                {
                    var (de,ate)=PrevisaoSazonal.Alinhar(inicio,fim);
                    IReadOnlyList<FaixaHorariaNumerica> horas=[];
                    if(ate>de)
                    {
                        if(fonte is RepositorioPostgreSqlDeHistoricoDeSensores pg)
                            horas=await pg.ResumirHorasAsync(id,de,ate,prazo.Token);
                        else if(!limitado)
                            horas=AgregarHoras(serie,de,ate,unidade);
                    }
                    linha=linha with {Sazonal=PrevisaoSazonal.Calcular(p.Sazonalidade,de,ate,horas,s.CriticoMin??s.Minimo,s.CriticoMax??s.Maximo,linha.Ultimo)};
                }
                linhas.Add(linha);
            }
            return new(inicio,fim,DateTimeOffset.UtcNow,linhas.ToArray());
        }
        finally{consultas.Release();}
    }

    internal static async Task<RelatorioConfiguravel> GerarPopAsync(PedidoDeRelatorioPop p,RepositorioDeSondas banco,CancellationToken ct)
    {
        if(p.Sazonalidade is not ("" or "diaria" or "semanal") || p.Sazonalidade!="" && p.Sensores is not {Length:>=1 and <=4})
            throw new InvalidDataException("Sazonalidade: escolha diária/semanal e até 4 sensores.");
        var inicio=p.DesdeUtc.ToUniversalTime();
        var fim=p.AteUtc.ToUniversalTime();
        if(!RepositorioDeSondas.Valido(p.Pop) || p.Sensores is not {Length:>=1 and <=8} ||
            p.Sensores.Any(id=>id==null||!Regex.IsMatch(id,@"\A[a-zA-Z0-9._-]{1,96}\z")) ||
            p.Sensores.Distinct(StringComparer.Ordinal).Count()!=p.Sensores.Length ||
            fim>DateTimeOffset.UtcNow.AddMinutes(1) || inicio>=fim || fim-inicio<TimeSpan.FromHours(1) ||
            fim-inicio>TimeSpan.FromDays(31) || p.Faixas is not (12 or 24 or 48 or 96))
            throw new InvalidDataException("Relatório distribuído inválido (até 8 sensores de um POP).");
        if(!await consultas.WaitAsync(0,ct))throw new InvalidDataException("Aguarde a geração de relatórios.");
        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(40));
        try
        {
            var linhas=new List<LinhaDeRelatorio>();
            foreach(string id in p.Sensores)
            {
                var brutas=await banco.SerieNumericaAsync(p.Pop,id,inicio,fim,Limite,prazo.Token);
                bool limitado=brutas.Count>=Limite;
                var dados=brutas.Where(a=>a.Leitura.Valor is {} v && double.IsFinite(v) &&
                    a.Leitura.Estado is ("OK" or "Aviso" or "Crítico")).OrderBy(a=>a.Instante)
                    .GroupBy(a=>a.Instante).Select(g=>g.First()).ToArray();
                if(dados.Select(a=>(a.Leitura.Tipo,a.Leitura.Unidade)).Distinct().Count()>1)
                    throw new InvalidDataException("Tipo ou unidade mudou dentro da série distribuída.");
                double? max=dados.LastOrDefault()?.Leitura.Maximo;
                var linha=Calcular(id,p.Pop+" / "+id,dados.LastOrDefault()?.Leitura.Unidade??"",null,max,
                    p.Faixas,p.Prever,inicio,fim,dados.Select(a=>new ValorDeRelatorio(a.Instante,a.Leitura.Valor!.Value)).ToArray(),limitado);
                if(p.Sazonalidade!="")
                {
                    var (de,ate)=PrevisaoSazonal.Alinhar(inicio,fim);
                    IReadOnlyList<FaixaHorariaNumerica> horas=ate>de?await banco.ResumirHorasAsync(p.Pop,id,de,ate,prazo.Token):[];
                    linha=linha with {Sazonal=PrevisaoSazonal.Calcular(p.Sazonalidade,de,ate,horas,null,max,linha.Ultimo)};
                }
                linhas.Add(linha);
            }
            return new(inicio,fim,DateTimeOffset.UtcNow,linhas.ToArray());
        }
        finally{consultas.Release();}
    }

    private static FaixaHorariaNumerica[] AgregarHoras(ValorDeRelatorio[] serie,DateTimeOffset inicio,DateTimeOffset fim,string unidade)=>
        serie.Where(x=>x.Instante>=inicio&&x.Instante<fim).GroupBy(x=>(int)(x.Instante-inicio).TotalHours).OrderBy(g=>g.Key)
            .Select(g=>new FaixaHorariaNumerica(inicio.AddHours(g.Key),g.LongCount(),Media(g.Select(x=>x.Valor)),unidade,"",true)).ToArray();

    private static double Media(IEnumerable<double> valores)
    {
        var v=valores.ToArray();
        double escala=v.Select(Math.Abs).DefaultIfEmpty().Max();
        return escala==0?0:v.Average(x=>x/escala)*escala;
    }
    internal static LinhaDeRelatorio Calcular(string sensor,string nome,string unidade,double? minimoLimite,double? maximoLimite,int nFaixas,bool prever,DateTimeOffset inicio,DateTimeOffset fim,ValorDeRelatorio[] dados,bool limitado)
    {
        var total=(fim-inicio).Ticks;
        var faixas=Enumerable.Range(0,nFaixas).Select(_=>new List<double>()).ToArray();
        foreach(var a in dados)
        {
            int i=(int)Math.Min(nFaixas-1,(a.Instante-inicio).Ticks/(double)total*nFaixas);
            faixas[i].Add(a.Valor);
        }
        var pontos=faixas.Select((f,i)=>new FaixaDeRelatorio(inicio.AddTicks(total*i/nFaixas),inicio.AddTicks(total*(i+1)/nFaixas),
            f.Count,f.Count==0?null:Media(f))).ToArray();
        double cobertura=100d*pontos.Count(x=>x.Amostras>0)/nFaixas;
        if(dados.Length==0)return new(sensor,nome,unidade,0,limitado,null,null,null,null,null,null,null,0,pontos,null);
        var ordenados=dados.Select(x=>x.Valor).Order().ToArray();
        double pos=(ordenados.Length-1)*.95;
        int a0=(int)pos,a1=(int)Math.Ceiling(pos);
        double frac=pos-a0,p95=ordenados[a0]*(1-frac)+ordenados[a1]*frac;
        var tendencia=prever && !limitado?Projetar(minimoLimite,maximoLimite,inicio,fim,pontos,cobertura,dados[^1].Valor):null;
        return new(sensor,nome,unidade,dados.Length,limitado,dados[0].Instante,dados[^1].Instante,
            ordenados[0],ordenados[^1],Media(ordenados),p95,dados[^1].Valor,cobertura,pontos,tendencia);
    }

    private static TendenciaDeRelatorio? Projetar(double? minimoLimite,double? maximoLimite,DateTimeOffset inicio,DateTimeOffset fim,FaixaDeRelatorio[] pontos,double cobertura,double ultimo)
    {
        var obs=pontos.Where(x=>x.Media.HasValue).Select(x=>
            (X:((x.InicioUtc-inicio).TotalDays+(x.FimUtc-inicio).TotalDays)/2,Y:x.Media!.Value)).ToArray();
        if(obs.Length<6 || cobertura<70 || obs[^1].X-obs[0].X<(fim-inicio).TotalDays*.6 ||
            obs[^1].X<(fim-inicio).TotalDays*.8)return null;
        double escala=obs.Max(x=>Math.Abs(x.Y));
        if(escala==0)return new(0,0,null,null,"Série constante.");
        double mx=obs.Average(x=>x.X),my=obs.Average(x=>x.Y/escala);
        double sx=obs.Sum(x=>Math.Pow(x.X-mx,2)),sy=obs.Sum(x=>Math.Pow(x.Y/escala-my,2));
        if(sx<=0 || sy<=1e-15)return new(0,0,null,null,"Variação insuficiente.");
        double cov=obs.Sum(x=>(x.X-mx)*(x.Y/escala-my));
        double inclinacao=cov/sx,r2=Math.Clamp(cov*cov/(sx*sy),0,1);
        double taxa=inclinacao*escala;
        if(!double.IsFinite(taxa))return null;
        double? limite=taxa>0?maximoLimite:taxa<0?minimoLimite:null;
        if(limite==null || !double.IsFinite(limite.Value) || r2<.6 || inclinacao==0)
            return new(taxa,r2,limite,null,"Sem limite direcional ou ajuste suficiente.");
        if(taxa>0&&ultimo>=limite || taxa<0&&ultimo<=limite)
            return new(taxa,r2,limite,null,"Limite já observado na última leitura.");
        double dias=(limite.Value/escala-my)/inclinacao+mx-(fim-inicio).TotalDays;
        double horizonte=Math.Min(90,(fim-inicio).TotalDays*3);
        if(!double.IsFinite(dias)||dias<=0||dias>horizonte)
            return new(taxa,r2,limite,null,"Cruzamento fora do horizonte confiável.");
        return new(taxa,r2,limite,fim.AddDays(dias),"Projeção linear condicionada à manutenção da tendência.");
    }
}
