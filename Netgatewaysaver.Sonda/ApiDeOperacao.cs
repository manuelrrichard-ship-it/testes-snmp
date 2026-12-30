using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Services.Eventos;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal static class ApiDeOperacao
{
    internal sealed record Chave(string Id,string Perfil,DateTimeOffset Ate,string? Pop=null,string? Sensor=null);
    private sealed record Mudanca(Guid Id,long Versao,EstadoDeIncidente Estado,string Observacao);
    private sealed record Entrada(double? Valor);
    private static string Exigir(string nome) => Environment.GetEnvironmentVariable("NGS_API_"+nome) is {Length:>0} valor
        ? valor : throw new InvalidDataException("Configuração da API incompleta.");
    internal static bool EscopoValido(string perfil,string? pop,string? sensor)=>
        perfil is ("leitura" or "operacao" or "administracao" or "entrada") &&
        (pop==null || RepositorioDeSondas.Valido(pop)) &&
        (sensor==null || pop!=null && Regex.IsMatch(sensor,@"\A[a-zA-Z0-9._-]{1,96}\z")) &&
        (perfil!="entrada" || pop!=null && sensor!=null);

    private static bool EscopoPermite(Chave chave,string? rota,string metodo,string pop,string sensor)
    {
        if(chave.Ate<=DateTimeOffset.UtcNow || !EscopoValido(chave.Perfil,chave.Pop,chave.Sensor))return false;
        if(chave.Perfil=="entrada")return metodo=="POST"&&rota=="/v1/entrada";
        if(chave.Pop==null)return true;
        if(metodo=="GET")
        {
            if(rota is "/v1/eu" or "/v1/sondas")return true;
            if(rota=="/v1/nos")return chave.Sensor==null;
            if(pop!=chave.Pop)return false;
            return rota switch
            {
                "/v1/plano/sensor"=>chave.Sensor==null||sensor==chave.Sensor,
                "/v1/plano/sensores"=>true,
                "/v1/serie" or "/v1/serie-diaria"=>chave.Sensor==null||sensor==chave.Sensor,
                "/v1/politicas"=>true,
                "/v1/cofre" or "/v1/plano" or "/v1/sla" or "/v1/planos/historico" or "/v1/planos/revisao"=>chave.Sensor==null,
                _=>false
            };
        }
        return metodo=="POST" && (rota=="/v1/plano/sensor/limites" || rota=="/v1/plano/sensores/limites" || rota=="/v1/politicas" || rota=="/v1/relatorio-pop" || rota=="/v1/relatorio-entre-pops" ||
            (rota is "/v1/cofre" or "/v1/plano" or "/v1/planos/restaurar" or "/v1/planos/editar")&&chave.Sensor==null);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static Chave? PerfilWindows(HttpContext ctx)
    {
        if(ctx.User.Identity is not System.Security.Principal.WindowsIdentity { IsAuthenticated:true, User:not null } conta) return null;
        var usuario=new System.Security.Principal.WindowsPrincipal(conta);
        foreach(string perfil in new[]{"administracao","operacao","leitura"})
        {
            string? grupo=Environment.GetEnvironmentVariable("NGS_API_GRUPO_"+perfil.ToUpperInvariant());
            if (!string.IsNullOrWhiteSpace(grupo) && usuario.IsInRole(new System.Security.Principal.SecurityIdentifier(grupo)))
                return new Chave(conta.User.Value,perfil,DateTimeOffset.MaxValue);
        }
        return null;
    }

    internal static async Task ServirAsync(string conexao,CancellationToken ct,bool integrado=false)
    {
        var destino=IPEndPoint.Parse(Exigir(integrado?"SSO_BIND":"BIND"));
        var origens=Exigir("SOURCES").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Select(IPAddress.Parse).ToHashSet();
        if (!PainelMovel.Privado(destino.Address) || destino.Port<1024 || origens.Count is 0 or >128 ||
            origens.Any(ip=>!PainelMovel.Privado(ip)||ip.AddressFamily!=destino.Address.AddressFamily))
            throw new InvalidDataException("A API exige IPs privados explícitos.");
        using var federada=integrado?null:IdentidadeFederada.Abrir();
        using var corporativa=integrado?null:IdentidadeCorporativa.Abrir();
        if(corporativa!=null&&corporativa.Porta!=destino.Port)throw new InvalidDataException("Porta do portal corporativo incompatível.");
        if(federada?.Portal is {} fluxo && fluxo.Porta!=destino.Port)
            throw new InvalidDataException("A porta do retorno federado precisa ser a porta HTTPS da API.");
        string? caminho=integrado?null:Environment.GetEnvironmentVariable("NGS_API_CHAVES");
        if(!integrado && federada==null && corporativa==null && string.IsNullOrWhiteSpace(caminho)) throw new InvalidDataException("Configure chaves ou identidade federada.");
        var arquivo=string.IsNullOrWhiteSpace(caminho)?"":Path.GetFullPath(caminho);
        bool permitirLegado=Environment.GetEnvironmentVariable("NGS_API_CHAVES_LEGADO")=="1";
        using var cert=integrado?null:X509CertificateLoader.LoadPkcs12FromFile(Exigir("PFX"),Exigir("SENHA"));
        if (cert!=null && (!cert.HasPrivateKey || DateTime.Now<cert.NotBefore || DateTime.Now>=cert.NotAfter)) throw new InvalidDataException("Certificado inválido.");
        await using var bancos=new BancosDaSonda(conexao);
        var fonte=bancos.Fonte;
        var banco=new RepositorioDeSondas(fonte);
        var incidentes=new RepositorioPostgreSqlDeIncidentes(fonte);
        var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions {Args=[]});
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        if(integrado)
        {
            if(!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            string nome=Environment.GetEnvironmentVariable("NGS_API_SSO_HOST")??"";
            if(nome!="" && Uri.CheckHostName(nome)!=UriHostNameType.Dns) throw new InvalidDataException("Nome DNS inválido.");
            var hostSso=nome==""?destino.ToString():nome+":"+destino.Port;
            builder.WebHost.UseHttpSys(o=>{
                o.UrlPrefixes.Add("https://"+hostSso+"/");
                o.Authentication.Schemes=Microsoft.AspNetCore.Server.HttpSys.AuthenticationSchemes.Negotiate;
                o.Authentication.AllowAnonymous=false;
                o.MaxRequestBodySize=16384;
                o.MaxConnections=48;
            });
        }
        else builder.WebHost.ConfigureKestrel(k=>{
            k.AddServerHeader=false;
            k.Limits.MaxConcurrentConnections=48;
            k.Limits.MaxRequestBodySize=16384;
            k.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(8);
            k.Listen(destino.Address,destino.Port,o=>o.UseHttps(https=>{
                https.ServerCertificate=cert!;
                https.SslProtocols=System.Security.Authentication.SslProtocols.Tls12|System.Security.Authentication.SslProtocols.Tls13;
            }));
        });
        await using var app=builder.Build();
        using var limite=new SemaphoreSlim(10);
        app.Run(async ctx=>{
            var req=ctx.Request;
            var res=ctx.Response;
            var ip=ctx.Connection.RemoteIpAddress;
            res.Headers.CacheControl="no-store";
            res.Headers["Strict-Transport-Security"]="max-age=31536000";
            res.Headers["X-Frame-Options"]="DENY";
            res.Headers["Cross-Origin-Resource-Policy"]="same-origin";
            res.Headers.XContentTypeOptions="nosniff";
            res.Headers["Content-Security-Policy"]="default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
            res.Headers["Referrer-Policy"]="no-referrer";
            if(ip?.IsIPv4MappedToIPv6==true) ip=ip.MapToIPv4();
            var local=ctx.Connection.LocalIpAddress;
            if(local?.IsIPv4MappedToIPv6==true) local=local.MapToIPv4();
            if(integrado && !destino.Address.Equals(local)) {res.StatusCode=403;return;}
            bool origem=req.Headers.TryGetValue("Origin",out var origemSite);
            bool portal=req.Headers["X-NGS-Portal"].ToString()=="1";
            if (!req.IsHttps || ip==null || !origens.Contains(ip) ||
                origem && corporativa?.RetornoSaml(req)!=true && (!portal || !string.Equals(origemSite.ToString(),"https://"+req.Host.Value,StringComparison.OrdinalIgnoreCase)))
                {res.StatusCode=403;return;}
            if(req.Method=="GET" && req.Path.Value is "/" or "/central.js" or "/painel.css")
            {
                var recurso=req.Path.Value=="/"?"central.html":req.Path.Value[1..];
                res.ContentType=(recurso switch {"central.html"=>"text/html","central.js"=>"text/javascript",_=>"text/css"})+"; charset=utf-8";
                await using var pagina=typeof(ApiDeOperacao).Assembly.GetManifestResourceStream("Movel/"+recurso)??throw new FileNotFoundException();
                await pagina.CopyToAsync(res.Body,ctx.RequestAborted);
                return;
            }
            if(integrado && (!portal || req.Method=="POST" && !origem)) {res.StatusCode=403;return;}
            if (!await limite.WaitAsync(0)) {res.StatusCode=429;return;}
            try
            {
                using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct,ctx.RequestAborted);
                prazo.CancelAfter(TimeSpan.FromSeconds(20));
                var token=prazo.Token;
                if(req.Path.StartsWithSegments("/corporativo"))
                {
                    if(corporativa==null){res.StatusCode=404;return;}
                    await corporativa.ProcessarAsync(ctx,ip,token);return;
                }
                if(req.Path.StartsWithSegments("/oauth"))
                {
                    if(federada?.Portal==null){res.StatusCode=404;return;}
                    await federada.Portal.ProcessarAsync(ctx,ip,token);return;
                }
                if(req.Headers.Authorization.Count>1){res.StatusCode=400;return;}
                string cabecalho=req.Headers.Authorization.ToString();
                bool formatoChave=cabecalho.Length==71 && cabecalho.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase) &&
                    cabecalho[7..].All(char.IsAsciiHexDigit);
                var chave=integrado ? OperatingSystem.IsWindows()?PerfilWindows(ctx):null :
                    cabecalho.Length==0?(corporativa?.Autorizar(ctx,ip)??(federada?.Portal==null?null:await federada.Portal.AutorizarAsync(ctx,ip,token))):
                    formatoChave?ArquivoDeChaves.Autorizar(arquivo,cabecalho,false,permitirLegado):federada==null?null:await federada.AutorizarAsync(cabecalho,token);
                if (chave==null) {
                    res.StatusCode=integrado?403:401;
                    if(!integrado)res.Headers.WWWAuthenticate="Bearer";
                    return;
                }
                string? rota=req.Path.Value;
                string pop=req.Query["pop"].ToString();
                if(!EscopoPermite(chave,rota,req.Method,pop,req.Query["sensor"].ToString())){res.StatusCode=403;return;}
                async Task<T> Ler<T>() where T:class =>
                    await req.ReadFromJsonAsync<T>(PlanoDeColeta.Json,token)??throw new InvalidDataException();
                async Task Auditar(string alvo)
                {
                    await using var cmd=fonte.CreateCommand("INSERT INTO ngs.auditoria_api(operador,acao,alvo,origem) VALUES($1,$2,$3,$4)");
                    cmd.Parameters.AddWithValue(chave.Id);
                    cmd.Parameters.AddWithValue(rota!);
                    cmd.Parameters.AddWithValue(alvo);
                    cmd.Parameters.AddWithValue(ip);
                    await cmd.ExecuteNonQueryAsync(token);
                }
                if (req.Method=="GET" && chave.Perfil!="entrada")
                {
                    object resposta;
                    switch (rota)
                    {
                        case "/v1/relatorios/agendas" when chave.Perfil=="administracao"&&chave.Pop==null&&chave.Sensor==null:
                            resposta=await AgendaEntrePops.ListarAsync(fonte,token);break;
                        case "/v1/relatorios/execucoes" when chave.Perfil=="administracao"&&chave.Pop==null&&chave.Sensor==null:
                        {
                            if(!Guid.TryParse(req.Query["agenda"].ToString(),out var agenda))throw new InvalidDataException();
                            resposta=await AgendaEntrePops.HistoricoAsync(fonte,agenda,token);break;
                        }
                        case "/v1/relatorios/resultado" when chave.Perfil=="administracao"&&chave.Pop==null&&chave.Sensor==null:
                        {
                            if(!Guid.TryParse(req.Query["agenda"].ToString(),out var agenda)||!long.TryParse(req.Query["revisao"].ToString(),out var revisao)||
                                !DateTimeOffset.TryParse(req.Query["instante"].ToString(),System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.AssumeUniversal|System.Globalization.DateTimeStyles.AdjustToUniversal,out var instante))throw new InvalidDataException();
                            var rel=await AgendaEntrePops.ResultadoAsync(fonte,agenda,revisao,instante,token);
                            if(rel==null){res.StatusCode=404;return;}
                            if(await ExportacaoDeRelatorio.ResponderAsync(res,req.Query["formato"].ToString(),rel,token))return;
                            resposta=rel;break;
                        }
                        case "/v1/eu": resposta=new {chave.Id,chave.Perfil,chave.Pop,chave.Sensor,integrado};break;
                        case "/v1/auditoria" when chave.Perfil=="administracao":
                        {
                            var linhas=new List<object>();
                            await using var consulta=fonte.CreateCommand("SELECT instante,operador,acao,alvo,host(origem) FROM ngs.auditoria_api ORDER BY id DESC LIMIT 100");
                            await using var cursor=await consulta.ExecuteReaderAsync(token);
                            while(await cursor.ReadAsync(token))
                                linhas.Add(new {instante=cursor.GetDateTime(0),operador=cursor.GetString(1),acao=cursor.GetString(2),alvo=cursor.GetString(3),origem=cursor.GetString(4)});
                            resposta=linhas;
                            break;
                        }
                        case "/v1/central":
                            var estado=await EstadoDaCentral.LerAsync(fonte,token);
                            if (estado==null) {res.StatusCode=503;return;}
                            resposta=estado;break;
                        case "/v1/cadastro-noc" when chave.Perfil=="administracao"&&chave.Pop==null&&chave.Sensor==null:
                        {
                            var cadastro=await EditorDeCadastroNoc.LerAsync(fonte,token);
                            if(cadastro==null){res.StatusCode=404;return;}
                            resposta=cadastro;break;
                        }
                        case "/v1/cofre" when chave.Perfil=="administracao" && chave.Sensor==null:
                            resposta=await CofreRemoto.ListarAsync(fonte,pop,token);break;
                        case "/v1/plano/sensores" when chave.Perfil=="administracao":
                            resposta=await AdministracaoDeSensor.ListarAsync(fonte,chave,pop,token);break;
                        case "/v1/plano/sensor" when chave.Perfil=="administracao":
                        {
                            var sensor=await AdministracaoDeSensor.LerAsync(fonte,chave,pop,req.Query["sensor"].ToString(),token);
                            if(sensor==null){res.StatusCode=404;return;}
                            resposta=sensor;break;
                        }
                        case "/v1/plano" when chave.Perfil=="administracao":
                            resposta=await PlanosDistribuidos.LerAsync(fonte,pop,token);break;
                        case "/v1/planos/historico" when chave.Perfil=="administracao":
                            resposta=await PlanosDistribuidos.HistoricoAsync(fonte,pop,token);break;
                        case "/v1/planos/revisao" when chave.Perfil=="administracao":
                        {
                            if(!long.TryParse(req.Query["revisao"].ToString(),out long revisao))throw new InvalidDataException();
                            var anterior=await PlanosDistribuidos.RevisaoAsync(fonte,pop,revisao,token);
                            if(anterior==null){res.StatusCode=404;return;}
                            resposta=anterior;break;
                        }
                        case "/v1/nos": resposta=await NosDaRede.ConsultarAsync(fonte,token,chave.Pop);break;
                        case "/v1/sondas":
                        {
                            var ciclos=chave.Pop==null?await banco.ConsultarAsync(null,default,default,token):
                                await banco.UltimoAsync(chave.Pop,token);
                            resposta=ciclos.Select(c=>chave.Sensor==null?c:c with {Leituras=c.Leituras.Where(l=>l.Id==chave.Sensor).ToArray()});
                            break;
                        }
                        case "/v1/incidentes": resposta=(await incidentes.ListarOperacionaisAsync(0,100,token)).Where(i=>!i.DadosSimulados);break;
                        case "/v1/politicas": resposta=(await banco.PoliticasAsync(pop,token)).Where(p=>chave.Sensor==null||p.Sensor==chave.Sensor);break;
                        case "/v1/sla":
                            if (!int.TryParse(req.Query["dias"].ToString(),out var dias)) throw new InvalidDataException();
                            resposta=await banco.ResumirAsync(pop,dias,token);break;
                        case "/v1/serie":
                        {
                            string sensor=req.Query["sensor"].ToString();
                            if(!Regex.IsMatch(sensor,@"\A[A-Za-z0-9_.-]{1,96}\z") ||
                               !int.TryParse(req.Query["horas"].ToString(),out int horas) || horas is not (1 or 6 or 24))
                                throw new InvalidDataException();
                            var ate=DateTimeOffset.UtcNow;
                            var ciclos=await banco.ConsultarAsync(pop,ate.AddHours(-horas),ate,token);
                            resposta=ciclos.OrderBy(c=>c.Instante).SelectMany(c=>c.Leituras.Where(l=>l.Id==sensor)
                                .Select(l=>new {c.Instante,c.No,c.Intervalo,l.Valor,l.Unidade,l.Estado,l.Causa}));
                            break;
                        }
                        case "/v1/serie-diaria":
                        {
                            var de=HistoricoDiarioLongo.Data(req.Query["de"].ToString());
                            var ate=HistoricoDiarioLongo.Data(req.Query["ate"].ToString());
                            resposta=await HistoricoDiarioLongo.PopAsync(fonte,pop,req.Query["sensor"].ToString(),de,ate,token);
                            break;
                        }
                        case "/v1/historico-diario":
                        {
                            if(!Guid.TryParse(req.Query["sensor"].ToString(),out var sensorNoc))throw new InvalidDataException();
                            var de=HistoricoDiarioLongo.Data(req.Query["de"].ToString());
                            var ate=HistoricoDiarioLongo.Data(req.Query["ate"].ToString());
                            resposta=await HistoricoDiarioLongo.NocAsync(fonte,sensorNoc,de,ate,token);
                            break;
                        }
                        case "/v1/historico":
                            if (!Guid.TryParse(req.Query["sensor"].ToString(),out var id)) throw new InvalidDataException();
                            var fim=DateTimeOffset.UtcNow;
                            resposta=await new RepositorioPostgreSqlDeHistoricoDeSensores(fonte).ConsultarAsync(id,fim.AddDays(-7),fim,1000,token);
                            break;
                        default:res.StatusCode=404;return;
                    }
                    await res.WriteAsJsonAsync(resposta,token);
                    return;
                }
                if (req.Method!="POST" || !req.HasJsonContentType()) {res.StatusCode=405;return;}
                if (rota=="/v1/entrada" && chave.Perfil=="entrada")
                {
                    var entrada=await Ler<Entrada>();
                    if (!RepositorioDeSondas.Valido(chave.Pop) || chave.Sensor==null || !Regex.IsMatch(chave.Sensor,@"\A[A-Za-z0-9._-]{1,96}\z")
                        || entrada.Valor is not double valor || !double.IsFinite(valor)) throw new InvalidDataException();
                    await using var cmd=fonte.CreateCommand("""
                        INSERT INTO ngs.entradas_externas(pop,sensor,valor,origem) VALUES($1,$2,$3,$4)
                        ON CONFLICT(pop,sensor) DO UPDATE SET valor=excluded.valor,origem=excluded.origem,instante=clock_timestamp()
                        """);
                    cmd.Parameters.AddWithValue(chave.Pop!);
                    cmd.Parameters.AddWithValue(chave.Sensor);
                    cmd.Parameters.AddWithValue(valor);
                    cmd.Parameters.AddWithValue(chave.Id);
                    await cmd.ExecuteNonQueryAsync(token);
                }
                else if(rota=="/v1/cadastro-noc/editar" && chave.Perfil=="administracao"&&chave.Pop==null&&chave.Sensor==null)
                {
                    var tamanho=ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                    if(tamanho is {IsReadOnly:false})tamanho.MaxRequestBodySize=1048576;
                    var p=await Ler<PedidoEdicaoNoc>();
                    var r=await EditorDeCadastroNoc.EditarAsync(fonte,p,Auditar,token);
                    await res.WriteAsJsonAsync(r,token);return;
                }
                else if(rota=="/v1/cofre" && chave.Perfil=="administracao")
                {
                    var p=await Ler<PublicacaoDeCredencial>();
                    if(chave.Pop!=null&&chave.Pop!=p.Pop||chave.Sensor!=null){res.StatusCode=403;return;}
                    CofreRemoto.Validar(p);
                    await Auditar(p.Pop+"/"+p.No+"/"+p.Nome+"/"+p.Revisao);
                    await CofreRemoto.PublicarAsync(fonte,p,token);
                }
                else if(rota=="/v1/plano" && chave.Perfil=="administracao")
                {
                    var tamanho=ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                    if(tamanho is {IsReadOnly:false})tamanho.MaxRequestBodySize=1048576;
                    var p=await Ler<PublicacaoDePlano>();
                    if(chave.Pop!=null&&chave.Pop!=p.Pop || chave.Sensor!=null){res.StatusCode=403;return;}
                    await Auditar(p.Pop+"/plano/"+p.Revisao);
                    await PlanosDistribuidos.PublicarAsync(fonte,p,token);
                }
                else if(rota=="/v1/plano/sensores/limites"&&chave.Perfil=="administracao")
                {
                    var p=await Ler<PedidoLoteLimites>();
                    var r=await AdministracaoDeSensor.EditarLoteAsync(fonte,chave,p,Auditar,token);
                    await res.WriteAsJsonAsync(r,token);return;
                }
                else if(rota=="/v1/plano/sensor/limites"&&chave.Perfil=="administracao")
                {
                    var p=await Ler<PedidoLimitesSensor>();
                    var r=await AdministracaoDeSensor.EditarAsync(fonte,chave,p,Auditar,token);
                    await res.WriteAsJsonAsync(r,token);return;
                }
                else if(rota=="/v1/planos/editar" && chave.Perfil=="administracao")
                {
                    var tamanho=ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                    if(tamanho is {IsReadOnly:false})tamanho.MaxRequestBodySize=1048576;
                    var p=await Ler<EdicaoDePlano>();
                    if(chave.Pop!=null&&chave.Pop!=p.Pop || chave.Sensor!=null){res.StatusCode=403;return;}
                    var editado=await EditorDePlanoDistribuido.EditarAsync(fonte,p,Auditar,token);
                    await res.WriteAsJsonAsync(editado,token);
                    return;
                }
                else if(rota=="/v1/planos/restaurar" && chave.Perfil=="administracao")
                {
                    var p=await Ler<RestauracaoDePlano>();
                    if(chave.Pop!=null&&chave.Pop!=p.Pop || chave.Sensor!=null){res.StatusCode=403;return;}
                    await Auditar(p.Pop+"/restaurar/"+p.RevisaoOrigem+"/base/"+p.RevisaoAtual);
                    await PlanosDistribuidos.RestaurarAsync(fonte,p,token);
                }
                else if (rota=="/v1/politicas" && chave.Perfil=="administracao")
                {
                    var p=await Ler<PoliticaDePop>();
                    if(chave.Pop!=null&&chave.Pop!=p.Pop || chave.Sensor!=null&&chave.Sensor!=p.Sensor){res.StatusCode=403;return;}
                    if (!RepositorioDeSondas.Valido(p.Pop) || string.IsNullOrWhiteSpace(p.Sensor) || p.Sensor.Length>96) throw new InvalidDataException();
                    await Auditar(p.Pop+"/"+p.Sensor);
                    await banco.SalvarPoliticaAsync(p,token);
                }
                else if(rota=="/v1/relatorios/agendas/excluir"&&chave.Perfil=="administracao"&&chave.Pop==null&&chave.Sensor==null)
                {
                    var pedido=await Ler<ExclusaoAgenda>();
                    await Auditar(pedido.Id+"/"+pedido.Revisao);
                    await AgendaEntrePops.ExcluirAsync(fonte,pedido.Id,pedido.Revisao,token);
                }
                else if(rota=="/v1/relatorios/agendas"&&chave.Perfil=="administracao"&&chave.Pop==null&&chave.Sensor==null)
                {
                    var tamanho=ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                    if(tamanho is {IsReadOnly:false})tamanho.MaxRequestBodySize=65536;
                    var pedido=await Ler<AgendaEntrePopsPedido>();
                    await Auditar(pedido.Id+"/"+pedido.Revisao);
                    var id=await AgendaEntrePops.SalvarAsync(fonte,pedido,token);
                    await res.WriteAsJsonAsync(new {id},token);return;
                }
                else if(rota=="/v1/relatorio-entre-pops" && chave.Perfil is ("leitura" or "operacao" or "administracao"))
                {
                    var tamanho=ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                    if(tamanho is {IsReadOnly:false})tamanho.MaxRequestBodySize=65536;
                    var p=await Ler<PedidoEntrePops>();
                    var r=await RelatorioEntrePops.GerarAsync(p,chave,fonte,banco,token);
                    if(await ExportacaoDeRelatorio.ResponderAsync(res,req.Query["formato"].ToString(),r,token))return;
                    await res.WriteAsJsonAsync(r,token);return;
                }
                else if(rota=="/v1/relatorio-pop" && chave.Perfil is ("leitura" or "operacao" or "administracao"))
                {
                    var p=await Ler<Netgatewaysaver.Noc.PedidoDeRelatorioPop>();
                    if(chave.Pop!=null&&chave.Pop!=p.Pop || chave.Sensor!=null&&
                        (p.Sensores is not {Length:1} || p.Sensores[0]!=chave.Sensor)){res.StatusCode=403;return;}
                    var r=await Netgatewaysaver.Noc.RelatoriosConfiguraveis.GerarPopAsync(p,banco,token);
                    await res.WriteAsJsonAsync(r,token);
                    return;
                }
                else if (rota=="/v1/incidentes" && chave.Perfil is "operacao" or "administracao")
                {
                    var m=await Ler<Mudanca>();
                    if (string.IsNullOrWhiteSpace(m.Observacao) || (await incidentes.ObterPorIdAsync(m.Id,token)) is not {DadosSimulados:false})
                        throw new InvalidDataException();
                    await Auditar(m.Id.ToString()+"/"+m.Estado);
                    await new ServicoDeIncidentes(incidentes).AlterarEstadoAsync(m.Id,m.Estado,"api/"+chave.Id,m.Observacao,m.Versao,token);
                }
                else {res.StatusCode=403;return;}
                res.StatusCode=204;
            }
            catch (Exception e) when (!res.HasStarted && e is not OutOfMemoryException)
            {
                res.StatusCode=e switch {
                    InvalidDataException or JsonException or FormatException or ArgumentException or BadHttpRequestException=>400,
                    UnauthorizedAccessException=>403,InvalidOperationException=>409,OperationCanceledException=>408,_=>503};
            }
            finally { limite.Release(); }
        });
        await app.StartAsync(ct);
        try { await Task.Delay(Timeout.InfiniteTimeSpan,ct); }
        finally { await app.StopAsync(CancellationToken.None); }
    }
}
