using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Netgatewaysaver.Services.Notificacoes;

namespace Netgatewaysaver.Noc;

internal sealed record DestinoPushMovel(string Nome,string Provedor,string Token,string Credencial,
    string? Projeto=null,string? EquipeApple=null,string? ChaveApple=null,string? Ambiente=null);

internal sealed class CanalPushMovel : ICanalDeNotificacao,IDisposable
{
    private const string OAuth="https://oauth2.googleapis.com/token",TopicoApple="br.net.netgatewaysaver.plantao";
    private readonly DestinoPushMovel destino;
    private readonly HttpClient http=new(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false,UseProxy=false,ConnectTimeout=TimeSpan.FromSeconds(8)})
        {Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=65536};
    private readonly RSA? rsa;
    private readonly ECDsa? ec;
    private readonly string? email,kid;
    private string? credencialTemporaria;
    private DateTimeOffset expira;
    private readonly SemaphoreSlim trava=new(1,1);
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){AllowDuplicateProperties=false,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=8};

    internal static DestinoPushMovel[] AbrirDestinos(string arquivo)
    {
        if(!Path.IsPathFullyQualified(arquivo)||new FileInfo(arquivo).Length>131072)throw new InvalidDataException("Configuração push inválida.");
        var itens=JsonSerializer.Deserialize<DestinoPushMovel[]>(File.ReadAllBytes(arquivo),Json);
        if(itens is not {Length:>=1 and <=32}||itens.Any(d=>d==null||!Regex.IsMatch(d.Nome??"",@"\Apush-[a-z0-9][a-z0-9-]{0,31}\z"))||
            itens.DistinctBy(d=>d.Nome).Count()!=itens.Length||itens.DistinctBy(d=>d.Provedor+"|"+d.Token).Count()!=itens.Length)
            throw new InvalidDataException("Destinos push inválidos ou duplicados.");
        return itens;
    }

    private static string Texto(JsonElement d,string nome,int max)
    {
        var v=d.GetProperty(nome).GetString();
        if(string.IsNullOrWhiteSpace(v)||v.Length>max)throw new InvalidDataException("Credencial push inválida.");
        return v;
    }
    private static bool IdApple(string? s)=>s!=null&&Regex.IsMatch(s,@"\A[A-Z0-9]{10}\z");
    private static bool Projeto(string? s)=>s!=null&&Regex.IsMatch(s,@"\A[a-z][a-z0-9-]{4,28}[a-z0-9]\z");
    private static string B64(byte[] b)=>Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');
    private static string BaseJwt(object cab,object corpo)=>B64(JsonSerializer.SerializeToUtf8Bytes(cab))+"."+B64(JsonSerializer.SerializeToUtf8Bytes(corpo));

    internal CanalPushMovel(DestinoPushMovel d)
    {
        destino=d;
        try
        {
            if(d.Token==null||d.Credencial==null||!Path.IsPathFullyQualified(d.Credencial)||new FileInfo(d.Credencial).Length>65536)
                throw new InvalidDataException("Credencial push inválida.");
            if(d.Provedor=="fcm")
            {
                if(!Projeto(d.Projeto)||d.EquipeApple!=null||d.ChaveApple!=null||d.Ambiente!=null||
                    !Regex.IsMatch(d.Token,@"\A[A-Za-z0-9_:\-]{32,4096}\z"))throw new InvalidDataException();
                using var doc=JsonDocument.Parse(File.ReadAllBytes(d.Credencial),new JsonDocumentOptions{MaxDepth=8});
                var a=doc.RootElement;
                if(Texto(a,"type",64)!="service_account"||Texto(a,"project_id",64)!=d.Projeto)throw new InvalidDataException("Conta FCM de outro projeto.");
                email=Texto(a,"client_email",254);kid=Texto(a,"private_key_id",128);
                rsa=RSA.Create();rsa.ImportFromPem(Texto(a,"private_key",16384));
                if(rsa.KeySize is <2048 or >8192)throw new InvalidDataException();
            }
            else if(d.Provedor=="apns")
            {
                if(d.Projeto!=null||!IdApple(d.EquipeApple)||!IdApple(d.ChaveApple)||d.Ambiente is not ("producao" or "sandbox")||
                    !Regex.IsMatch(d.Token,@"\A(?:[A-Fa-f0-9]{2}){16,128}\z"))throw new InvalidDataException();
                ec=ECDsa.Create();ec.ImportFromPem(File.ReadAllText(d.Credencial));
                if(ec.KeySize!=256||ec.ExportParameters(false).Curve.Oid.Value!="1.2.840.10045.3.1.7")throw new InvalidDataException("Chave APNs deve ser P-256.");
            }
            else throw new InvalidDataException("Provedor push desconhecido.");
        }
        catch{Dispose();throw;}
    }

    private async Task<string> CredencialAsync(CancellationToken ct)
    {
        await trava.WaitAsync(ct);
        try
        {
            if(credencialTemporaria!=null&&expira>DateTimeOffset.UtcNow.AddMinutes(2))return credencialTemporaria;
            long agora=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if(destino.Provedor=="apns")
            {
                string msg=BaseJwt(new {alg="ES256",kid=destino.ChaveApple},new {iss=destino.EquipeApple,iat=agora});
                credencialTemporaria=msg+"."+B64(ec!.SignData(Encoding.ASCII.GetBytes(msg),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
                expira=DateTimeOffset.UtcNow.AddMinutes(50);
            }
            else
            {
                string msg=BaseJwt(new {alg="RS256",typ="JWT",kid},new {iss=email,scope="https://www.googleapis.com/auth/firebase.messaging",aud=OAuth,iat=agora,exp=agora+600});
                string jwt=msg+"."+B64(rsa!.SignData(Encoding.ASCII.GetBytes(msg),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
                using var form=new FormUrlEncodedContent(new Dictionary<string,string>{{"grant_type","urn:ietf:params:oauth:grant-type:jwt-bearer"},{"assertion",jwt}});
                using var res=await http.PostAsync(OAuth,form,ct);res.EnsureSuccessStatusCode();
                using var json=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
                string token=Texto(json.RootElement,"access_token",16384);
                int segundos=json.RootElement.GetProperty("expires_in").GetInt32();
                if(token.Any(c=>c<=32||c>126)||segundos<=0)throw new InvalidDataException();
                credencialTemporaria=token;expira=DateTimeOffset.UtcNow.AddSeconds(Math.Min(segundos,3600));
            }
            return credencialTemporaria!;
        }
        finally{trava.Release();}
    }

    public async Task EnviarAsync(NotificacaoOperacional aviso,CancellationToken cancellationToken=default)
    {
        if(aviso.Simulada||aviso.CriadaEmUtc<DateTimeOffset.UtcNow.AddMinutes(-30))throw new InvalidDataException("Notificação push simulada ou vencida.");
        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);prazo.CancelAfter(TimeSpan.FromSeconds(30));
        var ct=prazo.Token;
        var autorizacao=await CredencialAsync(ct);
        const string titulo="NGS Plantão",corpo="Há uma notificação operacional. Abra o aplicativo e autentique-se para consultar.";
        int ttl=300;
        bool critico=aviso.Severidade==SeveridadeDeNotificacao.Critica;
        using var req=new HttpRequestMessage(HttpMethod.Post,destino.Provedor=="fcm"?
            "https://fcm.googleapis.com/v1/projects/"+destino.Projeto+"/messages:send":
            "https://"+(destino.Ambiente=="sandbox"?"api.sandbox.push.apple.com":"api.push.apple.com")+"/3/device/"+destino.Token.ToLowerInvariant());
        req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",autorizacao);
        if(destino.Provedor=="fcm")
        {
            req.Content=JsonContent.Create(new {message=new {token=destino.Token,notification=new {title=titulo,body=corpo},
                android=new {priority=critico?"HIGH":"NORMAL",ttl=ttl.ToString(CultureInfo.InvariantCulture)+"s",notification=new {channel_id="ngs-plantao",visibility="PRIVATE"}}}});
        }
        else
        {
            req.Version=HttpVersion.Version20;req.VersionPolicy=HttpVersionPolicy.RequestVersionExact;
            req.Headers.Add("apns-topic",TopicoApple);req.Headers.Add("apns-push-type","alert");
            req.Headers.Add("apns-priority",critico?"10":"5");
            req.Headers.Add("apns-expiration",DateTimeOffset.UtcNow.AddSeconds(ttl).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            req.Headers.Add("apns-id",aviso.Id.ToString("D"));
            req.Content=JsonContent.Create(new {aps=new {alert=new {title=titulo,body=corpo},sound="default"}});
        }
        using var retorno=await http.SendAsync(req,ct);
        if(!retorno.IsSuccessStatusCode)throw new IOException("Entrega push recusada.");
    }

    public void Dispose(){http.Dispose();rsa?.Dispose();ec?.Dispose();trava.Dispose();}
}
