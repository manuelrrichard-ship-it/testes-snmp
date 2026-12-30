using System.Net;

namespace Netgatewaysaver.Sonda;

internal static class ConsultaSlaCisco
{
    internal static bool Tipo(string tipo)=>tipo is
        "ipsla.operacao" or "ipsla.estado" or "ipsla.idade" or "ipsla.frescor" or "ipsla.rtt" or
        "ipsla.rtt.media" or "ipsla.rtt.min" or "ipsla.rtt.max" or "ipsla.rtt.amostras" or
        "ipsla.jitter" or "ipsla.jitter.sd" or "ipsla.jitter.ds" or
        "ipsla.perda.sd" or "ipsla.perda.ds" or "ipsla.perda.indefinida" or "ipsla.foraordem" or "ipsla.atrasados" or
        "ipsla.mos" or "ipsla.icpif" or "ipsla.ntp" or "ipsla.ow.sd" or "ipsla.ow.sd.min" or "ipsla.ow.sd.max" or
        "ipsla.ow.ds" or "ipsla.ow.ds.min" or "ipsla.ow.ds.max";

    internal static bool Validar(Medicao m)
    {
        var p=m.Campo.Split('|');
        return Tipo(m.Tipo) && IPAddress.TryParse(m.Alvo,out _) && m.Segredo.Length>0 &&
            p.Length==2 && p[0] is ("v2c" or "v3") && SensoresPadronizados.Indice(p[1]) &&
            (m.Tipo is not ("ipsla.operacao" or "ipsla.estado" or "ipsla.frescor" or "ipsla.ntp") || m.Fator==1);
    }
}
