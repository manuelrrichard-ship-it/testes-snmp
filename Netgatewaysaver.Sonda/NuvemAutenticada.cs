using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Netgatewaysaver.Sonda;

internal sealed class NuvemAutenticada
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,(string Token,DateTimeOffset Expira)> tokens=new();
    private static string Texto(JsonElement doc,string chave,int maximo)
    {
        var v=doc.GetProperty(chave).GetString();
        if(string.IsNullOrWhiteSpace(v) || v.Length>maximo) throw new InvalidDataException("Credencial de nuvem inválida.");
        return v;
    }

    private static string Data(DateTimeOffset t)=>t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture);
    private static string Base64Url(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    private static string Consulta(params (string Nome,string Valor)[] pares)=>
        string.Join("&",pares.Select(x=>Uri.EscapeDataString(x.Nome)+"="+Uri.EscapeDataString(x.Valor)));

    private async Task<string> TokenAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        string segredo=m.Credencial();
        if(segredo.Length>24000) throw new InvalidDataException();
        string chave=m.Tipo+":"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(segredo)));
        if(tokens.TryGetValue(chave,out var cache) && cache.Expira>DateTimeOffset.UtcNow.AddMinutes(2)) return cache.Token;
        using var config=JsonDocument.Parse(segredo);
        var dados=config.RootElement;
        string url;
        Dictionary<string,string> campos;
        if(m.Tipo=="azure.oauth")
        {
            if(!Guid.TryParseExact(Texto(dados,"tenantId",36),"D",out var tenant) ||
                !Guid.TryParseExact(Texto(dados,"clientId",36),"D",out var cliente)) throw new InvalidDataException();
            url=$"https://login.microsoftonline.com/{tenant:D}/oauth2/v2.0/token";
            campos=new()
            {
                ["grant_type"]="client_credentials",["client_id"]=cliente.ToString("D"),
                ["client_secret"]=Texto(dados,"clientSecret",2048),["scope"]="https://management.azure.com/.default"
            };
        }
        else if(m.Tipo=="google.oauth")
        {
            url="https://oauth2.googleapis.com/token";
            long agora=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var cabecalho=Base64Url(JsonSerializer.SerializeToUtf8Bytes(new {alg="RS256",typ="JWT",kid=Texto(dados,"private_key_id",128)}));
            var corpo=Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
            {
                iss=Texto(dados,"client_email",254),
                scope="https://www.googleapis.com/auth/monitoring.read",aud=url,iat=agora,exp=agora+600
            }));
            string mensagem=cabecalho+"."+corpo;
            using var rsa=RSA.Create();
            rsa.ImportFromPem(Texto(dados,"private_key",16384));
            if(rsa.KeySize<2048) throw new InvalidDataException("Chave de serviço insuficiente.");
            string assinatura=Base64Url(rsa.SignData(Encoding.ASCII.GetBytes(mensagem),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
            campos=new(){["grant_type"]="urn:ietf:params:oauth:grant-type:jwt-bearer",["assertion"]=mensagem+"."+assinatura};
        }
        else throw new InvalidDataException();
        using var form=new FormUrlEncodedContent(campos);
        using var resposta=await http.PostAsync(url,form,ct);
        resposta.EnsureSuccessStatusCode();
        using var json=JsonDocument.Parse(await resposta.Content.ReadAsByteArrayAsync(ct));
        var token=Texto(json.RootElement,"access_token",16384);
        if(token.Any(c=>c<=32 || c>126)) throw new InvalidDataException();
        int expires=json.RootElement.GetProperty("expires_in").GetInt32();
        if(expires<=0) throw new InvalidDataException();
        if(tokens.Count>256) tokens.Clear();
        tokens[chave]=(token,DateTimeOffset.UtcNow.AddSeconds(Math.Min(expires,3600)));
        return token;
    }

    internal async Task<(double,string)> MedirAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        if(m.Tipo=="aws.cloudwatch") return await AwsAsync(m,ct);
        if(m.Tipo=="azure.oauth" && !ConsultasDeNuvem.Azure(m.Alvo,m.Campo) ||
            m.Tipo=="google.oauth" && !ConsultasDeNuvem.Google(m.Alvo,m.Campo)) throw new InvalidDataException();
        var fim=DateTimeOffset.UtcNow;
        string inicio=Data(fim.AddMinutes(-20)),final=Data(fim);
        string url,campo="";
        if(m.Tipo=="azure.oauth")
        {
            var p=m.Campo.Split('|');
            campo=p[1].ToLowerInvariant();
            url="https://management.azure.com"+string.Join("/",m.Alvo.Split('/').Select(Uri.EscapeDataString))+
                "/providers/Microsoft.Insights/metrics?"+Consulta(("api-version","2023-10-01"),("timespan",inicio+"/"+final),
                ("interval","PT1M"),("metricnames",p[0]),("aggregation",p[1]));
        }
        else if(m.Tipo=="google.oauth")
            url="https://monitoring.googleapis.com/v3/projects/"+Uri.EscapeDataString(m.Alvo)+"/timeSeries?"+
                Consulta(("filter",m.Campo),("interval.startTime",inicio),("interval.endTime",final),("view","FULL"),("pageSize","100"));
        else throw new InvalidDataException();
        var token=await TokenAsync(http,m,ct);
        using var pedido=new HttpRequestMessage(HttpMethod.Get,url);
        pedido.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        using var resposta=await http.SendAsync(pedido,ct);
        resposta.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await resposta.Content.ReadAsByteArrayAsync(ct));
        return (m.Tipo=="azure.oauth"?MetricasDeApi.Azure(doc.RootElement,campo):MetricasDeApi.Google(doc.RootElement),m.Unidade);
    }

    private static async Task<(double,string)> AwsAsync(Medicao m,CancellationToken ct)
    {
        var consulta=ConsultasDeNuvem.Aws(m.Alvo,m.Campo)??throw new InvalidDataException();
        string? caminho=Environment.GetEnvironmentVariable("NGS_AWS_CLI");
        if(string.IsNullOrWhiteSpace(caminho)) caminho=OperatingSystem.IsWindows()?
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Amazon","AWSCLIV2","aws.exe"):
            File.Exists("/usr/local/bin/aws")?"/usr/local/bin/aws":"/usr/bin/aws";
        if(!Path.IsPathFullyQualified(caminho) || !File.Exists(caminho) ||
            !string.Equals(Path.GetFileName(caminho),OperatingSystem.IsWindows()?"aws.exe":"aws",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Instale o AWS CLI v2 e configure seu caminho local.");
        using var config=JsonDocument.Parse(m.Credencial());
        var dados=config.RootElement;
        var info=new ProcessStartInfo(caminho)
        {
            UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true,
            CreateNoWindow=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        foreach(string variavel in info.Environment.Keys.Where(k=>k.StartsWith("NGS_",StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("AWS_",StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(variavel);
        info.Environment["AWS_ACCESS_KEY_ID"]=Texto(dados,"accessKeyId",128);
        info.Environment["AWS_SECRET_ACCESS_KEY"]=Texto(dados,"secretAccessKey",256);
        if(dados.TryGetProperty("sessionToken",out var sessao) && sessao.ValueKind==JsonValueKind.String &&
            !string.IsNullOrEmpty(sessao.GetString())) info.Environment["AWS_SESSION_TOKEN"]=Texto(dados,"sessionToken",16384);
        info.Environment["AWS_EC2_METADATA_DISABLED"]="true";
        info.Environment["AWS_IGNORE_CONFIGURED_ENDPOINT_URLS"]="true";
        info.Environment["AWS_CONFIG_FILE"]=Path.Combine(Path.GetTempPath(),"ngs-aws-"+Guid.NewGuid().ToString("N"));
        info.Environment["AWS_SHARED_CREDENTIALS_FILE"]=info.Environment["AWS_CONFIG_FILE"];
        info.Environment["AWS_PAGER"]="";
        info.Environment["AWS_CLI_AUTO_PROMPT"]="off";
        string query=JsonSerializer.Serialize(new[]{new
        {
            Id="ngs",MetricStat=new
            {
                Metric=new {Namespace=consulta.Namespace,MetricName=consulta.Metrica,
                    Dimensions=consulta.Dimensoes.Select(x=>new {Name=x.Key,Value=x.Value}).ToArray()},
                Period=consulta.Periodo,Stat=consulta.Estatistica
            },ReturnData=true
        }});
        var fim=DateTimeOffset.UtcNow;
        string[] args=["cloudwatch","get-metric-data","--region",m.Alvo,"--endpoint-url",
            "https://monitoring."+m.Alvo+".amazonaws.com","--metric-data-queries",query,"--start-time",
            Data(fim.AddMinutes(-20)),"--end-time",Data(fim),"--scan-by","TimestampDescending",
            "--max-datapoints","100","--no-paginate","--output","json","--no-cli-pager","--no-cli-auto-prompt",
            "--cli-connect-timeout","3","--cli-read-timeout","4"];
        foreach(var arg in args) info.ArgumentList.Add(arg);
        using var processo=new Process{StartInfo=info};
        try
        {
            if(!processo.Start()) throw new IOException();
            var saida=processo.StandardOutput.ReadToEndAsync(ct);
            var erro=processo.StandardError.ReadToEndAsync(ct);
            await processo.WaitForExitAsync(ct);
            var texto=await saida;
            _=await erro;
            if(processo.ExitCode!=0 || texto.Length>1048576) throw new IOException();
            using var doc=JsonDocument.Parse(texto);
            if(doc.RootElement.TryGetProperty("NextToken",out var pag) && pag.ValueKind==JsonValueKind.String &&
                !string.IsNullOrEmpty(pag.GetString())) throw new InvalidDataException();
            return (MetricasDeApi.CloudWatch(doc.RootElement,"ngs"),m.Unidade);
        }
        finally
        {
            try {if(!processo.HasExited) processo.Kill(entireProcessTree:true);}
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
        }
    }
}
