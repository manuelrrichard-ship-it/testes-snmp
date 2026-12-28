using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace Netgatewaysaver.Sonda;

internal sealed class FluxoFederadoPortal(IdentidadeFederada identidade,Uri autorizacao,Uri retorno,string emissor,string cliente,string escopo)
{
    private const string CookieEstado="__Host-ngs-estado",CookieSessao="__Host-ngs-sessao";
    private sealed record Pendente(string Cookie,string Verificador,IPAddress Ip,DateTimeOffset Ate);
    private sealed record Sessao(string Access,IPAddress Ip,DateTimeOffset Ate);
    private readonly object trava=new();
    private readonly Dictionary<string,Pendente> pendentes=new(StringComparer.Ordinal);
    private readonly Dictionary<string,Sessao> sessoes=new(StringComparer.Ordinal);
    internal int Porta=>retorno.Port;

    private static string Aleatorio()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string B64(byte[] b)=>Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');
    private static bool Hex(string? s)=>s is {Length:64} && s.All(char.IsAsciiHexDigit);
    private static bool Igual(string? a,string b)=>Hex(a)&&CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a!),Encoding.ASCII.GetBytes(b));
    private static CookieOptions Cookie(SameSiteMode mesmo,TimeSpan? duracao=null)=>new()
    {HttpOnly=true,Secure=true,SameSite=mesmo,Path="/",MaxAge=duracao,IsEssential=true};
    private bool Host(HttpRequest req)=>Uri.TryCreate("https://"+req.Host.Value,UriKind.Absolute,out var u) &&
        u.UserInfo=="" && u.AbsolutePath=="/" && u.Query=="" && u.Fragment=="" &&
        string.Equals(u.Authority,retorno.Authority,StringComparison.OrdinalIgnoreCase);
    private bool Origem(HttpRequest req)=>string.Equals(req.Headers.Origin.ToString(),retorno.GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase);
    private static bool Portal(HttpRequest req)=>req.Headers["X-NGS-Portal"].ToString()=="1";
    private void Expurgar(DateTimeOffset agora)
    {
        foreach(var k in pendentes.Where(x=>x.Value.Ate<=agora).Select(x=>x.Key).ToArray())pendentes.Remove(k);
        foreach(var k in sessoes.Where(x=>x.Value.Ate<=agora).Select(x=>x.Key).ToArray())sessoes.Remove(k);
    }

    private void Sair(HttpContext ctx)
    {
        var cookie=ctx.Request.Cookies[CookieSessao];
        var navegador=ctx.Request.Cookies[CookieEstado];
        lock(trava)
        {
            if(Hex(cookie))sessoes.Remove(cookie!);
            if(Hex(navegador))
                foreach(var k in pendentes.Where(x=>Igual(navegador,x.Value.Cookie)).Select(x=>x.Key).ToArray())pendentes.Remove(k);
        }
        ctx.Response.Cookies.Delete(CookieSessao,Cookie(SameSiteMode.Strict));
        ctx.Response.Cookies.Delete(CookieEstado,Cookie(SameSiteMode.Lax));
    }

    private Sessao? Obter(HttpContext ctx,IPAddress ip)
    {
        var cookie=ctx.Request.Cookies[CookieSessao];
        if(!Hex(cookie))return null;
        lock(trava)
        {
            Expurgar(DateTimeOffset.UtcNow);
            return sessoes.TryGetValue(cookie!,out var s)&&s.Ip.Equals(ip)?s:null;
        }
    }

    internal async Task<ApiDeOperacao.Chave?> AutorizarAsync(HttpContext ctx,IPAddress ip,CancellationToken ct)
    {
        if(!Host(ctx.Request)||!Portal(ctx.Request)||ctx.Request.Method!="GET"&&!Origem(ctx.Request))return null;
        var s=Obter(ctx,ip);
        if(s==null)return null;
        var chave=await identidade.AutorizarAsync("Bearer "+s.Access,ct,cliente);
        if(chave==null || s.Ate<=DateTimeOffset.UtcNow)
        {
            Sair(ctx);return null;
        }
        // Logout concorrente invalida sessão mesmo quando a introspecção ainda estava em execução.
        if(!ReferenceEquals(s,Obter(ctx,ip)))return null;
        return chave;
    }

    internal async Task ProcessarAsync(HttpContext ctx,IPAddress ip,CancellationToken ct)
    {
        var req=ctx.Request;var res=ctx.Response;
        if(!Host(req)){res.StatusCode=403;return;}
        if(req.Path.Value=="/oauth/retorno"&&req.Method=="GET")
        {
            await RetornarAsync(ctx,ip,ct);return;
        }
        if(!Portal(req)){res.StatusCode=403;return;}
        if(req.Path.Value=="/oauth/estado"&&req.Method=="GET")
        {
            await res.WriteAsJsonAsync(new {conectado=Obter(ctx,ip)!=null},ct);return;
        }
        if(req.Method!="POST"||!Origem(req)){res.StatusCode=403;return;}
        if(req.Path.Value=="/oauth/sair")
        {Sair(ctx);res.StatusCode=204;return;}
        if(req.Path.Value!="/oauth/iniciar"){res.StatusCode=404;return;}
        Sair(ctx);
        var estado=Aleatorio();var cookie=Aleatorio();var verificador=Aleatorio();
        lock(trava)
        {
            Expurgar(DateTimeOffset.UtcNow);
            if(pendentes.Count>=128 || pendentes.Values.Count(p=>p.Ip.Equals(ip))>=16)
            {res.StatusCode=429;return;}
            pendentes.Add(estado,new(cookie,verificador,ip,DateTimeOffset.UtcNow.AddMinutes(5)));
        }
        res.Cookies.Append(CookieEstado,cookie,Cookie(SameSiteMode.Lax,TimeSpan.FromMinutes(5)));
        var parametros=new Dictionary<string,string>{
            ["response_type"]="code",["response_mode"]="query",["client_id"]=cliente,["redirect_uri"]=retorno.AbsoluteUri,
            ["scope"]="openid "+escopo,["state"]=estado,
            ["code_challenge"]=B64(SHA256.HashData(Encoding.ASCII.GetBytes(verificador))),["code_challenge_method"]="S256"};
        string url=autorizacao.AbsoluteUri+"?"+string.Join("&",parametros.Select(p=>Uri.EscapeDataString(p.Key)+"="+Uri.EscapeDataString(p.Value)));
        await res.WriteAsJsonAsync(new {url},ct);
    }

    private async Task RetornarAsync(HttpContext ctx,IPAddress ip,CancellationToken ct)
    {
        var req=ctx.Request;var res=ctx.Response;
        string? Unico(string k)=>req.Query.TryGetValue(k,out var v)&&v.Count==1?v[0]:null;
        string? estado=Unico("state"),cookie=req.Cookies[CookieEstado];
        Pendente? p=null;
        lock(trava)
        {
            Expurgar(DateTimeOffset.UtcNow);
            if(Hex(estado)&&pendentes.TryGetValue(estado!,out var candidato)&&Igual(cookie,candidato.Cookie)&&candidato.Ip.Equals(ip))
            {p=candidato;pendentes.Remove(estado!);}
        }
        if(p==null){res.Redirect("/?federada=erro");return;}
        res.Cookies.Delete(CookieEstado,Cookie(SameSiteMode.Lax));
        string? codigo=Unico("code");
        if(req.Query.ContainsKey("error") || Unico("iss")!=emissor ||
            codigo is not {Length:>=1 and <=4096} || codigo.Any(c=>c<=32||c>126))
        {res.Redirect("/?federada=erro");return;}
        try
        {
            string? access=await identidade.TrocarCodigoAsync(codigo,p.Verificador,retorno.AbsoluteUri,ct);
            var chave=access==null?null:await identidade.AutorizarAsync("Bearer "+access,ct,cliente);
            if(chave==null || access==null){res.Redirect("/?federada=erro");return;}
            var agora=DateTimeOffset.UtcNow;
            var ate=chave.Ate<agora.AddMinutes(15)?chave.Ate:agora.AddMinutes(15);
            if(ate<=agora){res.Redirect("/?federada=erro");return;}
            var novo=Aleatorio();
            lock(trava)
            {
                Expurgar(agora);
                var anterior=req.Cookies[CookieSessao];
                if(Hex(anterior))sessoes.Remove(anterior!);
                if(sessoes.Count>=256 || sessoes.Values.Count(x=>x.Ip.Equals(ip))>=32)
                {res.Redirect("/?federada=erro");return;}
                sessoes.Add(novo,new(access,ip,ate));
            }
            res.Cookies.Append(CookieSessao,novo,Cookie(SameSiteMode.Strict,ate-agora));
            res.Redirect("/");
        }
        catch(Exception e) when(e is not OutOfMemoryException)
        {res.Redirect("/?federada=erro");}
    }
}
