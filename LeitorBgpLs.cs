using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Net;

namespace Netgatewaysaver;

internal sealed record ObjetoBgpLs(int Mensagem,string Acao,string Tipo,string Protocolo,string Dominio,string Local,string Remoto,string Descritores,string Atributos);
internal static class LeitorBgpLs
{
    private sealed class Cursor(byte[] bytes)
    {
        private int pos;
        internal int Restante=>bytes.Length-pos;
        internal byte[] Ler(int n)
        {
            if(n<0||n>Restante)throw new InvalidDataException("Comprimento BGP/TLV inválido.");
            var dados=bytes.AsSpan(pos,n).ToArray();pos+=n;return dados;
        }
        internal byte U8()=>Ler(1)[0];
        internal ushort U16()=>BinaryPrimitives.ReadUInt16BigEndian(Ler(2));
    }
    private sealed record Tlv(ushort Tipo,byte[] Valor);
    private static Tlv[] Tlvs(byte[] dados)
    {
        var c=new Cursor(dados);List<Tlv> lista=[];
        while(c.Restante>0)
        {
            if(lista.Count>=2048)throw new InvalidDataException("Limite de TLVs.");
            ushort tipo=c.U16();lista.Add(new(tipo,c.Ler(c.U16())));
        }
        return lista.ToArray();
    }
    private static string Numero(byte[] b)=>b.Length is >=1 and <=8?b.Aggregate(0UL,(n,x)=>(n<<8)|x).ToString(CultureInfo.InvariantCulture):"";
    private static string Hex(byte[] b)=>Convert.ToHexString(b.AsSpan(0,Math.Min(64,b.Length)))+(b.Length>64?"…":"");
    private static string DescreverNo(byte[] b)=>string.Join(" · ",Tlvs(b).Select(x=>x.Tipo switch
    {
        512 when x.Valor.Length==4=>"AS "+Numero(x.Valor),
        513 when x.Valor.Length==4=>"BGP-LS ID "+Numero(x.Valor),
        514 when x.Valor.Length==4=>"Área "+new IPAddress(x.Valor),
        515=>"IGP Router ID "+Hex(x.Valor),
        _=>"TLV "+x.Tipo.ToString(CultureInfo.InvariantCulture)+": "+Hex(x.Valor)
    }));
    private static string Prefixo(byte[] b,int familia)
    {
        if(b.Length<1)return "Prefixo inválido";
        int n=b[0],max=familia==3?32:128;
        if(n>max||b.Length!=1+(n+7)/8)return "Prefixo inválido";
        byte[] ip=new byte[max/8];b.AsSpan(1).CopyTo(ip);
        if(n%8!=0)ip[n/8]&=(byte)(255<<(8-n%8));
        return new IPAddress(ip)+"/"+n.ToString(CultureInfo.InvariantCulture);
    }
    private static string Banda(byte[] b)
    {
        if(b.Length!=4)return "Sem valor válido";
        float f=BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(b));
        return float.IsFinite(f)&&f>=0?(f*8.0/1e6).ToString("0.###",CultureInfo.InvariantCulture)+" Mbps":"Sem valor válido";
    }
    private static string Atributos(Tlv[] atributos,ushort tipo)
    {
        if(tipo!=2)return string.Join(" · ",atributos.Take(48).Select(t=>"TLV "+t.Tipo.ToString(CultureInfo.InvariantCulture)+": "+Hex(t.Valor)));
        return string.Join(" · ",atributos.Take(48).Select(t=>t.Tipo switch
        {
            1088 when t.Valor.Length==4=>"Admin group "+Hex(t.Valor),
            1089=>"Capacidade máxima "+Banda(t.Valor),
            1090=>"Máxima reservável "+Banda(t.Valor),
            1091 when t.Valor.Length==32=>"Não reservada p0–p7 "+string.Join(", ",Enumerable.Range(0,8).Select(i=>Banda(t.Valor.AsSpan(i*4,4).ToArray()))),
            1092 when t.Valor.Length==4=>"Métrica TE "+Numero(t.Valor),
            1095 when t.Valor.Length is >=1 and <=3=>"Métrica IGP "+Numero(t.Valor),
            1096 when t.Valor.Length%4==0=>"SRLG "+string.Join(",",Enumerable.Range(0,Math.Min(64,t.Valor.Length/4)).Select(i=>Numero(t.Valor.AsSpan(i*4,4).ToArray()))),
            _=>"TLV "+t.Tipo.ToString(CultureInfo.InvariantCulture)+": "+Hex(t.Valor)
        }));
    }
    private static void InterpretarNlri(byte[] dados,int mensagem,bool retirada,Tlv[] atributos,List<ObjetoBgpLs> saida)
    {
        var c=new Cursor(dados);
        if(c.Restante<3)throw new InvalidDataException("Atributo multiprotocolo truncado.");
        if(c.U16()!=16388||c.U8()!=71)return;
        if(!retirada){int nh=c.U8();c.Ler(nh);c.Ler(1);}
        while(c.Restante>0)
        {
            if(saida.Count>=2000)throw new InvalidDataException("Limite de 2000 NLRIs.");
            ushort tipo=c.U16();byte[] valor=c.Ler(c.U16());
            if(tipo is <1 or >4)
            {
                saida.Add(new(mensagem,retirada?"Retirada":"Anúncio","Tipo "+tipo.ToString(CultureInfo.InvariantCulture),"","","","",Hex(valor),"Não interpretado"));continue;
            }
            var nlri=new Cursor(valor);byte protocolo=nlri.U8();string dominio=Numero(nlri.Ler(8));var desc=Tlvs(nlri.Ler(nlri.Restante));
            string local=desc.FirstOrDefault(x=>x.Tipo==256) is { } a?DescreverNo(a.Valor):"Não informado";
            string remoto=desc.FirstOrDefault(x=>x.Tipo==257) is { } b?DescreverNo(b.Valor):"";
            string detalhes=string.Join(" · ",desc.Where(t=>t.Tipo is not (256 or 257)).Take(64).Select(t=>t.Tipo switch
            {
                258 when t.Valor.Length==8=>"IDs "+Numero(t.Valor[..4])+"/"+Numero(t.Valor[4..]),
                259 or 260 when t.Valor.Length==4=>"TLV "+t.Tipo.ToString(CultureInfo.InvariantCulture)+" "+new IPAddress(t.Valor),
                261 or 262 when t.Valor.Length==16=>"TLV "+t.Tipo.ToString(CultureInfo.InvariantCulture)+" "+new IPAddress(t.Valor),
                265 when tipo is 3 or 4=>Prefixo(t.Valor,tipo),
                _=>"TLV "+t.Tipo.ToString(CultureInfo.InvariantCulture)+": "+Hex(t.Valor)
            }));
            saida.Add(new(mensagem,retirada?"Retirada":"Anúncio",tipo switch {1=>"Nó",2=>"Enlace",3=>"Prefixo IPv4",_=>"Prefixo IPv6"},
                protocolo switch {1=>"IS-IS L1",2=>"IS-IS L2",3=>"OSPFv2",4=>"Direto",5=>"Estático",6=>"OSPFv3",_=>"ID "+protocolo.ToString(CultureInfo.InvariantCulture)},
                dominio,local,remoto,detalhes,retirada?"":Atributos(atributos,tipo)));
        }
    }
    internal static ObjetoBgpLs[] Decodificar(byte[] arquivo)
    {
        if(arquivo.Length is <19 or >2097152)throw new InvalidDataException("Arquivo BGP fora do limite.");
        var fluxo=new Cursor(arquivo);List<ObjetoBgpLs> saida=[];int mensagem=0;
        while(fluxo.Restante>0)
        {
            if(++mensagem>512||fluxo.Ler(16).Any(x=>x!=255))throw new InvalidDataException("Esperado quadro BGP com marcador.");
            int tamanho=fluxo.U16();byte tipo=fluxo.U8();
            if(tamanho<19)throw new InvalidDataException("Quadro BGP inválido.");
            var corpo=new Cursor(fluxo.Ler(tamanho-19));
            if(tipo!=2)throw new InvalidDataException("Use somente mensagens UPDATE completas.");
            corpo.Ler(corpo.U16());
            var attr=new Cursor(corpo.Ler(corpo.U16()));
            List<(bool Retirada,byte[] Dados)> nlris=[];Tlv[] ls=[];HashSet<byte> vistas=[];
            while(attr.Restante>0)
            {
                byte flags=attr.U8(),a=attr.U8();
                int n=(flags&16)!=0?attr.U16():attr.U8();byte[] v=attr.Ler(n);
                if(a is not (14 or 15 or 29))continue;
                if(!vistas.Add(a))throw new InvalidDataException("Atributo duplicado.");
                if(a==29)ls=Tlvs(v);else nlris.Add((a==15,v));
            }
            foreach(var n in nlris)InterpretarNlri(n.Dados,mensagem,n.Retirada,ls,saida);
        }
        return saida.ToArray();
    }
}
