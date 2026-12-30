using System.Net;

namespace Netgatewaysaver.Sonda;

internal static class ConsultaQnap
{
    internal static bool Estado(string tipo)=>tipo is "qnap.volume.estado" or "qnap.volume.modular.estado" or "qnap.raid.estado";
    internal static bool Validar(Medicao m)
    {
        var p=m.Campo.Split('|');
        if(!IPAddress.TryParse(m.Alvo,out _)||m.Segredo.Length==0||p[0] is not ("v3" or "v2c"))return false;
        if(Estado(m.Tipo))return p.Length==3&&SensoresPadronizados.Indice(p[1])&&p[2].Length is >0 and <=100&&
            p[2].All(c=>c is >= ' ' and <= '~')&&p[2]==p[2].Trim()&&m.Fator==1;
        return m.Tipo switch
        {
            "qnap.memoria.usado" or "qnap.memoria.ocupacao"=>p.Length==1,
            "qnap.volume.usado" or "qnap.volume.ocupacao" or "qnap.volume.modular.usado" or "qnap.volume.modular.ocupacao" or "qnap.raid.usado" or "qnap.raid.ocupacao" or "qnap.pool.usado" or "qnap.pool.ocupacao"=>p.Length==2&&SensoresPadronizados.Indice(p[1]),
            _=>false
        };
    }
}
