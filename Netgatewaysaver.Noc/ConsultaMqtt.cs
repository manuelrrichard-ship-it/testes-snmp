using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal sealed record ConsultaMqtt(string[] Topicos,string? Caminho)
{
    internal static bool Tipo(string tipo)=>tipo is "mqtt.valor" or "mqtt.json" or "mqtt.mensagens" or
        "mqtt.bytes" or "mqtt.topicos" or "mqtt.roundtrip";

    internal static bool NomeCredencial(string nome)=>nome.Equals("NGS_CRED_MQTTDATA",StringComparison.OrdinalIgnoreCase) ||
        nome.StartsWith("NGS_CRED_MQTTDATA_",StringComparison.OrdinalIgnoreCase);

    internal static bool TopicoValido(string t)=>t is {Length:>=1 and <=160} &&
        Regex.IsMatch(t,@"\A[a-zA-Z0-9_./$-]+\z",RegexOptions.CultureInvariant) &&
        !t.StartsWith('/') && !t.EndsWith('/') && !t.Contains("//",StringComparison.Ordinal);

    internal static ConsultaMqtt? Interpretar(string tipo,string campo)
    {
        if(!Tipo(tipo)||campo.Length>256)return null;
        string[] partes=campo.Split('|');
        bool json=tipo=="mqtt.json";
        if(partes.Length!=(json?2:1))return null;
        string[] topicos=partes[0].Split(',');
        if(topicos.Length is <1 or >8 || topicos.Any(t=>!TopicoValido(t)) ||
           topicos.Distinct(StringComparer.Ordinal).Count()!=topicos.Length ||
           (tipo is "mqtt.valor" or "mqtt.json" or "mqtt.roundtrip") && topicos.Length!=1)return null;
        if(tipo=="mqtt.roundtrip" && !Regex.IsMatch(topicos[0],@"\Angs/teste/[a-zA-Z0-9_-]{1,64}\z"))return null;
        string? caminho=json?partes[1]:null;
        if(caminho!=null && (!caminho.StartsWith('/') || caminho.Length>128 ||
           caminho.Split('/').Length>17 || Regex.IsMatch(caminho,@"~(?![01])")))return null;
        return new(topicos,caminho);
    }
    internal static bool Validar(Medicao m)=>Uri.CheckHostName(m.Alvo)!=UriHostNameType.Unknown &&
        m.Porta!=null && NomeCredencial(m.Segredo) && Interpretar(m.Tipo,m.Campo)!=null;
}
