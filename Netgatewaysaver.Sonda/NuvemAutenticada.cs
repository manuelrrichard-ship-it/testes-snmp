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
        if(CatalogoAws.UsaAws(m.Tipo)) return await AwsAsync(m,ct);
        if(CatalogoNuvem.Tipo(m.Tipo))return await MedirEspecializadoAsync(http,m,ct);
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

    private async Task<(double,string)> MedirEspecializadoAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        if(!CatalogoNuvem.Validar(m))throw new InvalidDataException();
        bool azure=CatalogoNuvem.TipoAzure(m.Tipo);
        var generic=m with {Tipo=azure?"azure.oauth":"google.oauth"};
        string url,unidade;
        var fim=DateTimeOffset.UtcNow;
        CatalogoNuvem.AzureDef? az=null;
        CatalogoNuvem.GoogleDef? gcp=null;
        if(azure)
        {
            string recurso="https://management.azure.com"+string.Join("/",m.Alvo.Split('/').Select(Uri.EscapeDataString));
            if(m.Tipo=="azure.vm.estado")
            {
                url=recurso+"/instanceView?api-version=2025-11-01";
                unidade="estado";
            }
            else
            {
                az=CatalogoNuvem.Azure[m.Tipo];
                long segundos=az.Minutos*60;
                fim=DateTimeOffset.FromUnixTimeSeconds(fim.ToUnixTimeSeconds()/segundos*segundos);
                string intervalo=az.Minutos==60?"PT1H":"PT1M";
                int janela=az.Minutos==60?360:20;
                url=recurso+"/providers/Microsoft.Insights/metrics?"+Consulta(("api-version","2023-10-01"),
                    ("timespan",Data(fim.AddMinutes(-janela))+"/"+Data(fim)),("interval",intervalo),
                    ("metricnames",az.Metrica),("aggregation",az.Agregacao));
                if(az.Filtro is {} dimensao&&m.Campo.Length>0)url+="&"+Consulta(("$filter",dimensao+" eq '"+m.Campo+"'"),("ValidateDimensions","true"));
                unidade=az.Unidade;
            }
        }
        else
        {
            gcp=CatalogoNuvem.Google[m.Tipo];
            var filtro=CatalogoNuvem.FiltroGoogle(m)??throw new InvalidDataException();
            url="https://monitoring.googleapis.com/v3/projects/"+Uri.EscapeDataString(m.Alvo)+"/timeSeries?"+
                Consulta(("filter",filtro),("interval.startTime",Data(fim.AddMinutes(-20))),("interval.endTime",Data(fim)),
                    ("view","FULL"),("pageSize","100"));
            if(gcp.Reduzir)url+="&"+Consulta(("aggregation.alignmentPeriod","60s"),("aggregation.perSeriesAligner","ALIGN_SUM"),
                ("aggregation.crossSeriesReducer","REDUCE_SUM"));
            unidade=gcp.Unidade;
        }
        var token=await TokenAsync(http,generic,ct);
        using var pedido=new HttpRequestMessage(HttpMethod.Get,url);
        pedido.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        using var resposta=await http.SendAsync(pedido,ct);
        resposta.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await resposta.Content.ReadAsByteArrayAsync(ct));
        double valor=az!=null?MetricasDeApi.Azure(doc.RootElement,az.Agregacao.ToLowerInvariant(),az.Minutos==60?360:20,az.Metrica,az.Filtro!=null&&m.Campo.Length>0?m.Campo:null,az.Filtro):
            gcp!=null?MetricasDeApi.Google(doc.RootElement,gcp.Estado)*gcp.Fator:MetricasDeApi.EstadoVmAzure(doc.RootElement);
        if(!double.IsFinite(valor)||valor<0)throw new InvalidDataException("Métrica cloud inválida.");
        return (valor,unidade);
    }

    private sealed record CredencialAws(string Chave,string Segredo,string? Sessao,DateTimeOffset Expira);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,CredencialAws> sessoesAws=new();
    private readonly SemaphoreSlim renovarAws=new(1,1);

    private async Task<CredencialAws> CredenciaisAwsAsync(Medicao m,CancellationToken ct)
    {
        string segredo=m.Credencial();
        if(segredo.Length>24000) throw new InvalidDataException();
        using var config=JsonDocument.Parse(segredo);
        var dados=config.RootElement;
        var origem=new CredencialAws(Texto(dados,"accessKeyId",128),Texto(dados,"secretAccessKey",256),
            dados.TryGetProperty("sessionToken",out var sessao) && sessao.ValueKind==JsonValueKind.String &&
            !string.IsNullOrEmpty(sessao.GetString())?Texto(dados,"sessionToken",16384):null,DateTimeOffset.MaxValue);
        if(!dados.TryGetProperty("roleArn",out _)) return origem;
        string role=Texto(dados,"roleArn",2048);
        if(!System.Text.RegularExpressions.Regex.IsMatch(role,@"\Aarn:aws:iam::[0-9]{12}:role/[A-Za-z0-9_+=,.@/-]{1,512}\z"))
            throw new InvalidDataException("ARN de função IAM inválido.");
        string chave=m.Alvo+":"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(segredo)));
        if(sessoesAws.TryGetValue(chave,out var existente) && existente.Expira>DateTimeOffset.UtcNow.AddMinutes(3)) return existente;
        await renovarAws.WaitAsync(ct);
        try
        {
            if(sessoesAws.TryGetValue(chave,out existente) && existente.Expira>DateTimeOffset.UtcNow.AddMinutes(3)) return existente;
            string[] args=["sts","assume-role","--role-arn",role,"--role-session-name","netgatewaysaver",
                "--duration-seconds","3600","--region",m.Alvo,"--endpoint-url","https://sts."+m.Alvo+".amazonaws.com"];
            using var res=await ExecutarAwsAsync(origem,args,ct);
            var cred=res.RootElement.GetProperty("Credentials");
            var nova=new CredencialAws(Texto(cred,"AccessKeyId",128),Texto(cred,"SecretAccessKey",256),
                Texto(cred,"SessionToken",16384),cred.GetProperty("Expiration").GetDateTimeOffset());
            if(nova.Expira<=DateTimeOffset.UtcNow.AddMinutes(3)) throw new InvalidDataException("Sessão AWS expirada.");
            if(sessoesAws.Count>=256) sessoesAws.Clear();
            sessoesAws[chave]=nova;
            return nova;
        }
        finally { renovarAws.Release(); }
    }

    private async Task<(double,string)> AwsAsync(Medicao m,CancellationToken ct)
    {
        if(!CatalogoAws.Regiao(m.Alvo)) throw new InvalidDataException();
        bool alarme=m.Tipo=="aws.alarm";
        if(CatalogoAws.Tipo(m.Tipo) && !CatalogoAws.Validar(m)) throw new InvalidDataException();
        ConsultasDeNuvem.ConsultaAws? consulta=null;
        if(!alarme) consulta=(m.Tipo=="aws.cloudwatch"?ConsultasDeNuvem.Aws(m.Alvo,m.Campo):CatalogoAws.Consulta(m)) ??
            throw new InvalidDataException("Consulta AWS inválida.");
        var cred=await CredenciaisAwsAsync(m,ct);
        string endpoint="https://monitoring."+m.Alvo+".amazonaws.com";
        if(alarme)
        {
            string parametros=JsonSerializer.Serialize(new {AlarmNames=new[]{m.Campo},AlarmTypes=new[]{"MetricAlarm","CompositeAlarm"}});
            string[] argumentos=["cloudwatch","describe-alarms","--region",m.Alvo,"--endpoint-url",endpoint,
                "--cli-input-json",parametros,"--no-paginate"];
            using var resposta=await ExecutarAwsAsync(cred,argumentos,ct);
            return (MetricasDeApi.AlarmeAws(resposta.RootElement,m.Campo),"estado");
        }
        if(consulta==null) throw new InvalidDataException();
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
        if(m.Tipo!="aws.cloudwatch")
            fim=DateTimeOffset.FromUnixTimeSeconds(fim.ToUnixTimeSeconds()/consulta.Periodo*consulta.Periodo);
        string[] args=["cloudwatch","get-metric-data","--region",m.Alvo,"--endpoint-url",
            endpoint,"--metric-data-queries",query,"--start-time",Data(fim.AddMinutes(-20)),"--end-time",Data(fim),
            "--scan-by","TimestampDescending","--max-datapoints","100","--no-paginate"];
        using var doc=await ExecutarAwsAsync(cred,args,ct);
        string unidade=CatalogoAws.Tipos.TryGetValue(m.Tipo,out var def)?def.Unidade:m.Unidade;
        double valor=MetricasDeApi.CloudWatch(doc.RootElement,"ngs");
        if(CatalogoAws.Tipo(m.Tipo) && (!double.IsFinite(valor) || valor<0)) throw new InvalidDataException("Valor AWS indisponível.");
        return (valor,unidade);
    }

    private static async Task<JsonDocument> ExecutarAwsAsync(CredencialAws cred,string[] args,CancellationToken ct)
    {
        string? caminho=Environment.GetEnvironmentVariable("NGS_AWS_CLI");
        if(string.IsNullOrWhiteSpace(caminho)) caminho=OperatingSystem.IsWindows()?
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Amazon","AWSCLIV2","aws.exe"):
            File.Exists("/usr/local/bin/aws")?"/usr/local/bin/aws":"/usr/bin/aws";
        if(!Path.IsPathFullyQualified(caminho) || !File.Exists(caminho) ||
            !string.Equals(Path.GetFileName(caminho),OperatingSystem.IsWindows()?"aws.exe":"aws",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Instale o AWS CLI v2 e configure seu caminho local.");
        var info=new ProcessStartInfo(caminho)
        {
            UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true,
            CreateNoWindow=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        foreach(string variavel in info.Environment.Keys.Where(k=>k.StartsWith("NGS_",StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("AWS_",StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(variavel);
        info.Environment["AWS_ACCESS_KEY_ID"]=cred.Chave;
        info.Environment["AWS_SECRET_ACCESS_KEY"]=cred.Segredo;
        if(cred.Sessao!=null) info.Environment["AWS_SESSION_TOKEN"]=cred.Sessao;
        info.Environment["AWS_EC2_METADATA_DISABLED"]="true";
        info.Environment["AWS_IGNORE_CONFIGURED_ENDPOINT_URLS"]="true";
        info.Environment["AWS_CONFIG_FILE"]=Path.Combine(Path.GetTempPath(),"ngs-aws-"+Guid.NewGuid().ToString("N"));
        info.Environment["AWS_SHARED_CREDENTIALS_FILE"]=info.Environment["AWS_CONFIG_FILE"];
        info.Environment["AWS_PAGER"]="";
        info.Environment["AWS_CLI_AUTO_PROMPT"]="off";
        info.Environment["AWS_MAX_ATTEMPTS"]="2";
        foreach(var arg in args) info.ArgumentList.Add(arg);
        foreach(var arg in new[]{"--output","json","--no-cli-pager","--no-cli-auto-prompt","--cli-connect-timeout","3","--cli-read-timeout","4"})
            info.ArgumentList.Add(arg);
        using var processo=new Process{StartInfo=info};
        try
        {
            if(!processo.Start()) throw new IOException();
            var saida=processo.StandardOutput.ReadToEndAsync(ct);
            var erro=processo.StandardError.ReadToEndAsync(ct);
            await processo.WaitForExitAsync(ct);
            var texto=await saida;
            _=await erro;
            if(processo.ExitCode!=0 || texto.Length>1048576) throw new IOException("Falha na API AWS.");
            var doc=JsonDocument.Parse(texto);
            if(doc.RootElement.TryGetProperty("NextToken",out var pag) && pag.ValueKind==JsonValueKind.String &&
                !string.IsNullOrEmpty(pag.GetString()))
            {
                doc.Dispose();
                throw new InvalidDataException("Resposta AWS paginada.");
            }
            return doc;
        }
        finally
        {
            try {if(!processo.HasExited) processo.Kill(entireProcessTree:true);}
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
        }
    }
}
