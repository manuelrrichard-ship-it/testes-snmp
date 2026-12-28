using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Netgatewaysaver.Sonda;

internal sealed record ConsultaModbus(byte Unidade,byte Funcao,ushort Endereco,string Formato,string Ordem,int Quantidade)
{
    internal static bool EnderecoPrivado(string alvo) =>
        IPAddress.TryParse(alvo,out var ip) && ip.AddressFamily==AddressFamily.InterNetwork &&
        ip.GetAddressBytes() is [10,_,_,_] or [172,>=16 and <=31,_,_] or [192,168,_,_];

    internal static ConsultaModbus? Interpretar(string campo)
    {
        var p=campo.Split('|');
        if(p.Length!=5 ||
            !byte.TryParse(p[0],NumberStyles.None,CultureInfo.InvariantCulture,out var unidade) || unidade is <1 or >247 ||
            !byte.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out var funcao) || funcao is <1 or >4 ||
            !ushort.TryParse(p[2],NumberStyles.None,CultureInfo.InvariantCulture,out var addr)) return null;
        int quantidade=p[3] switch
        {
            "bit" or "u16" or "i16"=>1,
            "u32" or "i32" or "f32"=>2,
            "u64" or "i64" or "f64"=>4,
            _=>0
        };
        if(quantidade==0 || addr+quantidade>65536 ||
            (funcao<=2)!=(p[3]=="bit") ||
            p[4] is not ("be" or "le" or "swapwords" or "swapbytes") ||
            p[3]=="bit" && p[4]!="be") return null;
        return new(unidade,funcao,addr,p[3],p[4],quantidade);
    }

    internal static bool Validar(Medicao m)=>EnderecoPrivado(m.Alvo) && m.Segredo=="" &&
        Interpretar(m.Campo)!=null;
}
