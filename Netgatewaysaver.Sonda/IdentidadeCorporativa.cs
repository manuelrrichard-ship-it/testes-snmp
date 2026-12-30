using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Netgatewaysaver.Sonda;

internal sealed record RegraCorporativa(string Perfil,string? Pop=null,string? Sensor=null,string? Identidade=null,string? Grupo=null)
{
    private static bool Texto(string? s)=>s is {Length:>=1 and <=2048}&&!s.Any(char.IsControl);
    internal static void Validar(RegraCorporativa[] regras)
    {
        if(regras is not {Length:>=1 and <=256}||regras.Any(r=>r==null||r.Perfil=="entrada"||
            !ApiDeOperacao.EscopoValido(r.Perfil,r.Pop,r.Sensor)||(r.Identidade==null)==(r.Grupo==null)||
            r.Identidade!=null&&!Texto(r.Identidade)||r.Grupo!=null&&!Texto(r.Grupo)))throw new InvalidDataException("Regras corporativas inválidas.");
    }
    internal static ApiDeOperacao.Chave? Resolver(RegraCorporativa[] regras,string tipo,string emissor,string id,
        IEnumerable<string> grupos,DateTimeOffset ate,StringComparer comparador)
    {
        var conjunto=grupos.ToHashSet(comparador);
        var encontrados=regras.Where(r=>r.Identidade!=null?comparador.Equals(r.Identidade,id):conjunto.Contains(r.Grupo!)).ToArray();
        if(encontrados.Length!=1||ate<=DateTimeOffset.UtcNow)return null;
        var regra=encontrados[0];
        string codigo=tipo+"-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(emissor+"\n"+id)));
        return new(codigo,regra.Perfil,ate,regra.Pop,regra.Sensor);
    }
}

internal sealed class IdentidadeCorporativa : IDisposable
{
    private sealed record Configuracao(string Portal,ConfiguracaoLdap? Ldap=null,ConfiguracaoSaml? Saml=null);
    private sealed record Login(string Usuario,string Senha);
    private sealed record Sessao(ApiDeOperacao.Chave Chave,IPAddress Ip);
    private sealed record Pendente(string Id,string Cookie,IPAddress Ip,DateTimeOffset Ate);
    private readonly Uri portal;
    private readonly IdentidadeLdap? ldap;
    private readonly IdentidadeSaml? saml;
    private readonly object trava=new();
    private readonly Dictionary<string,Sessao> sessoes=new(StringComparer.Ordinal);
    private readonly Dictionary<string,Pendente> pendentes=new(StringComparer.Ordinal);
    private readonly Dictionary<IPAddress,(int N,DateTimeOffset Ate)> tentativas=new();
    private const string CookieSessao="__Host-ngs-corp",CookieSaml="__Host-ngs-saml";
    internal int Porta=>portal.Port;
    private IdentidadeCorporativa(Uri portal,IdentidadeLdap? ldap,IdentidadeSaml? saml)
    {this.portal=portal;this.ldap=ldap;this.saml=saml;}
    internal static IdentidadeCorporativa? Abrir()
    {
        var arq=Environment.GetEnvironmentVariable("NGS_API_CORPORATIVO_CONFIG");
        if(string.IsNullOrWhiteSpace(arq))return null;
        if(new FileInfo(arq).Length>262144)throw new InvalidDataException();
        var c=JsonSerializer.Deserialize<Configuracao>(File.ReadAllBytes(arq),PlanoDeColeta.Json)??throw new InvalidDataException();
        if(!Uri.TryCreate(c.Portal,UriKind.Absolute,out var u)||u.Scheme!="https"||u.UserInfo!=""||
            u.Query!=""||u.Fragment!=""||u.AbsolutePath!="/"||c.Ldap==null&&c.Saml==null)throw new InvalidDataException("Portal corporativo inválido.");
        var ldap=c.Ldap==null?null:IdentidadeLdap.Criar(c.Ldap);
        return new(u,ldap,c.Saml==null?null:IdentidadeSaml.Criar(c.Saml,u));
    }
    private static string Aleatorio()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static bool Hex(string? s)=>s is {Length:64}&&s.All(char.IsAsciiHexDigit);
    private static CookieOptions Cookie(SameSiteMode modo,TimeSpan? vida=null)=>new()
    {HttpOnly=true,Secure=true,SameSite=modo,Path="/",MaxAge=vida,IsEssential=true};
    private bool Host(HttpRequest req)=>string.Equals(req.Host.Value,portal.Authority,StringComparison.OrdinalIgnoreCase);
    private bool Origem(HttpRequest req)=>string.Equals(req.Headers.Origin.ToString(),portal.GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase);
    private static bool Portal(HttpRequest req)=>req.Headers["X-NGS-Portal"].ToString()=="1";
    internal bool RetornoSaml(HttpRequest req)=>saml!=null&&Host(req)&&req.Method=="POST"&&req.Path.Value=="/corporativo/saml/retorno"&&saml.Origem(req);
    private void Expurgar()
    {
        var agora=DateTimeOffset.UtcNow;
        foreach(var k in sessoes.Where(x=>x.Value.Chave.Ate<=agora).Select(x=>x.Key).ToArray())sessoes.Remove(k);
        foreach(var k in pendentes.Where(x=>x.Value.Ate<=agora).Select(x=>x.Key).ToArray())pendentes.Remove(k);
        foreach(var k in tentativas.Where(x=>x.Value.Ate<=agora).Select(x=>x.Key).ToArray())tentativas.Remove(k);
    }
    private void Sair(HttpContext ctx)
    {
        lock(trava)
        {
            if(ctx.Request.Cookies[CookieSessao] is {} s)sessoes.Remove(s);
            if(ctx.Request.Cookies[CookieSaml] is {} p)
                foreach(var k in pendentes.Where(x=>x.Value.Cookie==p).Select(x=>x.Key).ToArray())pendentes.Remove(k);
        }
        ctx.Response.Cookies.Delete(CookieSessao,Cookie(SameSiteMode.Strict));
        ctx.Response.Cookies.Delete(CookieSaml,Cookie(SameSiteMode.None));
    }
    private bool Entrar(HttpContext ctx,IPAddress ip,ApiDeOperacao.Chave chave)
    {
        Sair(ctx);string novo=Aleatorio();
        lock(trava)
        {
            Expurgar();
            if(chave.Ate<=DateTimeOffset.UtcNow||sessoes.Count>=256||sessoes.Values.Count(x=>x.Ip.Equals(ip))>=32)return false;
            sessoes.Add(novo,new(chave,ip));
        }
        ctx.Response.Cookies.Append(CookieSessao,novo,Cookie(SameSiteMode.Strict,chave.Ate-DateTimeOffset.UtcNow));
        return true;
    }
    internal ApiDeOperacao.Chave? Autorizar(HttpContext ctx,IPAddress ip)
    {
        if(!Host(ctx.Request)||!Portal(ctx.Request)||ctx.Request.Method!="GET"&&!Origem(ctx.Request))return null;
        var s=ctx.Request.Cookies[CookieSessao];if(!Hex(s))return null;
        lock(trava){Expurgar();return sessoes.TryGetValue(s!,out var sessao)&&sessao.Ip.Equals(ip)?sessao.Chave:null;}
    }
    private bool PermitirTentativa(IPAddress ip)
    {
        lock(trava)
        {
            Expurgar();
            if(tentativas.Count>=256&&!tentativas.ContainsKey(ip))return false;
            var anterior=tentativas.GetValueOrDefault(ip);
            if(anterior.N>=5)return false;
            tentativas[ip]=(anterior.N+1,anterior.N==0?DateTimeOffset.UtcNow.AddMinutes(2):anterior.Ate);
            return true;
        }
    }
    internal async Task ProcessarAsync(HttpContext ctx,IPAddress ip,CancellationToken ct)
    {
        var req=ctx.Request;var res=ctx.Response;
        if(!Host(req)){res.StatusCode=403;return;}
        if(RetornoSaml(req))
        {
            try
            {
                var limite=ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if(limite is {IsReadOnly:false})limite.MaxRequestBodySize=262144;
                if(!req.HasFormContentType||req.ContentType?.Split(';')[0]!="application/x-www-form-urlencoded")throw new InvalidDataException();
                var f=await req.ReadFormAsync(ct);
                var estado=f["RelayState"].Count==1?f["RelayState"][0]:null;
                var resposta=f["SAMLResponse"].Count==1?f["SAMLResponse"][0]:null;
                var cookie=req.Cookies[CookieSaml];Pendente? p=null;
                lock(trava)
                {
                    Expurgar();
                    if(Hex(estado)&&Hex(cookie)&&pendentes.TryGetValue(estado!,out var c)&&c.Cookie==cookie&&c.Ip.Equals(ip))
                    {p=c;pendentes.Remove(estado!);}
                }
                if(p==null||resposta==null)throw new InvalidDataException();
                var chave=saml!.Validar(resposta,p.Id);
                if(chave==null||!Entrar(ctx,ip,chave))throw new InvalidDataException();
                res.Redirect("/");return;
            }
            catch(Exception e) when(e is not OutOfMemoryException)
            {res.Redirect("/?corporativo=erro");return;}
        }
        if(req.Method=="GET"&&req.Path.Value=="/corporativo/saml/metadados"&&saml!=null)
        {
            res.ContentType="application/samlmetadata+xml; charset=utf-8";
            await res.WriteAsync(saml.Metadados(),ct);return;
        }
        if(!Portal(req)){res.StatusCode=403;return;}
        if(req.Method=="GET"&&req.Path.Value=="/corporativo/estado")
        {await res.WriteAsJsonAsync(new{ldap=ldap!=null,saml=saml!=null,conectado=Autorizar(ctx,ip)!=null},ct);return;}
        if(req.Method!="POST"||!Origem(req)){res.StatusCode=403;return;}
        if(req.Path.Value=="/corporativo/sair"){Sair(ctx);res.StatusCode=204;return;}
        if(req.Path.Value=="/corporativo/ldap"&&ldap!=null)
        {
            if(!PermitirTentativa(ip)){res.StatusCode=429;return;}
            Sair(ctx);
            try
            {
                if(!req.HasJsonContentType())throw new InvalidDataException();
                var login=await req.ReadFromJsonAsync<Login>(PlanoDeColeta.Json,ct);
                var chave=login==null||login.Usuario==null||login.Senha==null?null:await ldap.AutorizarAsync(login.Usuario,login.Senha,ct);
                res.StatusCode=chave!=null&&Entrar(ctx,ip,chave)?204:401;
            }
            catch(Exception e) when(e is not OutOfMemoryException){res.StatusCode=401;}
            return;
        }
        if(req.Path.Value=="/corporativo/saml/iniciar"&&saml!=null)
        {
            Sair(ctx);
            string estado=Aleatorio(),cookie=Aleatorio(),id="_"+Aleatorio();
            lock(trava)
            {
                Expurgar();
                if(pendentes.Count>=128||pendentes.Values.Count(x=>x.Ip.Equals(ip))>=16){res.StatusCode=429;return;}
                pendentes.Add(estado,new(id,cookie,ip,DateTimeOffset.UtcNow.AddMinutes(5)));
            }
            res.Cookies.Append(CookieSaml,cookie,Cookie(SameSiteMode.None,TimeSpan.FromMinutes(5)));
            await res.WriteAsJsonAsync(new {url=saml.Iniciar(id,estado)},ct);return;
        }
        res.StatusCode=404;
    }
    public void Dispose()=>saml?.Dispose();
}
