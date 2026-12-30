using System.Net.Http;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Services.Notificacoes;

namespace Netgatewaysaver.Sonda;

internal sealed class OAuthDeEmail
{
    private static readonly HttpClient http=new(new SocketsHttpHandler
    {
        AllowAutoRedirect=false,UseCookies=false,UseProxy=false,MaxConnectionsPerServer=4,
        PooledConnectionLifetime=TimeSpan.FromMinutes(3),
        SslOptions=new() { CertificateRevocationCheckMode=System.Security.Cryptography.X509Certificates.X509RevocationMode.Online }
    }) { Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=65536 };

    private readonly string cliente,segredo,provedor;
    private readonly Uri endpoint;
    private readonly string? refresh;
    private sealed record Sessao(string Token,DateTimeOffset Expira);
    private Sessao? cache;
    private readonly SemaphoreSlim renovar=new(1,1);

    internal string Usuario { get; }
    internal string Host(string protocolo)=>(provedor,protocolo) switch
    {
        ("exchange","smtp")=>"smtp.office365.com",
        ("exchange","imap" or "pop")=>"outlook.office365.com",
        ("gmail","smtp")=>"smtp.gmail.com",
        ("gmail","imap")=>"imap.gmail.com",
        ("gmail","pop")=>"pop.gmail.com",
        _=>throw new InvalidDataException("Protocolo de e-mail inválido.")
    };

    private static string Ler(JsonElement e,string nome,int max)
    {
        if(e.ValueKind!=JsonValueKind.Object || !e.TryGetProperty(nome,out var campo) || campo.ValueKind!=JsonValueKind.String)
            throw new InvalidDataException("Configuração local OAuth2 de e-mail inválida.");
        string? valor=campo.GetString();
        if(string.IsNullOrEmpty(valor) || valor.Length>max || valor.Any(char.IsControl))
            throw new InvalidDataException("Configuração local OAuth2 de e-mail inválida.");
        return valor;
    }

    internal OAuthDeEmail(JsonElement e)
    {
        provedor=Ler(e,"provedor",20);
        Usuario=Ler(e,"usuario",254);
        cliente=Ler(e,"cliente",256);
        segredo=Ler(e,"segredo",1024);
        if(!MailAddress.TryCreate(Usuario,out var endereco) || endereco.Address!=Usuario ||
           !RespostaXoauth2.Valida(Usuario,"x"))throw new InvalidDataException("Conta de e-mail inválida.");
        if(provedor=="exchange")
        {
            if(!Guid.TryParseExact(Ler(e,"tenant",36),"D",out Guid tenant) ||
               !Guid.TryParseExact(cliente,"D",out _))throw new InvalidDataException("Tenant ou cliente inválido.");
            endpoint=new Uri("https://login.microsoftonline.com/"+tenant.ToString("D")+"/oauth2/v2.0/token");
        }
        else if(provedor=="gmail")
        {
            refresh=Ler(e,"refreshToken",4096);
            endpoint=new Uri("https://oauth2.googleapis.com/token");
        }
        else throw new InvalidDataException("Provedor OAuth2 de e-mail não suportado.");
    }

    internal void Vincular(string protocolo,string host,int porta,string? usuario=null)
    {
        if(!string.Equals(Host(protocolo),host,StringComparison.OrdinalIgnoreCase) ||
           porta!=(protocolo=="smtp"?587:protocolo=="imap"?993:995) ||
           usuario!=null && !string.Equals(usuario,Usuario,StringComparison.Ordinal))
            throw new InvalidDataException("Servidor, porta ou conta não correspondem à credencial OAuth2 local.");
    }

    internal void InvalidarToken(string token)
    {
        var atual=Volatile.Read(ref cache);
        if(atual!=null && atual.Token==token)Interlocked.CompareExchange(ref cache,null,atual);
    }

    internal async Task<string> ObterTokenAsync(CancellationToken ct)
    {
        var atual=Volatile.Read(ref cache);
        if(atual!=null && atual.Expira>DateTimeOffset.UtcNow.AddMinutes(1))return atual.Token;
        await renovar.WaitAsync(ct);
        try
        {
            atual=Volatile.Read(ref cache);
            if(atual!=null && atual.Expira>DateTimeOffset.UtcNow.AddMinutes(1))return atual.Token;
            return await RenovarTokenAsync(ct);
        }
        finally {renovar.Release();}
    }

    private async Task<string> RenovarTokenAsync(CancellationToken ct)
    {
        Dictionary<string,string> campos=new(StringComparer.Ordinal)
        {
            ["client_id"]=cliente,["client_secret"]=segredo,
            ["grant_type"]=provedor=="exchange"?"client_credentials":"refresh_token"
        };
        if(provedor=="exchange")campos["scope"]="https://outlook.office365.com/.default";
        else campos["refresh_token"]=refresh!;
        using var formulario=new FormUrlEncodedContent(campos);
        using var resposta=await http.PostAsync(endpoint,formulario,ct);
        if(!resposta.IsSuccessStatusCode)throw new IOException("Provedor OAuth2 de e-mail recusou o token.");
        using var doc=JsonDocument.Parse(await resposta.Content.ReadAsByteArrayAsync(ct),new JsonDocumentOptions{MaxDepth=8});
        var raiz=doc.RootElement;
        string tipo=Ler(raiz,"token_type",32);
        string token=Ler(raiz,"access_token",8192);
        if(!tipo.Equals("Bearer",StringComparison.OrdinalIgnoreCase) || !RespostaXoauth2.Valida(Usuario,token))
            throw new InvalidDataException("Token de e-mail inválido.");
        if(raiz.TryGetProperty("expires_in",out var dura))
        {
            if(!dura.TryGetInt32(out int segundos) || segundos<60)
                throw new InvalidDataException("Token de e-mail com validade insuficiente.");
            Volatile.Write(ref cache,new Sessao(token,DateTimeOffset.UtcNow.AddSeconds(Math.Min(segundos,3600))));
        }
        else Volatile.Write(ref cache,null);
        return token;
    }

    private static async Task<string> LinhaAsync(Stream fluxo,CancellationToken ct)
    {
        using var ms=new MemoryStream();
        byte[] b=new byte[1];
        while(ms.Length<8192)
        {
            await fluxo.ReadExactlyAsync(b,ct);
            if(b[0]==10)
            {
                string texto=Encoding.ASCII.GetString(ms.ToArray());
                if(!texto.EndsWith('\r'))throw new InvalidDataException("Resposta SASL sem CRLF.");
                return texto[..^1];
            }
            ms.WriteByte(b[0]);
        }
        throw new InvalidDataException("Resposta SASL excessiva.");
    }

    private static async Task EscreverAsync(Stream fluxo,string texto,CancellationToken ct)
    {
        await fluxo.WriteAsync(Encoding.ASCII.GetBytes(texto+"\r\n"),ct);
        await fluxo.FlushAsync(ct);
    }

    private static bool Continuacao(string s)=>s=="+" || s.StartsWith("+ ",StringComparison.Ordinal);
    private static bool OkImap(string s,string marca)=>s.Equals(marca+" OK",StringComparison.OrdinalIgnoreCase) ||
        s.StartsWith(marca+" OK ",StringComparison.OrdinalIgnoreCase);
    private static bool OkPop(string s)=>s.Equals("+OK",StringComparison.OrdinalIgnoreCase) ||
        s.StartsWith("+OK ",StringComparison.OrdinalIgnoreCase);

    internal static async Task AutenticarAsync(Stream fluxo,string protocolo,string usuario,string token,CancellationToken ct)
    {
        const string tag="NGSO";
        bool imap=protocolo=="imap";
        if(!imap && protocolo!="pop")throw new InvalidDataException();
        await EscreverAsync(fluxo,imap?tag+" AUTHENTICATE XOAUTH2":"AUTH XOAUTH2",ct);
        string linha=await LinhaAsync(fluxo,ct);
        if(!Continuacao(linha) || linha.Trim()!="+")throw new IOException("Servidor de e-mail não aceitou XOAUTH2.");
        await RespostaXoauth2.EnviarAsync(fluxo,usuario,token,ct);
        linha=await LinhaAsync(fluxo,ct);
        for(int i=0;imap && i<16 && (linha.StartsWith("* CAPABILITY ",StringComparison.OrdinalIgnoreCase) ||
            linha.StartsWith("* OK ",StringComparison.OrdinalIgnoreCase));i++)
            linha=await LinhaAsync(fluxo,ct);
        if(Continuacao(linha))
        {
            await EscreverAsync(fluxo,"",ct);
            await LinhaAsync(fluxo,ct);
            throw new IOException("Autenticação OAuth2 de e-mail recusada.");
        }
        if(imap?!OkImap(linha,tag):!OkPop(linha))throw new IOException("Autenticação OAuth2 de e-mail recusada.");
    }
}
