using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal sealed class ColetorCorporativo
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,(string Token,DateTimeOffset Ate)> tokens=new();
    private static string Texto(JsonElement j,string chave,int max=4096)
    {
        var v=j.GetProperty(chave).GetString();
        if(string.IsNullOrWhiteSpace(v)||v.Length>max||v.Any(char.IsControl))throw new InvalidDataException("Campo de API ausente ou inválido.");
        return v;
    }
    private static string Esc(string s)=>Uri.EscapeDataString(s);
    private static double Numero(JsonElement j,string chave)
    {
        var v=j.GetProperty(chave).GetDouble();return double.IsFinite(v)&&v>=0?v:throw new InvalidDataException();
    }
    private static JsonElement Unico(JsonElement j)=>j.ValueKind==JsonValueKind.Array&&j.GetArrayLength()==1?j[0]:throw new InvalidDataException("Recurso ausente ou ambíguo.");
    private static string Raiz(string s)=>new Uri(s,UriKind.Absolute).GetLeftPart(UriPartial.Authority);
    private static string ApiVersion(JsonElement j)
    {
        var s=Texto(j,"apiVersion",32);
        if(!Regex.IsMatch(s,@"\A1\.[0-9]{1,2}-rev[0-9]{1,2}\z"))throw new InvalidDataException();
        return s;
    }
    private async Task<string> TokenAsync(HttpClient http,Medicao m,JsonElement c,string segredo,CancellationToken ct)
    {
        string chave=m.Tipo.Split('.')[0]+":"+m.Alvo+":"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(segredo)));
        if(tokens.TryGetValue(chave,out var atual)&&atual.Ate>DateTimeOffset.UtcNow.AddMinutes(1))return atual.Token;
        string url;Dictionary<string,string> campos;
        bool veeam=m.Tipo.StartsWith("veeam.",StringComparison.Ordinal);
        if(veeam)
        {
            url=Raiz(m.Alvo)+"/api/oauth2/token";
            campos=new(){["grant_type"]="password",["username"]=Texto(c,"usuario",256),["password"]=Texto(c,"senha")};
        }
        else
        {
            if(!Guid.TryParseExact(Texto(c,"tenantId",36),"D",out var tenant)||tenant!=Guid.Parse(m.Alvo)||
                !Guid.TryParseExact(Texto(c,"clientId",36),"D",out var app))throw new InvalidDataException("Tenant diferente da credencial.");
            url=$"https://login.microsoftonline.com/{tenant:D}/oauth2/v2.0/token";
            campos=new(){["grant_type"]="client_credentials",["client_id"]=app.ToString("D"),["client_secret"]=Texto(c,"clientSecret"),["scope"]="https://graph.microsoft.com/.default"};
        }
        using var req=new HttpRequestMessage(HttpMethod.Post,url);
        if(veeam)req.Headers.Add("x-api-version",ApiVersion(c));
        req.Content=new FormUrlEncodedContent(campos);
        using var r=await http.SendAsync(req,ct);r.EnsureSuccessStatusCode();
        using var j=JsonDocument.Parse(await r.Content.ReadAsByteArrayAsync(ct));
        string token=Texto(j.RootElement,"access_token",16384);
        if(token.Any(x=>x<=32||x>126))throw new InvalidDataException();
        int segundos=j.RootElement.GetProperty("expires_in").GetInt32();
        if(segundos<=0)throw new InvalidDataException();
        if(tokens.Count>=256)tokens.Clear();
        tokens[chave]=(token,DateTimeOffset.UtcNow.AddSeconds(Math.Min(segundos,3600)));
        return token;
    }
    internal async Task<(double,string)> MedirAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        if(!CatalogoCorporativo.Validar(m))throw new InvalidDataException();
        string segredo=m.Credencial();
        using var config=JsonDocument.Parse(segredo,new JsonDocumentOptions{MaxDepth=8});
        var c=config.RootElement;
        string familia=m.Tipo.Split('.')[0],url;
        AuthenticationHeaderValue? auth=null;
        if(familia=="meraki")
        {
            if(Texto(c,"organizacao",24)!=m.Alvo)throw new InvalidDataException("Organização não autorizada.");
            url="https://api.meraki.com/api/v1/organizations/"+m.Alvo+"/devices/availabilities?perPage=3&serials%5B%5D="+Esc(m.Campo);
            auth=new("Bearer",Texto(c,"apiKey",256));
        }
        else if(familia=="m365")
        {
            url="https://graph.microsoft.com/v1.0/admin/serviceAnnouncement/healthOverviews?$select=service,status";
            auth=new("Bearer",await TokenAsync(http,m,c,segredo,ct));
        }
        else
        {
            if(Raiz(Texto(c,"origem",1024))!=Raiz(m.Alvo)||!CatalogoCorporativo.RaizHttps(Texto(c,"origem",1024)))
                throw new InvalidDataException("Origem não autorizada pela credencial.");
            if(familia=="veeam")
            {
                url=Raiz(m.Alvo)+"/api/v1/jobs/states?limit=2&idFilter="+Esc(m.Campo);
                auth=new("Bearer",await TokenAsync(http,m,c,segredo,ct));
            }
            else
            {
                string usuario=Texto(c,"usuario",256);
                if(usuario.Contains(':'))throw new InvalidDataException();
                url=Raiz(m.Alvo)+"/api/storage/volumes/"+Esc(m.Campo)+"?fields=uuid,state,space";
                auth=new("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(usuario+":"+Texto(c,"senha"))));
            }
        }
        using var req=new HttpRequestMessage(HttpMethod.Get,url);
        req.Headers.Authorization=auth;
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if(familia=="veeam")req.Headers.Add("x-api-version",ApiVersion(c));
        using var r=await http.SendAsync(req,ct);
        r.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await r.Content.ReadAsByteArrayAsync(ct));
        var raiz=doc.RootElement;
        switch(familia)
        {
            case "meraki":
            {
                var l=Unico(raiz);
                if(Texto(l,"serial",32)!=m.Campo||r.Headers.TryGetValues("Link",out var links)&&links.Any(x=>x.Contains("rel=\"next\"",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException();
                string status=Texto(l,"status",64);
                int estado=status switch{"online"=>0,"alerting"=>1,"offline"=>2,"dormant"=>3,_=>throw new InvalidDataException("Estado Meraki desconhecido.")};
                return m.Tipo=="meraki.online"?(estado==0?1:0,"estado"):(estado,"estado");
            }
            case "m365":
            {
                if(raiz.TryGetProperty("@odata.nextLink",out _))throw new InvalidDataException("Resposta paginada, consulta incompleta.");
                var servicos=raiz.GetProperty("value").EnumerateArray().Where(x=>Texto(x,"service",128)==m.Campo).ToArray();
                if(servicos.Length!=1)throw new InvalidDataException("Serviço Microsoft 365 não encontrado.");
                int estado=Texto(servicos[0],"status",64) switch
                {
                    "serviceOperational"=>0,"serviceDegradation"=>1,"serviceInterruption"=>2,
                    "investigating" or "restoringService" or "verifyingService" or "extendedRecovery" or "confirmed" or "reported" or "investigationSuspended"=>3,
                    "serviceRestored" or "postIncidentReviewPublished" or "resolved" or "falsePositive" or "mitigatedExternal" or "mitigated" or "resolvedExternal"=>4,
                    _=>throw new InvalidDataException("Estado Microsoft 365 desconhecido.")
                };
                return m.Tipo=="m365.operacional"?(estado==0?1:0,"estado"):(estado,"estado");
            }
            case "netapp":
            {
                if(Guid.Parse(Texto(raiz,"uuid",36))!=Guid.Parse(m.Campo))throw new InvalidDataException();
                if(m.Tipo=="netapp.volume.online")return (Texto(raiz,"state",64)=="online"?1:0,"estado");
                var espaco=raiz.GetProperty("space");
                return m.Tipo switch
                {
                    "netapp.volume.usado"=>(Numero(espaco,"used"),"bytes"),
                    "netapp.volume.livre"=>(Numero(espaco,"available"),"bytes"),
                    "netapp.volume.total"=>(Numero(espaco,"size"),"bytes"),
                    "netapp.volume.percentual"=>(Numero(espaco,"percent_used"),"%"),
                    "netapp.volume.footprint"=>(Numero(espaco,"total_footprint"),"bytes"),
                    _=>throw new InvalidDataException()
                };
            }
            case "veeam":
            {
                var j=Unico(raiz.GetProperty("data"));
                if(Guid.Parse(Texto(j,"id",36))!=Guid.Parse(m.Campo))throw new InvalidDataException();
                if(m.Tipo=="veeam.job.resultado")return (Texto(j,"lastResult",32) switch
                {"Success"=>0,"Warning"=>1,"Failed"=>2,"None"=>3,_=>throw new InvalidDataException()},"estado");
                if(m.Tipo=="veeam.job.rodando")return (Texto(j,"status",32)=="Running"?1:0,"estado");
                if(m.Tipo=="veeam.job.objetos")return (Numero(j,"objectsCount"),"objetos");
                if(m.Tipo=="veeam.job.idade")
                {
                    if(!DateTimeOffset.TryParse(Texto(j,"lastRun",64),System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None,out var t)||t.Year<2000||t>DateTimeOffset.UtcNow)throw new InvalidDataException();
                    return ((DateTimeOffset.UtcNow-t).TotalHours,"h");
                }
                throw new InvalidDataException();
            }
            default:throw new InvalidDataException();
        }
    }
}
