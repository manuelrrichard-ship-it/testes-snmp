using System.Globalization;
using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class ConsultasDeNuvem
{
    internal sealed record ConsultaAws(string Namespace,string Metrica,string Estatistica,int Periodo,
        Dictionary<string,string> Dimensoes);

    internal static bool Azure(string alvo,string campo)
    {
        var p=alvo.Split('/');
        var c=campo.Split('|');
        return p.Length>=9 && p.Length<=25 && p[0]=="" && p[1].Equals("subscriptions",StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParseExact(p[2],"D",out _) && p[3].Equals("resourceGroups",StringComparison.OrdinalIgnoreCase) &&
            p[5].Equals("providers",StringComparison.OrdinalIgnoreCase) &&
            p.Skip(4).All(x=>x is not ("." or "..") && Regex.IsMatch(x,@"\A[A-Za-z0-9_.()\-]{1,128}\z")) &&
            c.Length==2 && Regex.IsMatch(c[0],@"\A[A-Za-z0-9_. \-]{1,120}\z") &&
            c[1] is "Average" or "Minimum" or "Maximum" or "Total" or "Count";
    }

    internal static bool Google(string alvo,string campo) =>
        Regex.IsMatch(alvo,@"\A(?:[a-z][a-z0-9-]{4,28}[a-z0-9]|[0-9]{6,20})\z") &&
        campo.Length>0 && !campo.Any(char.IsControl) && Regex.IsMatch(campo,
            "\\Ametric\\.type\\s*=\\s*\"[A-Za-z0-9_.\\-/]+\"");

    internal static ConsultaAws? Aws(string alvo,string campo)
    {
        if(!Regex.IsMatch(alvo,@"\A(?:af|ap|ca|eu|il|me|mx|sa|us)-[a-z]+-[0-9]{1,2}\z") ||
            alvo.StartsWith("us-gov",StringComparison.Ordinal)) return null;
        string[] p=campo.Split('|');
        if(p.Length is <4 or >5 ||
            !Regex.IsMatch(p[0],@"\A[A-Za-z0-9_.:/ \-]{1,128}\z") ||
            !Regex.IsMatch(p[1],@"\A[A-Za-z0-9_.:/ \-]{1,128}\z") ||
            p[2] is not ("Average" or "Minimum" or "Maximum" or "Sum" or "SampleCount" or "p90" or "p95" or "p99") ||
            !int.TryParse(p[3],NumberStyles.None,CultureInfo.InvariantCulture,out var periodo) ||
            periodo is <60 or >900 || periodo%60!=0) return null;
        var dimensoes=new Dictionary<string,string>(StringComparer.Ordinal);
        if(p.Length==5 && p[4].Length>0)
            foreach(var d in p[4].Split(';'))
            {
                var kv=d.Split('=',2);
                if(kv.Length!=2 || !Regex.IsMatch(kv[0],@"\A[A-Za-z0-9_.:/\-]{1,64}\z") ||
                    kv[1].Length is <1 or >128 || kv[1].Any(char.IsControl) ||
                    !dimensoes.TryAdd(kv[0],kv[1]) || dimensoes.Count>10) return null;
            }
        return new(p[0],p[1],p[2],periodo,dimensoes);
    }
}
