using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class CatalogoCorporativo
{
    internal static bool Tipo(string t)=>t.StartsWith("meraki.",StringComparison.Ordinal)||t.StartsWith("m365.",StringComparison.Ordinal)||
        t.StartsWith("netapp.",StringComparison.Ordinal)||t.StartsWith("veeam.",StringComparison.Ordinal);
    internal static bool Credencial(string n)=>new[]{"MERAKI","M365","NETAPP","VEEAM"}.Any(x=>n=="NGS_CRED_"+x||n.StartsWith("NGS_CRED_"+x+"_",StringComparison.Ordinal));
    internal static bool Compativel(string t,string n)
    {
        if(!Tipo(t))return !Credencial(n);
        string prefixo="NGS_CRED_"+t.Split('.')[0].ToUpperInvariant();
        return n==prefixo||n.StartsWith(prefixo+"_",StringComparison.Ordinal);
    }
    internal static bool RaizHttps(string alvo)=>Uri.TryCreate(alvo,UriKind.Absolute,out var u)&&u.Scheme=="https"&&
        u.UserInfo==""&&u.Query==""&&u.Fragment==""&&u.AbsolutePath=="/";
    internal static bool Validar(Medicao m)=>m.Porta==null&&Compativel(m.Tipo,m.Segredo)&&(m.Tipo.Split('.')[0] switch
    {
        "meraki"=>Regex.IsMatch(m.Alvo,@"\A[0-9]{1,24}\z")&&Regex.IsMatch(m.Campo,@"\A[A-Z0-9]{4}-[A-Z0-9]{4}-[A-Z0-9]{4}\z"),
        "m365"=>Guid.TryParseExact(m.Alvo,"D",out _)&&m.Campo.Length is >=1 and <=128,
        "netapp" or "veeam"=>RaizHttps(m.Alvo)&&Guid.TryParseExact(m.Campo,"D",out _),
        _=>false
    });
}
