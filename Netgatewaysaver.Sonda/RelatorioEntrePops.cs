using System.Text.RegularExpressions;
using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal sealed record FonteDeFormula(string Alias,string Pop,string Sensor,string Unidade,string Agregacao);
internal sealed record ColunaDeFormula(string Nome,string Expressao,string Unidade);
internal sealed record PedidoEntrePops(string Titulo,string Modo,FonteDeFormula[] Fontes,ColunaDeFormula[] Colunas,
    DateOnly? De=null,DateOnly? Ate=null,int DesvioSegundos=120,string? Notas=null,LayoutDeRelatorio? Layout=null);
internal sealed record CelulaDeFormula(string Nome,string Unidade,double? Valor,string? Motivo);
internal sealed record LinhaEntrePops(string Periodo,CelulaDeFormula[] Celulas);
internal sealed record ResultadoEntrePops(string Titulo,string Modo,DateTimeOffset GeradoEmUtc,string? Notas,LinhaEntrePops[] Linhas,LayoutDeRelatorio? Layout=null);
internal static class RelatorioEntrePops
{
    private sealed record Amostra(double Valor,bool Ok,DateTimeOffset? Instante=null);
    private static bool Id(string? s)=>s!=null&&Regex.IsMatch(s,@"\A[A-Za-z0-9_.-]{1,96}\z");
    private static bool Texto(string? s,int n,bool vazio=false)=>s!=null&&s.Length<=n&&(vazio||!string.IsNullOrWhiteSpace(s))&&!s.Any(char.IsControl);
    internal static void Validar(PedidoEntrePops p,ApiDeOperacao.Chave chave)
    {
        if(!Texto(p.Titulo,128)||p.Notas!=null&&!Texto(p.Notas,1000,true)||p.Modo is not ("atual" or "diario")||
            p.Fontes is not {Length:>=1 and <=16}||p.Colunas is not {Length:>=1 and <=24}||p.DesvioSegundos is <1 or >900||
            p.Fontes.Any(x=>x==null||!Id(x.Alias)||!Id(x.Sensor)||!RepositorioDeSondas.Valido(x.Pop)||
                !Texto(x.Unidade,128,true)||x.Agregacao is not ("media" or "minimo" or "maximo" or "disponibilidade"))||
            p.Fontes.DistinctBy(x=>x.Alias).Count()!=p.Fontes.Length||
            p.Colunas.Any(x=>x==null||!Texto(x.Nome,128)||!Texto(x.Unidade,128,true))||
            p.Colunas.DistinctBy(x=>x.Nome).Count()!=p.Colunas.Length)throw new InvalidDataException("Confira fontes e colunas.");
        p.Layout?.Validar(p.Colunas.Select(c=>c.Nome));
        if(p.Fontes.Any(x=>chave.Pop!=null&&chave.Pop!=x.Pop||chave.Sensor!=null&&chave.Sensor!=x.Sensor))
            throw new UnauthorizedAccessException();
        var aliases=p.Fontes.ToDictionary(x=>x.Alias,StringComparer.Ordinal);
        var formulas=p.Colunas.Select(c=>(Coluna:c,Formula:FormulaDeSensor.Analisar(c.Expressao))).ToArray();
        if(formulas.Any(f=>f.Formula.Referencias.Count==0||f.Formula.Referencias.Any(a=>!aliases.ContainsKey(a))))
            throw new InvalidDataException("Cada coluna precisa referenciar uma fonte cadastrada.");
        if(p.Modo=="atual"&&(p.De!=null||p.Ate!=null))throw new InvalidDataException();
        if(p.Modo=="diario")
        {
            if(p.De is not {} de||p.Ate is not {} ate)throw new InvalidDataException();
            HistoricoDiarioLongo.Validar(de,ate);
            if((ate.DayNumber-de.DayNumber)*p.Fontes.Length>2000)throw new InvalidDataException("Reduza período ou quantidade de fontes.");
        }
    }

    internal static async Task<ResultadoEntrePops> GerarAsync(PedidoEntrePops p,ApiDeOperacao.Chave chave,NpgsqlDataSource fonte,RepositorioDeSondas banco,CancellationToken ct)
    {
        Validar(p,chave);
        var formulas=p.Colunas.Select(c=>(Coluna:c,Formula:FormulaDeSensor.Analisar(c.Expressao))).ToArray();
        var agora=DateTimeOffset.UtcNow;
        var dados=new Dictionary<string,Dictionary<string,Amostra>>(StringComparer.Ordinal);
        var periodos=new List<string>();
        if(p.Modo=="atual")
        {
            if(p.De!=null||p.Ate!=null)throw new InvalidDataException();
            var ciclos=new Dictionary<string,CicloDePop?>(StringComparer.Ordinal);
            foreach(var pop in p.Fontes.Select(x=>x.Pop).Distinct(StringComparer.Ordinal))
                ciclos[pop]=(await banco.UltimoAsync(pop,ct)).SingleOrDefault();
            string periodo=agora.ToString("O");periodos.Add(periodo);
            foreach(var f in p.Fontes)
            {
                var mapa=new Dictionary<string,Amostra>();dados.Add(f.Alias,mapa);
                var ciclo=ciclos[f.Pop];
                if(ciclo==null||!ciclo.Atual(agora))continue;
                var leitura=ciclo.Leituras.SingleOrDefault(x=>x.Id==f.Sensor);
                if(leitura is not {Valor:double v}||!double.IsFinite(v)||leitura.Unidade!=f.Unidade||
                    leitura.Estado is not ("OK" or "Aviso" or "Crítico"))continue;
                mapa[periodo]=new(v,leitura.Estado=="OK",ciclo.Instante);
            }
        }
        else
        {
            if(p.De is not {} de||p.Ate is not {} ate)throw new InvalidDataException();
            HistoricoDiarioLongo.Validar(de,ate);
            if((ate.DayNumber-de.DayNumber)*p.Fontes.Length>2000)throw new InvalidDataException("Reduza período ou quantidade de fontes.");
            periodos.AddRange(Enumerable.Range(0,ate.DayNumber-de.DayNumber).Select(i=>de.AddDays(i).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)));
            foreach(var f in p.Fontes)
            {
                var mapa=new Dictionary<string,Amostra>();dados.Add(f.Alias,mapa);
                var serie=await HistoricoDiarioLongo.PopAsync(fonte,f.Pop,f.Sensor,de,ate,ct);
                foreach(var grupo in serie.Linhas.GroupBy(x=>x.Dia))
                {
                    if(grupo.Count()!=1)continue;
                    var linha=grupo.Single();
                    if(linha.Unidade!=f.Unidade||linha.Amostras==0||linha.Registros==0)continue;
                    long validos=(linha.Ok??0)+(linha.Aviso??0)+(linha.Critico??0);
                    double? v=f.Agregacao switch
                    {
                        "media"=>linha.Media,"minimo"=>linha.Minimo,"maximo"=>linha.Maximo,
                        "disponibilidade"=>validos>0?(linha.Ok??0)*100.0/validos:null,_=>null
                    };
                    if(v is double n&&double.IsFinite(n))
                        mapa[linha.Dia.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)]=new(n,linha.Ok==linha.Registros);
                }
            }
        }
        var linhas=new List<LinhaEntrePops>();
        foreach(var periodo in periodos)
        {
            var celulas=new List<CelulaDeFormula>();
            foreach(var f in formulas)
            {
                var col=f.Coluna;
                try
                {
                    var refs=f.Formula.Referencias.Select(a=>dados[a].GetValueOrDefault(periodo)).ToArray();
                    if(refs.Any(a=>a==null))throw new InvalidDataException("Fonte ausente, expirada ou unidade/tipo diferente.");
                    if(p.Modo=="atual"&&refs.Max(a=>a!.Instante!.Value)-refs.Min(a=>a!.Instante!.Value)>TimeSpan.FromSeconds(p.DesvioSegundos))
                        throw new InvalidDataException("Leituras não contemporâneas.");
                    var valor=f.Formula.Avaliar((alias,ok)=>{
                        var a=dados[alias][periodo];return ok?(a.Ok?1:0):a.Valor;
                    });
                    celulas.Add(new(col.Nome,col.Unidade,valor,null));
                }
                catch(InvalidDataException e){celulas.Add(new(col.Nome,col.Unidade,null,e.Message));}
            }
            linhas.Add(new(periodo,celulas.ToArray()));
        }
        return new(p.Titulo,p.Modo,agora,p.Notas,linhas.ToArray(),p.Layout);
    }
}
