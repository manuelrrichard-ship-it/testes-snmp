using System.Globalization;
using System.Text;

namespace Netgatewaysaver.Noc;

internal sealed record LayoutPdfRelatorio(string Titulo,string Empresa,string Nota,string Papel,string Tema,string[] Blocos,string[] Colunas);
internal sealed record PedidoPdfRelatorio(LayoutPdfRelatorio Layout,PedidoDeRelatorio? Noc=null,PedidoDeRelatorioPop? Pop=null);

internal static class RelatorioPdfConfiguravel
{
    private static readonly CultureInfo Cultura=CultureInfo.GetCultureInfo("pt-BR");
    private static readonly string[] Blocos=["resumo","graficos","faixas","sazonal"];
    private static readonly IReadOnlyDictionary<string,string> Colunas=new Dictionary<string,string>(StringComparer.Ordinal)
    {
        ["nome"]="Sensor",["unidade"]="Unidade",["amostras"]="Amostras",["limitado"]="Série detalhada truncada",
        ["faixasComDadosPercentual"]="Faixas com amostras (%)",["minimo"]="Mínimo",["maximo"]="Máximo",["media"]="Média",["p95"]="P95",
        ["ultimo"]="Última leitura",["primeiraUtc"]="Primeira coleta UTC",["ultimaUtc"]="Última coleta UTC",
        ["taxa"]="Variação linear/dia",["r2"]="R² linear",["limite"]="Limite linear",["previsao"]="Cruzamento linear UTC",
        ["situacao"]="Condição linear",["sazErro"]="MAE sazonal",["sazRef"]="MAE referência",["sazLimite"]="Limite sazonal",
        ["sazData"]="Cruzamento sazonal UTC",["sazSituacao"]="Condição sazonal"
    };

    internal static void Validar(LayoutPdfRelatorio p)
    {
        static bool Texto(string? s,int n)=>s!=null && s.Length<=n && !s.Any(char.IsControl);
        if(p==null||!Texto(p.Titulo,100)||string.IsNullOrWhiteSpace(p.Titulo)||!Texto(p.Empresa,100)||!Texto(p.Nota,500)||
            p.Papel is not ("retrato" or "paisagem") || p.Tema is not ("azul" or "verde" or "grafite") ||
            p.Blocos is not {Length:>=1 and <=4} || p.Blocos.Any(x=>x==null||!Blocos.Contains(x)) || p.Blocos.Distinct().Count()!=p.Blocos.Length ||
            p.Colunas is not {Length:<=24} || p.Colunas.Any(x=>x==null||!Colunas.ContainsKey(x))||p.Colunas.Distinct().Count()!=p.Colunas.Length)
            throw new InvalidDataException("Layout de relatório inválido.");
    }

    private static string F(double d)=>d.ToString("0.###",CultureInfo.InvariantCulture);
    private static string V(double? d)=>d?.ToString("0.######",Cultura)??"n/d";
    private static string Dt(DateTimeOffset? d)=>d?.ToUniversalTime().ToString("dd/MM/yyyy HH:mm",Cultura)??"n/d";
    private static string Limpar(string s)=>new(s.Select(c=>char.IsControl(c)?' ':c is '–' or '—'?'-':c=='’'?'\'':c>'\u00ff'?'?':c).ToArray());
    private static string Cortar(string s,int n)=>s.Length<=n?s:s[..Math.Max(0,n-3)]+"...";
    private static string Campo(LinhaDeRelatorio s,string chave)=>chave switch
    {
        "nome"=>s.Nome,"unidade"=>s.Unidade,"amostras"=>s.Amostras.ToString(Cultura),"limitado"=>s.Limitado?"Sim":"Não",
        "faixasComDadosPercentual"=>V(s.FaixasComDadosPercentual),"minimo"=>V(s.Minimo),"maximo"=>V(s.Maximo),"media"=>V(s.Media),"p95"=>V(s.P95),
        "ultimo"=>V(s.Ultimo),"primeiraUtc"=>Dt(s.PrimeiraUtc),"ultimaUtc"=>Dt(s.UltimaUtc),"taxa"=>V(s.Tendencia?.VariacaoPorDia),
        "r2"=>V(s.Tendencia?.R2),"limite"=>V(s.Tendencia?.Limite),"previsao"=>Dt(s.Tendencia?.PrevisaoUtc),"situacao"=>s.Tendencia?.Situacao??"n/d",
        "sazErro"=>V(s.Sazonal?.ErroValidacao),"sazRef"=>V(s.Sazonal?.ErroReferencia),"sazLimite"=>V(s.Sazonal?.Limite),
        "sazData"=>Dt(s.Sazonal?.CruzamentoUtc),"sazSituacao"=>s.Sazonal?.Situacao??"n/d",_=>"n/d"
    };

    internal static byte[] Gerar(RelatorioConfiguravel r,LayoutPdfRelatorio p)
    {
        Validar(p);
        int w=p.Papel=="retrato"?595:842,h=p.Papel=="retrato"?842:595;
        string cor=p.Tema switch {"verde"=>"0.05 0.38 0.28","grafite"=>"0.18 0.22 0.27",_=>"0.07 0.26 0.44"};
        List<StringBuilder> paginas=[];
        StringBuilder pagina=null!;
        int y=0;
        void Texto(string s,double x,double yy,int tamanho=10,string tinta="0.14 0.19 0.24",int? max=null)
        {
            int teto=max??Math.Max(8,(int)((w-x-32)/(tamanho*.6)));
            string seguro=Cortar(Limpar(s),teto);
            pagina.Append("BT /F1 ").Append(tamanho).Append(" Tf ").Append(tinta).Append(" rg ")
                .Append(F(x)).Append(' ').Append(F(yy)).Append(" Td <").Append(Convert.ToHexString(Encoding.Latin1.GetBytes(seguro))).Append("> Tj ET\n");
        }
        void Linha(double x1,double y1,double x2,double y2,string tinta="0.8 0.84 0.87",double esp=0.6)
            =>pagina.Append(tinta).Append(" RG ").Append(F(esp)).Append(" w ").Append(F(x1)).Append(' ').Append(F(y1)).Append(" m ")
                .Append(F(x2)).Append(' ').Append(F(y2)).Append(" l S\n");
        void Barra(double x,double yy,double largura,double altura,string tinta)
            =>pagina.Append(tinta).Append(" rg ").Append(F(x)).Append(' ').Append(F(yy)).Append(' ').Append(F(largura)).Append(' ').Append(F(altura)).Append(" re f\n");
        void Nova(string bloco,string nome="")
        {
            if(paginas.Count>=160)throw new InvalidDataException("Relatório excede 160 páginas; reduza sensores ou blocos.");
            pagina=new();paginas.Add(pagina);
            Barra(0,h-83,w,83,cor);
            Texto(p.Titulo,32,h-33,16,"1 1 1");
            Texto(string.IsNullOrWhiteSpace(p.Empresa)?"Netgatewaysaver":p.Empresa,32,h-53,11,"1 1 1");
            Texto("Período UTC: "+Dt(r.DesdeUtc)+" a "+Dt(r.AteUtc),32,h-70,9,"1 1 1");
            Texto(bloco,32,h-108,14,cor);
            Texto(nome,32,h-126,10);
            y=h-151;
        }
        void EscreverLinha(string texto,int tam=10)
        {Texto(texto,32,y,tam);y-=17;}
        void Garantir(string bloco,string nome,int altura=25)
        {if(y-altura<57)Nova(bloco+" (continuação)",nome);}
        void TabelaFaixas(LinhaDeRelatorio s,bool futuro)
        {
            string bloco=futuro?"Projeção sazonal":"Série por faixas";
            Nova(bloco,s.Nome+" · "+s.Unidade);
            if(futuro)
            {
                if(s.Sazonal is not {} saz){EscreverLinha("Sazonalidade não solicitada.");return;}
                EscreverLinha(saz.Situacao,9);
                EscreverLinha($"MAE: {V(saz.ErroValidacao)} | Referência: {V(saz.ErroReferencia)} | Horas {saz.HorasObservadas}/{saz.HorasEsperadas}",9);
                if(saz.Horas.Length==0){EscreverLinha("Sem projeção aprovada.");return;}
                EscreverLinha("Hora UTC                  Média prevista",10);
                foreach(var x in saz.Horas)
                {Garantir(bloco,s.Nome);EscreverLinha($"{Dt(x.InicioUtc),-24} {V(x.MediaPrevista)}");}
            }
            else
            {
                if(s.Limitado)EscreverLinha("Atenção: série detalhada truncada (últimas 10 mil leituras).",9);
                EscreverLinha("Desde UTC                 Até UTC                    Amostras      Média",9);
                foreach(var x in s.Faixas)
                {Garantir(bloco,s.Nome);EscreverLinha($"{Dt(x.InicioUtc),-24} {Dt(x.FimUtc),-24} {x.Amostras,8}      {V(x.Media)}",9);}
            }
        }
        void Grafico(LinhaDeRelatorio s)
        {
            Nova("Histórico · médias por faixa",s.Nome+" · "+s.Unidade);
            if(s.Limitado)EscreverLinha("Série detalhada truncada (últimas 10 mil leituras).",9);
            var pts=s.Faixas.Select(x=>x.Media).ToArray();
            var bons=pts.Where(x=>x.HasValue&&double.IsFinite(x.Value)).Select(x=>x!.Value).ToArray();
            if(bons.Length==0){EscreverLinha("Sem medições no período.");return;}
            double scala=bons.Max(Math.Abs);if(scala==0)scala=1;
            double a=bons.Min()/scala,b=bons.Max()/scala;
            double x0=90,x1=w-44,y0=130,y1=y-38;
            if(y1<=y0+40)throw new InvalidDataException("Área gráfica insuficiente.");
            for(int i=0;i<=4;i++)
            {
                double yy=y0+(y1-y0)*i/4;
                Linha(x0,yy,x1,yy);Texto(V((a+(b-a)*i/4)*scala),32,yy-3,8,max:11);
            }
            Linha(x0,y0,x0,y1);Linha(x0,y0,x1,y0);
            (double X,double Y)? anterior=null;
            for(int i=0;i<pts.Length;i++)
            {
                if(pts[i] is not double v||!double.IsFinite(v)){anterior=null;continue;}
                double x=x0+(x1-x0)*(i+.5)/pts.Length,yy=b==a?(y0+y1)/2:y0+(y1-y0)*(v/scala-a)/(b-a);
                if(anterior is {} ant)Linha(ant.X,ant.Y,x,yy,cor,1.4);
                Barra(x-1,yy-1,2,2,cor);anterior=(x,yy);
            }
            Texto(Dt(r.DesdeUtc),x0,y0-16,8);
            Texto(Dt(r.AteUtc),x1-88,y0-16,8);
            Texto("Lacunas não interpoladas; cobertura por faixa não equivale a SLA.",32,95,9);
        }
        foreach(string bloco in p.Blocos)
        foreach(var s in r.Sensores)
        {
            if(bloco=="graficos"){Grafico(s);continue;}
            if(bloco=="faixas"){TabelaFaixas(s,false);continue;}
            if(bloco=="sazonal"){TabelaFaixas(s,true);continue;}
            Nova("Resumo de monitoramento",s.Nome);
            if(s.Limitado)EscreverLinha("Estatísticas detalhadas truncadas (últimas 10 mil leituras).",9);
            foreach(var k in p.Colunas)
            {
                Garantir("Resumo de monitoramento",s.Nome,30);
                Texto(Colunas[k],32,y,9,cor);
                Texto(Campo(s,k),188,y,9);
                y-=19;
            }
            if(p.Nota.Length>0)
            {
                int teto=Math.Max(20,(w-64)/6);
                for(int i=0;i<p.Nota.Length;i+=teto)
                {Garantir("Resumo de monitoramento",s.Nome);EscreverLinha(p.Nota.Substring(i,Math.Min(teto,p.Nota.Length-i)),9);}
            }
        }
        if(paginas.Count==0)Nova("Sem sensores");
        for(int i=0;i<paginas.Count;i++)
        {
            pagina=paginas[i];
            Linha(32,45,w-32,45);
            Texto($"Netgatewaysaver | Gerado {Dt(r.GeradoUtc)} UTC | Página {i+1}/{paginas.Count}",32,31,9);
            Texto("Previsões condicionais; confira as lacunas e os limites.",32,18,8);
        }
        using var stream=new MemoryStream();
        List<long> offsets=[];
        void Escrever(string s)=>stream.Write(Encoding.ASCII.GetBytes(s));
        void Objeto(string s){offsets.Add(stream.Position);Escrever($"{offsets.Count} 0 obj\n{s}\nendobj\n");}
        Escrever("%PDF-1.4\n");
        Objeto("<< /Type /Catalog /Pages 2 0 R >>");
        Objeto($"<< /Type /Pages /Count {paginas.Count} /Kids [{string.Join(" ",Enumerable.Range(0,paginas.Count).Select(i=>$"{4+2*i} 0 R"))}] >>");
        Objeto("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>");
        for(int i=0;i<paginas.Count;i++)
        {
            Objeto($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] /Resources << /Font << /F1 3 0 R >> >> /Contents {5+2*i} 0 R >>");
            string conteudo=paginas[i].ToString();
            Objeto($"<< /Length {Encoding.ASCII.GetByteCount(conteudo)} >>\nstream\n{conteudo}endstream");
        }
        long xref=stream.Position;
        Escrever($"xref\n0 {offsets.Count+1}\n0000000000 65535 f \n");
        foreach(long o in offsets)Escrever(o.ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Escrever($"trailer\n<< /Size {offsets.Count+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        if(stream.Length>2097152)throw new InvalidDataException("PDF acima de 2 MiB; reduza o layout.");
        return stream.ToArray();
    }
}
