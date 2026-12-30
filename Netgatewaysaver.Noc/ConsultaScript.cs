using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class ConsultaScript
{
    internal static bool Tipo(string tipo)=>tipo is "script.valor" or "script.estado";
    internal static bool Identificador(string? s)=>s!=null&&Regex.IsMatch(s,@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z");

    internal static bool Validar(Medicao m)=>Tipo(m.Tipo)&&Identificador(m.Alvo)&&Identificador(m.Campo)&&
        m.Porta==null&&m.Segredo==""&&(m.Tipo!="script.estado"||
        m.Fator==1&&m.Min==null&&m.Max==null&&(m.Unidade is "" or "estado"));
}
