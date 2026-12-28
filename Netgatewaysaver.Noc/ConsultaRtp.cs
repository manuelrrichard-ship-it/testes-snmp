using System.Globalization;
using System.Net;

namespace Netgatewaysaver.Sonda;

internal sealed record ConsultaRtp(uint Ssrc,byte Payload,int Relogio,int Atraso)
{
    internal static ConsultaRtp? Interpretar(string s)
    {
        var p=s.Split('|');
        if(p.Length!=4 || !uint.TryParse(p[0],NumberStyles.None,CultureInfo.InvariantCulture,out var ssrc) || ssrc==0 ||
            !byte.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out var pt) || pt>127 || pt is >=72 and <=76 ||
            !int.TryParse(p[2],NumberStyles.None,CultureInfo.InvariantCulture,out var clock) || clock is <1000 or >192000 ||
            !int.TryParse(p[3],NumberStyles.None,CultureInfo.InvariantCulture,out var atraso) || atraso is <0 or >1000) return null;
        return new(ssrc,pt,clock,atraso);
    }
    internal static bool Validar(Medicao m)=>ConsultaModbus.EnderecoPrivado(m.Alvo) && m.Porta is >=1024 and <=65535 &&
        m.Segredo=="" && Interpretar(m.Campo) is {} c && (m.Tipo!="rtp.mos" || c.Payload is 0 or 8 && c.Relogio==8000);
}
