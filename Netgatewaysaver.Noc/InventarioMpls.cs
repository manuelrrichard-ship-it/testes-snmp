using System.Globalization;
using System.Net;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed record LinhaBackbone(string Indice,Dictionary<int,ValorSnmp> Colunas)
{
    internal long? Numero(int c)=>LeitorDeEngenhariaSnmp.Numero(Colunas.GetValueOrDefault(c));
    internal string? Texto(int c)=>LeitorDeEngenhariaSnmp.Texto(Colunas.GetValueOrDefault(c));
    internal string? Hex(int c)=>LeitorDeEngenhariaSnmp.Hex(Colunas.GetValueOrDefault(c));
    internal string? Ip(int c,long? tipo=null)
    {
        if(Colunas.GetValueOrDefault(c) is not {Bytes: { } b} v)return null;
        if(v.Kind==TipoSnmp.IpAddress&&b.Length==4 || v.Kind==TipoSnmp.OctetString&&((tipo==1&&b.Length==4)||(tipo==2&&b.Length==16)))return new IPAddress(b).ToString();
        return null;
    }
}
internal sealed record SegmentoMpls(string Indice,long? Interface,long? Label,long? Remocoes,bool? Empilha,string? NextHop,string? Xc,long? Dono,long? Linha);
internal sealed record ComutacaoMpls(string Indice,string? Xc,string? Entrada,string? Saida,string? Lsp,string? Pilha,long? Dono,long? Administrativo,long? Operacional,long? Linha,SegmentoMpls? Recepcao,SegmentoMpls? Transmissao);
internal sealed record TunelMpls(string Indice,string? Ingresso,string? Egresso,string? Nome,long? Interface,long? Papel,long? Sinalizacao,long? PrioridadeSetup,long? PrioridadeHolding,bool? ProtecaoLocal,long? InstanciaPrimaria,long? CaminhoEmUso,long? Mudancas,long? Administrativo,long? Operacional);
internal sealed record LeituraMpls(Guid Equipamento,DateTimeOffset Instante,SegmentoMpls[] Entradas,SegmentoMpls[] Saidas,ComutacaoMpls[] Comutacoes,TunelMpls[] Tuneis,string[] Avisos);

internal static class InventarioMpls
{
    internal const string Entrada="1.3.6.1.2.1.10.166.2.1.4.1",Saida="1.3.6.1.2.1.10.166.2.1.7.1",Xc="1.3.6.1.2.1.10.166.2.1.10.1",Te="1.3.6.1.2.1.10.166.3.2.2.1";

    internal static LinhaBackbone[] Agrupar(IReadOnlyList<VariavelSnmp> dados,string raiz)
    {
        Dictionary<string,Dictionary<int,ValorSnmp>> linhas=new(StringComparer.Ordinal);
        foreach(var v in dados)
        {
            if(v.Value.IsMissing||!v.Oid.StartsWith(raiz+".",StringComparison.Ordinal))continue;
            string sufixo=v.Oid[(raiz.Length+1)..];
            int ponto=sufixo.IndexOf('.');
            if(ponto<=0||!int.TryParse(sufixo.AsSpan(0,ponto),NumberStyles.None,CultureInfo.InvariantCulture,out int coluna)||coluna<1||sufixo.Length-ponto>1024)continue;
            string indice=sufixo[(ponto+1)..];
            if(indice.Length==0||indice.Split('.').Any(n=>!uint.TryParse(n,NumberStyles.None,CultureInfo.InvariantCulture,out _)))continue;
            if(!linhas.TryGetValue(indice,out var campos))linhas[indice]=campos=[];
            campos.TryAdd(coluna,v.Value);
        }
        return linhas.Select(x=>new LinhaBackbone(x.Key,x.Value)).ToArray();
    }
    internal static uint[] Partes(string indice)=>indice.Split('.').Select(x=>uint.Parse(x,CultureInfo.InvariantCulture)).ToArray();
    internal static string? LerOctetos(uint[] p,ref int i)
    {
        if(i>=p.Length||p[i] is <1 or >24)return null;
        int n=(int)p[i++];
        if(p.Length-i<n||p.Skip(i).Take(n).Any(x=>x>255))return null;
        string hex=Convert.ToHexString(p.Skip(i).Take(n).Select(x=>(byte)x).ToArray());i+=n;return hex;
    }
    private static string? IndiceSegmento(string indice)
    {
        uint[] p=Partes(indice);int i=0;string? v=LerOctetos(p,ref i);
        return i==p.Length?v:null;
    }
    private static long? Label(long? n)=>n is >=0 and <=1048575?n:null;
    private static bool? Verdade(long? v)=>v switch {1=>true,2=>false,_=>null};
    internal static SegmentoMpls[] Segmentar(LinhaBackbone[] linhas,bool entrada)
    {
        List<SegmentoMpls> saida=[];
        foreach(var r in linhas)
        {
            if(IndiceSegmento(r.Indice) is not string i||i=="00")continue;
            saida.Add(entrada?new(i,r.Numero(2),Label(r.Numero(3)),r.Numero(5),null,null,r.Hex(7),r.Numero(8),r.Numero(10)):
                new(i,r.Numero(2),Label(r.Numero(4)),null,Verdade(r.Numero(3)),r.Ip(7,r.Numero(6)),r.Hex(8),r.Numero(9),r.Numero(11)));
        }
        return saida.ToArray();
    }
    internal static ComutacaoMpls[] Comutar(LinhaBackbone[] linhas,SegmentoMpls[] entradas,SegmentoMpls[] saidas)
    {
        var a=entradas.ToDictionary(x=>x.Indice,StringComparer.Ordinal);
        var b=saidas.ToDictionary(x=>x.Indice,StringComparer.Ordinal);
        List<ComutacaoMpls> resultado=[];
        foreach(var r in linhas)
        {
            var p=Partes(r.Indice);int i=0;
            string? xc=LerOctetos(p,ref i),en=LerOctetos(p,ref i),sa=LerOctetos(p,ref i);
            if(xc is null||en is null||sa is null||i!=p.Length)continue;
            resultado.Add(new(r.Indice,xc,en,sa,r.Hex(4),r.Hex(5),r.Numero(6),r.Numero(9),r.Numero(10),r.Numero(7),a.GetValueOrDefault(en),b.GetValueOrDefault(sa)));
        }
        return resultado.ToArray();
    }
    private static TunelMpls Tunel(LinhaBackbone r)
    {
        var p=Partes(r.Indice);
        string? IpId(int inicio)=>p.Length==4? p[inicio].ToString(CultureInfo.InvariantCulture)+" ("+new IPAddress(new byte[]{(byte)(p[inicio]>>24),(byte)(p[inicio]>>16),(byte)(p[inicio]>>8),(byte)p[inicio]}).ToString()+")":null;
        return new(r.Indice,IpId(2),IpId(3),r.Texto(5),r.Numero(8),r.Numero(10),r.Numero(12),r.Numero(13),r.Numero(14),Verdade(r.Numero(16)),r.Numero(18),r.Numero(21),r.Numero(30),r.Numero(34),r.Numero(35));
    }
    internal static async Task<LeituraMpls> ConsultarAsync(DispositivoInventariado d,CancellationToken ct)
    {
        var leitor=new LeitorDeEngenhariaSnmp(d);
        var entradas=Segmentar(Agrupar(await leitor.LerAsync(Entrada,"MPLS in-segment",ct,2048),Entrada),true);
        var saidas=Segmentar(Agrupar(await leitor.LerAsync(Saida,"MPLS out-segment",ct,2048),Saida),false);
        var xc=Comutar(Agrupar(await leitor.LerAsync(Xc,"MPLS cross-connect",ct,2048),Xc),entradas,saidas);
        var te=Agrupar(await leitor.LerAsync(Te,"MPLS TE túnel",ct,2048),Te).Select(Tunel).ToArray();
        return new(d.Id,DateTimeOffset.UtcNow,entradas,saidas,xc,te,leitor.Avisos.ToArray());
    }
}
