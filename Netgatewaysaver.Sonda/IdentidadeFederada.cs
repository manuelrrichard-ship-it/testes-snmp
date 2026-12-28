using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Netgatewaysaver.Sonda;

internal sealed class IdentidadeFederada : IDisposable
{
    private sealed record Regra(string Perfil,string? Pop=null,string? Sensor=null,string? Sub=null,string? Grupo=null);
    private sealed record Configuracao(string Endpoint,string Emissor,string Audiencia,string Cliente,string[] ClientesPermitidos,string Escopo,Regra[] Regras, string? EndpointAutorizacao=null,string? EndpointToken=null,string? RetornoPortal=null);
    private readonly Configuracao config;
    private readonly string segredo;
    internal FluxoFederadoPortal? Portal {get;private set;}
    private readonly HttpClient http=new(new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false,MaxConnectionsPerServer=10})
        {Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=65536};

    private IdentidadeFederada(Configuracao config,string segredo)
    {this.config=config;this.segredo=segredo;}

    internal static IdentidadeFederada? Abrir()
    {
        var caminho=Environment.GetEnvironmentVariable("NGS_API_OIDC_CONFIG");
        if(string.IsNullOrWhiteSpace(caminho))return null;
        using var f=File.OpenRead(caminho);
        if(f.Length>262144) throw new InvalidDataException("Configuração federada acima de 256 KiB.");
        var c=JsonSerializer.Deserialize<Configuracao>(f,PlanoDeColeta.Json)??throw new InvalidDataException();
        var senha=Environment.GetEnvironmentVariable("NGS_API_OIDC_SEGREDO");
        static bool Texto(string? valor,int maximo)=>!string.IsNullOrWhiteSpace(valor)&&valor.Length<=maximo&&!valor.Any(char.IsControl);
        static bool Https(string? texto,out Uri uri)
        {
            if(Uri.TryCreate(texto,UriKind.Absolute,out var u) && u.Scheme=="https" && u.UserInfo=="" && u.Fragment=="" && u.Query=="")
            {uri=u;return true;}
            uri=null!;return false;
        }
        if(!Https(c.Endpoint,out var endpoint)||!Https(c.Emissor,out var emissor) ||
            !string.Equals(endpoint.Authority,emissor.Authority,StringComparison.OrdinalIgnoreCase) ||
            !Texto(c.Audiencia,256)||!Texto(c.Cliente,256)||!Texto(c.Escopo,100)||c.Escopo.Any(char.IsWhiteSpace) ||
            c.ClientesPermitidos is not {Length:>=1 and <=32} || c.ClientesPermitidos.Any(x=>!Texto(x,256)) ||
            !Texto(senha,2048) || c.Regras is not {Length:>=1 and <=256} ||
            c.Regras.Any(r=>r==null || r.Perfil=="entrada" || !ApiDeOperacao.EscopoValido(r.Perfil,r.Pop,r.Sensor) ||
                (r.Sub==null)==(r.Grupo==null) || r.Sub!=null&&!Texto(r.Sub,256) || r.Grupo!=null&&!Texto(r.Grupo,256)))
            throw new InvalidDataException("Confira emissor, introspecção, público e regras de identidade.");
        var identidade=new IdentidadeFederada(c,senha!);
        if(c.EndpointAutorizacao!=null || c.EndpointToken!=null || c.RetornoPortal!=null)
        {
            if(!Https(c.EndpointAutorizacao,out var autorizacao)||!Https(c.EndpointToken,out var troca)||
                !Https(c.RetornoPortal,out var retorno)||retorno.AbsolutePath!="/oauth/retorno" ||
                !string.Equals(autorizacao.Authority,emissor.Authority,StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(troca.Authority,emissor.Authority,StringComparison.OrdinalIgnoreCase) ||
                !c.ClientesPermitidos.Contains(c.Cliente,StringComparer.Ordinal)||c.Escopo=="openid")
            {identidade.Dispose();throw new InvalidDataException("Configuração inválida do fluxo interativo: endpoints, retorno exato, escopo ou cliente.");}
            identidade.Portal=new FluxoFederadoPortal(identidade,autorizacao,retorno,c.Emissor,c.Cliente,c.Escopo);
        }
        return identidade;
    }

    internal async Task<ApiDeOperacao.Chave?> AutorizarAsync(string entrada,CancellationToken ct,string? clienteObrigatorio=null)
    {
        if(!entrada.StartsWith("Bearer ",StringComparison.Ordinal)||entrada.Length is <20 or >8192)return null;
        string token=entrada[7..];
        if(token.Any(c=>c<=32||c>126))return null;
        using var pedido=new HttpRequestMessage(HttpMethod.Post,config.Endpoint);
        pedido.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        pedido.Headers.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(
            WebUtility.UrlEncode(config.Cliente)+":"+WebUtility.UrlEncode(segredo))));
        pedido.Content=new FormUrlEncodedContent(new Dictionary<string,string>{{"token",token},{"token_type_hint","access_token"}});
        using var resposta=await http.SendAsync(pedido,ct);
        if(!resposta.IsSuccessStatusCode || resposta.Content.Headers.ContentType?.MediaType!="application/json")return null;
        using var json=JsonDocument.Parse(await resposta.Content.ReadAsByteArrayAsync(ct));
        var r=json.RootElement;
        if(r.ValueKind!=JsonValueKind.Object)return null;
        string? Texto(string k)=>r.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
        if(!r.TryGetProperty("active",out var ativo)||ativo.ValueKind!=JsonValueKind.True ||
            Texto("iss")!=config.Emissor || !string.Equals(Texto("token_type"),"Bearer",StringComparison.OrdinalIgnoreCase) ||
            !config.ClientesPermitidos.Contains(Texto("client_id"),StringComparer.Ordinal) ||
            clienteObrigatorio!=null && Texto("client_id")!=clienteObrigatorio ||
            !r.TryGetProperty("exp",out var exp)||exp.ValueKind!=JsonValueKind.Number||!exp.TryGetInt64(out var expiracao))return null;
        long agora=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if(expiracao<=agora || expiracao>253402300799L ||
            r.TryGetProperty("nbf",out var nbf) && (nbf.ValueKind!=JsonValueKind.Number||!nbf.TryGetInt64(out var antes)||antes>agora))return null;
        if(!r.TryGetProperty("aud",out var aud) ||
            !(aud.ValueKind==JsonValueKind.String&&aud.GetString()==config.Audiencia ||
              aud.ValueKind==JsonValueKind.Array&&aud.EnumerateArray().Any(a=>a.ValueKind==JsonValueKind.String&&a.GetString()==config.Audiencia)))return null;
        if(!(Texto("scope")??"").Split(' ',StringSplitOptions.RemoveEmptyEntries).Contains(config.Escopo,StringComparer.Ordinal))return null;
        var sub=Texto("sub");
        if(string.IsNullOrWhiteSpace(sub)||sub.Length>256||sub.Any(char.IsControl))return null;
        HashSet<string?> grupos=r.TryGetProperty("groups",out var g)&&g.ValueKind==JsonValueKind.Array&&g.GetArrayLength()<=128?
            g.EnumerateArray().Where(x=>x.ValueKind==JsonValueKind.String).Select(x=>x.GetString()).ToHashSet(StringComparer.Ordinal):new HashSet<string?>(StringComparer.Ordinal);
        var regras=config.Regras.Where(x=>x.Sub!=null?x.Sub==sub:grupos.Contains(x.Grupo)).ToArray();
        if(regras.Length!=1)return null;
        var regra=regras[0];
        string id="oidc-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config.Emissor+"\n"+sub)));
        return new(id,"",regra.Perfil,DateTimeOffset.FromUnixTimeSeconds(expiracao),regra.Pop,regra.Sensor);
    }

    internal async Task<string?> TrocarCodigoAsync(string codigo,string verificador,string retorno,CancellationToken ct)
    {
        if(config.EndpointToken==null)return null;
        using var pedido=new HttpRequestMessage(HttpMethod.Post,config.EndpointToken);
        pedido.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        pedido.Headers.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(
            WebUtility.UrlEncode(config.Cliente)+":"+WebUtility.UrlEncode(segredo))));
        pedido.Content=new FormUrlEncodedContent(new Dictionary<string,string>{
            ["grant_type"]="authorization_code",["code"]=codigo,["code_verifier"]=verificador,["redirect_uri"]=retorno});
        using var resposta=await http.SendAsync(pedido,ct);
        if(!resposta.IsSuccessStatusCode||resposta.Content.Headers.ContentType?.MediaType!="application/json")return null;
        using var json=JsonDocument.Parse(await resposta.Content.ReadAsByteArrayAsync(ct));
        var r=json.RootElement;
        if(r.ValueKind!=JsonValueKind.Object || !r.TryGetProperty("token_type",out var tipo)||tipo.ValueKind!=JsonValueKind.String||
            !string.Equals(tipo.GetString(),"Bearer",StringComparison.OrdinalIgnoreCase) ||
            !r.TryGetProperty("access_token",out var access)||access.ValueKind!=JsonValueKind.String)return null;
        var valor=access.GetString();
        // ID token e refresh token não são utilizados como credencial.
        return valor is {Length:>=13 and <=8185} && valor.All(c=>c>32&&c<127)?valor:null;
    }

    public void Dispose()=>http.Dispose();
}
