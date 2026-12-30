using System.Net;

namespace Netgatewaysaver.Sonda;
internal static class ConsultaSynology
{
    internal static bool Validar(Medicao m)
    {
        var p=m.Campo.Split('|');
        if(!IPAddress.TryParse(m.Alvo,out _) || m.Segredo.Length==0||p.Length==0||p[0] is not ("v3" or "v2c"))return false;
        return m.Tipo switch
        {
            "synology.raid.ocupacao" or "synology.raid.usado"=>p.Length==2&&SensoresPadronizados.IndiceZero(p[1]),
            "synology.cpu.uso" or "synology.memoria.ocupacao" or "synology.sha.latencia" or "synology.sha.trafego"=>p.Length==1,
            _=>false
        };
    }
}
