using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Microsoft.AspNetCore.Http;

namespace Netgatewaysaver.Sonda;

internal static class ExportacaoDeRelatorio
{
    private static readonly CultureInfo Cultura=CultureInfo.InvariantCulture;
    private static string N(double n)=>n.ToString("0.###",Cultura);
    private static string Valor(double? v)=>v is double x&&double.IsFinite(x)?x.ToString("G10",Cultura):"n/d";
    private static string Limpo(string s)=>new(s.Select(c=>c is >= ' ' and <= '~' or >= '\u00a0' and <= '\u00ff'?c:c is '\u2013' or '\u2014'?'-':'?').ToArray());

    private sealed class Documento(int largura,int altura,string titulo,DateTimeOffset gerado)
    {
        private readonly List<StringBuilder> paginas=[];
        private StringBuilder atual=null!;
        private int y;
        private const int Margem=32;
        internal int Largura=>largura-2*Margem;
        private static string Hex(string s)=>Convert.ToHexString(Encoding.Latin1.GetBytes(Limpo(s)));
        internal void Texto(double x,double yy,int tamanho,string s)=>
            atual.Append("BT /F1 ").Append(tamanho.ToString(Cultura)).Append(" Tf 0.08 0.15 0.22 rg 1 0 0 1 ")
                .Append(N(x)).Append(' ').Append(N(yy)).Append(" Tm <").Append(Hex(s)).Append("> Tj ET\n");
        internal void Linha(double x,double yy,double xx,double yyy,bool dados=false)=>
            atual.Append(dados?"0.09 0.35 0.65 RG 1.3 w ":"0.60 0.65 0.70 RG 0.5 w ").Append(N(x)).Append(' ').Append(N(yy))
            .Append(" m ").Append(N(xx)).Append(' ').Append(N(yyy)).Append(" l S\n");
        internal void Ponto(double x,double yy)=>atual.Append("0.09 0.35 0.65 rg ").Append(N(x-1.3)).Append(' ')
            .Append(N(yy-1.3)).Append(" 2.6 2.6 re f\n");
        private IEnumerable<string> Quebrar(string s,int tamanho)
        {
            int max=Math.Max(1,(int)(Largura/(tamanho*0.6)));
            s=Limpo(s);
            if(s.Length==0){yield return "";yield break;}
            for(int i=0;i<s.Length;i+=max)yield return s.Substring(i,Math.Min(max,s.Length-i));
        }
        internal void Nova()
        {
            if(paginas.Count>=1800)throw new InvalidDataException("Relatório PDF excede o limite de páginas.");
            atual=new StringBuilder();paginas.Add(atual);y=altura-38;
            foreach(string l in Quebrar(titulo,14)){Texto(Margem,y,14,l);y-=17;}
            Texto(Margem,y,9,"Netgatewaysaver | "+gerado.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss",Cultura)+" UTC");
            y-=9;Linha(Margem,y,largura-Margem,y);y-=16;
        }
        internal void Escrever(string s,int tamanho=10)
        {
            foreach(string l in Quebrar(s,tamanho))
            {
                if(atual==null||y<54)Nova();
                Texto(Margem,y,tamanho,l);y-=tamanho+4;
            }
        }
        internal void Espaco(){y-=9;}
        internal void Grafico(string nome,string unidade,IReadOnlyList<(string Periodo,double? Valor)> dados)
        {
            Nova();Escrever("Série: "+nome,13);Escrever("Unidade: "+unidade);
            var validos=dados.Where(x=>x.Valor is double v&&double.IsFinite(v)).Select(x=>x.Valor!.Value).ToArray();
            Escrever($"Amostras válidas: {validos.Length.ToString(Cultura)} de {dados.Count.ToString(Cultura)}");
            if(validos.Length==0){Escrever("Sem leituras válidas no período.");return;}
            double min=validos.Min(),max=validos.Max(),escala=Math.Max(Math.Abs(min),Math.Abs(max));
            double baixo=escala==0?0:min/escala,alto=escala==0?0:max/escala;
            Escrever("Mínimo: "+Valor(min)+"  Máximo: "+Valor(max));
            double x0=Margem+6,x1=largura-Margem-6,y0=100,y1=y-22;
            Linha(x0,y0,x0,y1);Linha(x0,y0,x1,y0);
            Linha(x0,y1,x1,y1);
            Texto(x0,y1+4,9,Valor(max));Texto(x0,y0-13,9,Valor(min));
            double? anteriorX=null,anteriorY=null;
            for(int i=0;i<dados.Count;i++)
            {
                double? v=dados[i].Valor;
                if(v is not double d||!double.IsFinite(d)){anteriorX=anteriorY=null;continue;}
                double x=dados.Count==1?(x0+x1)/2:x0+(x1-x0)*i/(dados.Count-1);
                double fracao=baixo==alto?0.5:Math.Clamp((d/escala-baixo)/(alto-baixo),0,1);
                double yy=y0+fracao*(y1-y0);
                if(anteriorX!=null&&anteriorY!=null)Linha(anteriorX.Value,anteriorY.Value,x,yy,true);
                Ponto(x,yy);anteriorX=x;anteriorY=yy;
            }
            Texto(Margem,70,9,"Primeiro: "+dados[0].Periodo);
            Texto(Margem,57,9,"Último: "+dados[^1].Periodo);
            Texto(Margem,43,9,"Lacunas interrompem a curva; não representam zero.");
        }
        internal byte[] Finalizar()
        {
            if(paginas.Count==0)Nova();
            using var saida=new MemoryStream();
            var offsets=new List<long>();
            void E(string s)=>saida.Write(Encoding.ASCII.GetBytes(s));
            void Abrir(){offsets.Add(saida.Position);E(offsets.Count.ToString(Cultura)+" 0 obj\n");}
            void Fechar()=>E("\nendobj\n");
            void Obj(string s){Abrir();E(s);Fechar();}
            E("%PDF-1.4\n");
            Obj("<< /Type /Catalog /Pages 2 0 R >>");
            Obj("<< /Type /Pages /Count "+paginas.Count.ToString(Cultura)+" /Kids ["+
                string.Join(" ",Enumerable.Range(0,paginas.Count).Select(i=>(4+i*2).ToString(Cultura)+" 0 R"))+"] >>");
            Obj("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>");
            for(int i=0;i<paginas.Count;i++)
            {
                Obj("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 "+largura.ToString(Cultura)+" "+altura.ToString(Cultura)+
                    "] /Resources << /Font << /F1 3 0 R >> >> /Contents "+(5+i*2).ToString(Cultura)+" 0 R >>");
                var p=paginas[i];
                p.Append("BT /F1 9 Tf 0.45 0.45 0.45 rg 1 0 0 1 32 24 Tm <")
                    .Append(Hex("Página "+(i+1).ToString(Cultura)+" / "+paginas.Count.ToString(Cultura))).Append("> Tj ET\n");
                using var comprimido=new MemoryStream();
                using(var z=new ZLibStream(comprimido,CompressionLevel.Fastest,true))
                    z.Write(Encoding.ASCII.GetBytes(p.ToString()));
                Abrir();E("<< /Filter /FlateDecode /Length "+comprimido.Length.ToString(Cultura)+" >>\nstream\n");
                comprimido.Position=0;comprimido.CopyTo(saida);E("\nendstream");Fechar();
                if(saida.Length>8*1024*1024)throw new InvalidDataException("PDF excede 8 MiB.");
            }
            long inicio=saida.Position;
            E("xref\n0 "+(offsets.Count+1).ToString(Cultura)+"\n0000000000 65535 f \n");
            foreach(long o in offsets)E(o.ToString("D10",Cultura)+" 00000 n \n");
            E("trailer\n<< /Size "+(offsets.Count+1).ToString(Cultura)+" /Root 1 0 R >>\nstartxref\n"+inicio.ToString(Cultura)+"\n%%EOF\n");
            return saida.ToArray();
        }
    }

    internal static byte[] Pdf(ResultadoEntrePops r)
    {
        var layout=r.Layout??LayoutDeRelatorio.Padrao();
        var colunas=r.Linhas.FirstOrDefault()?.Celulas??[];
        layout.Validar(colunas.Select(c=>c.Nome));
        var doc=layout.Orientacao=="retrato"?new Documento(595,842,r.Titulo,r.GeradoEmUtc):new Documento(842,595,r.Titulo,r.GeradoEmUtc);
        doc.Nova();
        doc.Escrever("Modo: "+r.Modo+" | Períodos: "+r.Linhas.Length.ToString(Cultura));
        doc.Escrever("n/d = dado indisponível. A exportação usa as leituras e fórmulas do relatório.");
        if(!string.IsNullOrEmpty(r.Notas))doc.Escrever("Notas: "+r.Notas);
        bool aposGrafico=false;
        foreach(var bloco in layout.Blocos)
        {
            if(aposGrafico&&bloco.Tipo!="grafico"){doc.Nova();aposGrafico=false;}
            if(bloco.Tipo=="texto"){doc.Espaco();doc.Escrever(bloco.Texto!);doc.Espaco();continue;}
            if(bloco.Tipo=="grafico")
            {
                var c=colunas.Single(x=>x.Nome==bloco.Coluna);
                doc.Grafico(c.Nome,c.Unidade,r.Linhas.Select(l=>(l.Periodo,l.Celulas.SingleOrDefault(x=>x.Nome==c.Nome)?.Valor)).ToArray());
                aposGrafico=true;continue;
            }
            foreach(var c in colunas)
            {
                doc.Espaco();doc.Escrever(c.Nome+" ["+c.Unidade+"]",12);
                foreach(var l in r.Linhas)
                {
                    var celula=l.Celulas.SingleOrDefault(x=>x.Nome==c.Nome);
                    doc.Escrever(l.Periodo+" | "+c.Nome+" ["+c.Unidade+"] | "+Valor(celula?.Valor)+(celula?.Motivo is {Length:>0} motivo?" | "+motivo:""));
                }
            }
        }
        return doc.Finalizar();
    }

    internal static byte[] Xml(ResultadoEntrePops r)
    {
        using var mem=new MemoryStream();
        using(var xml=XmlWriter.Create(mem,new XmlWriterSettings{Encoding=new UTF8Encoding(false),Indent=true,CloseOutput=false}))
        {
            xml.WriteStartDocument();xml.WriteStartElement("relatorio");
            xml.WriteAttributeString("modo",r.Modo);
            xml.WriteAttributeString("geradoEmUtc",r.GeradoEmUtc.ToUniversalTime().ToString("O",Cultura));
            xml.WriteElementString("titulo",r.Titulo);xml.WriteElementString("notas",r.Notas??"");
            foreach(var l in r.Linhas)
            {
                xml.WriteStartElement("periodo");xml.WriteAttributeString("instante",l.Periodo);
                foreach(var c in l.Celulas)
                {
                    xml.WriteStartElement("medicao");xml.WriteAttributeString("nome",c.Nome);
                    xml.WriteAttributeString("unidade",c.Unidade);
                    if(c.Valor is double v&&double.IsFinite(v))xml.WriteElementString("valor",XmlConvert.ToString(v));
                    else xml.WriteElementString("ausente","true");
                    if(c.Motivo!=null)xml.WriteElementString("motivo",c.Motivo);
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
            xml.WriteEndElement();xml.WriteEndDocument();
        }
        if(mem.Length>8*1024*1024)throw new InvalidDataException("XML excede 8 MiB.");
        return mem.ToArray();
    }

    internal static async Task<bool> ResponderAsync(HttpResponse res,string formato,ResultadoEntrePops r,CancellationToken ct)
    {
        if(formato is "" or "json")return false;
        ct.ThrowIfCancellationRequested();
        byte[] dados;string tipo;
        switch(formato)
        {
            case "pdf":dados=Pdf(r);tipo="application/pdf";break;
            case "xml":dados=Xml(r);tipo="application/xml";break;
            case "csv":dados=EnvioDeRelatorios.Csv(r);tipo="text/csv; charset=utf-8";break;
            default:throw new InvalidDataException("Formato inválido.");
        }
        ct.ThrowIfCancellationRequested();
        res.ContentType=tipo;res.ContentLength=dados.Length;
        res.Headers["Content-Disposition"]="attachment; filename=relatorio."+formato;
        res.Headers["Cache-Control"]="no-store";
        await res.Body.WriteAsync(dados.AsMemory(),ct);
        return true;
    }
}
