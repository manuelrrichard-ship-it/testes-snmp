using System.Globalization;
using System.Net;
using System.Text;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoDePrefixoBackbone(string Prefixo);
internal sealed record VizinhoIgpBackbone(string? Endereco,string? RouterId,long? Estado);
internal sealed record RotaDeBackbone(string Peer,string? NextHop,long? LocalPref,long? LocalPrefCalculada,long? Med,bool? Melhor,long? EstadoPeer,long? AsRemoto,string? RouterIdPeer,string? AsPathHex,Guid[] DestinosCandidatos,SegmentoMpls[] SegmentosCandidatos,VizinhoIgpBackbone[] Adjacencias);
internal sealed record LeituraDePrefixo(Guid Equipamento,string Prefixo,DateTimeOffset Instante,RotaDeBackbone[] Rotas,string[] Avisos);
internal static class CorrelacaoBgpMpls
{
    private const string Bgp="1.3.6.1.2.1.15.6.1",Peer="1.3.6.1.2.1.15.3.1",Ospf="1.3.6.1.2.1.14.10.1";
    internal static (string Prefixo,string Indice) ValidarPrefixo(string texto)
    {
        if(texto is null||texto.Length>25)throw new InvalidDataException("Informe rede IPv4 CIDR.");
        var partes=texto.Trim().Split('/');
        if(partes.Length!=2||!IPAddress.TryParse(partes[0],out var ip)||ip.GetAddressBytes().Length!=4||ip.ToString()!=partes[0]||
           !int.TryParse(partes[1],NumberStyles.None,CultureInfo.InvariantCulture,out int tamanho)||tamanho is <0 or >32)
            throw new InvalidDataException("Informe rede IPv4 CIDR.");
        byte[] b=ip.GetAddressBytes();
        uint n=((uint)b[0]<<24)|((uint)b[1]<<16)|((uint)b[2]<<8)|b[3];
        uint mascara=tamanho==0?0:uint.MaxValue<<(32-tamanho);
        if((n&mascara)!=n)throw new InvalidDataException("Use o endereço de rede do prefixo.");
        return (ip+"/"+tamanho.ToString(CultureInfo.InvariantCulture),ip+"."+tamanho.ToString(CultureInfo.InvariantCulture));
    }
    internal static async Task<LeituraDePrefixo> ConsultarAsync(DispositivoInventariado d,PedidoDePrefixoBackbone pedido,IReadOnlyList<DispositivoInventariado> ativos,CancellationToken ct)
    {
        var (prefixo,indice)=ValidarPrefixo(pedido.Prefixo);
        var l=new LeitorDeEngenhariaSnmp(d);
        var avisos=new List<string>();
        string Raiz(int c)=>Bgp+"."+c.ToString(CultureInfo.InvariantCulture)+"."+indice;
        var nh=await l.LerAsync(Raiz(6),"BGP next-hop do prefixo",ct,64);
        var melhores=await l.LerAsync(Raiz(13),"BGP best do prefixo",ct,64);
        var enderecos=nh.Select(v=>v.Oid[(Raiz(6).Length+1)..]).Concat(melhores.Select(v=>v.Oid[(Raiz(13).Length+1)..]))
            .Where(x=>IPAddress.TryParse(x,out var endereco)&&endereco.GetAddressBytes().Length==4&&endereco.ToString()==x).Distinct(StringComparer.Ordinal).ToArray();
        if(enderecos.Length>24)avisos.Add("Limite de 24 peers por prefixo; conjunto parcial.");
        var dadosOspf=InventarioMpls.Agrupar(await l.LerAsync(Ospf,"OSPF vizinhos",ct,2048),Ospf);
        var vizinhos=dadosOspf.Select(x=>new VizinhoIgpBackbone(x.Ip(1)??EnderecoDoIndice(x.Indice),x.Ip(3),x.Numero(6))).ToArray();
        var segmentos=InventarioMpls.Segmentar(InventarioMpls.Agrupar(await l.LerAsync(InventarioMpls.Saida,"MPLS segmentos de saída",ct,2048),InventarioMpls.Saida),false);
        List<RotaDeBackbone> rotas=[];
        foreach(string peer in enderecos.Take(24))
        {
            ct.ThrowIfCancellationRequested();
            string R(int c)=>Raiz(c)+"."+peer;
            string P(int c)=>Peer+"."+c.ToString(CultureInfo.InvariantCulture)+"."+peer;
            var valores=(await l.ConsultarAsync([R(5),R(6),R(7),R(8),R(12),R(13),P(1),P(2),P(9)],"atributos BGP e sessão",ct)).Dados;
            var linha=new LinhaBackbone(peer,new());
            foreach(var v in valores.Where(v=>v.Oid.StartsWith(Bgp+".",StringComparison.Ordinal)))
            {
                int inicio=Bgp.Length+1,fim=v.Oid.IndexOf('.',inicio);
                if(fim>inicio&&int.TryParse(v.Oid.AsSpan(inicio,fim-inicio),out int c))linha.Colunas.TryAdd(c,v.Value);
            }
            var sessao=new LinhaBackbone(peer,new());
            foreach(var v in valores.Where(v=>v.Oid.StartsWith(Peer+".",StringComparison.Ordinal)))
            {
                int inicio=Peer.Length+1,fim=v.Oid.IndexOf('.',inicio);
                if(fim>inicio&&int.TryParse(v.Oid.AsSpan(inicio,fim-inicio),out int c))sessao.Colunas.TryAdd(c,v.Value);
            }
            string? salto=linha.Ip(6);
            if(salto==null)salto=nh.FirstOrDefault(x=>x.Oid==R(6))?.Value is {Kind:TipoSnmp.IpAddress,Bytes:{Length:4} ip}?new IPAddress(ip).ToString():null;
            long? estadoMelhor=linha.Numero(13)??LeitorDeEngenhariaSnmp.Numero(melhores.FirstOrDefault(x=>x.Oid==R(13))?.Value);
            var candidatos=ativos.Where(a=>a.Id!=d.Id&&salto!=null&&IPAddress.TryParse(a.Address,out var x)&&IPAddress.TryParse(salto,out var y)&&x.Equals(y)).Select(a=>a.Id).Distinct().Take(16).ToArray();
            rotas.Add(new(peer,salto,Positivo(linha.Numero(8)),Positivo(linha.Numero(12)),Positivo(linha.Numero(7)),estadoMelhor switch {1=>false,2=>true,_=>null},
                sessao.Numero(2),sessao.Numero(9),sessao.Ip(1),linha.Hex(5),candidatos,
                segmentos.Where(x=>salto!=null&&x.NextHop==salto).Take(64).ToArray(),
                vizinhos.Where(x=>salto!=null&&(x.Endereco==salto||x.RouterId==salto)).Take(64).ToArray()));
        }
        avisos.AddRange(l.Avisos);
        avisos.Add("BGP4-MIB IPv4 unicast no contexto padrão. Coincidência de next-hop é evidência candidata, não vínculo confirmado entre prefixo, VRF e LSP.");
        return new(d.Id,prefixo,DateTimeOffset.UtcNow,rotas.ToArray(),avisos.Distinct().ToArray());
    }
    private static long? Positivo(long? x)=>x>=0?x:null;
    private static string? EnderecoDoIndice(string i)
    {
        uint[] p=InventarioMpls.Partes(i);
        return p.Length==5&&p.Take(4).All(x=>x<=255)?new IPAddress(p.Take(4).Select(x=>(byte)x).ToArray()).ToString():null;
    }
}
internal static class InventarioDeVrfsMpls
{
    private const string Raiz="1.3.6.1.2.1.10.166.11.1.2.2.1",Rt="1.3.6.1.2.1.10.166.11.1.2.3.1";
    private static (string Nome,int Restante)? Nome(string indice)
    {
        var p=InventarioMpls.Partes(indice);
        if(p.Length<2||p[0] is <1 or >64||p.Length-1<p[0]||p.Skip(1).Take((int)p[0]).Any(x=>x>255))return null;
        try
        {
            int n=(int)p[0];string nome=new UTF8Encoding(false,true).GetString(p.Skip(1).Take(n).Select(x=>(byte)x).ToArray());
            return nome.Any(char.IsControl)?null:(nome,p.Length-n-1);
        }
        catch(DecoderFallbackException){return null;}
    }
    private static string? Distinguidor(LinhaBackbone linha,int coluna)
    {
        var v=linha.Colunas.GetValueOrDefault(coluna);
        if(v?.Bytes is {Length:>0 and <=256} bytes)
            return bytes.All(b=>b is >=32 and <=126)?Encoding.ASCII.GetString(bytes):Convert.ToHexString(bytes);
        return linha.Texto(coluna);
    }
    internal static async Task<object> ConsultarAsync(DispositivoInventariado d,CancellationToken ct)
    {
        var l=new LeitorDeEngenhariaSnmp(d);
        var vrfs=InventarioMpls.Agrupar(await l.LerAsync(Raiz,"L3VPN VRFs",ct,2048),Raiz);
        var alvos=InventarioMpls.Agrupar(await l.LerAsync(Rt,"L3VPN route targets",ct,2048),Rt);
        var targets=alvos.Select(x=>(Linha:x,Identidade:Nome(x.Indice))).Where(x=>x.Identidade is {Restante:2}).Select(x=>
        {
            var p=InventarioMpls.Partes(x.Linha.Indice);
            return new {vrf=x.Identidade!.Value.Nome,indice=p[^2],tipo=p[^1] switch {1u=>"Import",2u=>"Export",3u=>"Both",_=>"Desconhecido"},valor=Distinguidor(x.Linha,4),linha=x.Linha.Numero(6)};
        }).ToArray();
        var lista=vrfs.Select(x=>(Linha:x,Identidade:Nome(x.Indice))).Where(x=>x.Identidade is {Restante:0}).Select(x=>new
        {
            nome=x.Identidade!.Value.Nome,descricao=x.Linha.Texto(3),rd=Distinguidor(x.Linha,4),operacional=x.Linha.Numero(6),interfacesAtivas=x.Linha.Numero(7),interfacesAssociadas=x.Linha.Numero(8),maxRotas=x.Linha.Numero(11),
            administrativo=x.Linha.Numero(14),targets=targets.Where(t=>t.vrf==x.Identidade.Value.Nome).ToArray()
        }).ToArray();
        return new {equipamento=d.Id,instante=DateTimeOffset.UtcNow,vrfs=lista,avisos=l.Avisos};
    }
}
