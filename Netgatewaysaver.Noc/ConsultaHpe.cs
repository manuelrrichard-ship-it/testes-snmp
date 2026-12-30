using System.Net;

namespace Netgatewaysaver.Sonda;

internal static class ConsultaHpe
{
    internal static bool Tipo(string tipo)=>tipo is "hpe.ventiladores.presentes" or "hpe.ventiladores.ok" or
        "hpe.ventiladores.degradados" or "hpe.ventiladores.falhas";
    internal static bool Validar(Medicao m)=>Tipo(m.Tipo)&&IPAddress.TryParse(m.Alvo,out _)&&
        m.Campo is ("v2c" or "v3")&&m.Segredo.Length>0&&m.Fator==1;
}
