using System.Globalization;

namespace Netgatewaysaver.Sonda;

internal sealed record ConsultaRtcp(uint Emissor,uint Fluxo,int Relogio)
{
    internal static ConsultaRtcp? Interpretar(string campo)
    {
        var p=campo.Split('|');
        if(p.Length!=3 || !uint.TryParse(p[0],NumberStyles.None,CultureInfo.InvariantCulture,out uint emissor) ||
            !uint.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out uint fluxo) ||
            !int.TryParse(p[2],NumberStyles.None,CultureInfo.InvariantCulture,out int relogio) ||
            relogio is <1000 or >192000)return null;
        return new(emissor,fluxo,relogio);
    }
    internal static bool Validar(Medicao m)=>ConsultaModbus.EnderecoPrivado(m.Alvo) &&
        m.Porta is >=1024 and <=65535 && m.Segredo=="" && Interpretar(m.Campo)!=null;
}
