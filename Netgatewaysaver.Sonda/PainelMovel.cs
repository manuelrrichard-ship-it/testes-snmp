using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Services;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal static class PainelMovel
{
    private sealed record Chave(string Id,string Token,DateTimeOffset Ate);
    private static bool Valida(string? v) => v is {Length:64} && v.All(char.IsAsciiHexDigit);
    private static string Exigir(string nome)
    {
        var v = Environment.GetEnvironmentVariable(nome);
        if (string.IsNullOrWhiteSpace(v)) throw new InvalidDataException("Falta "+nome+".");
        Environment.SetEnvironmentVariable(nome,null);
        return v;
    }

    internal static bool Privado(IPAddress ip) => !ip.IsIPv4MappedToIPv6 &&
        (IPAddress.IsLoopback(ip) || ip.IsIPv6UniqueLocal || ip.GetAddressBytes() is [10,_,_,_] or [192,168,_,_] or [172,>=16 and <=31,_,_]);

    internal static async Task IniciarAsync(string pop)
    {
        var destino = IPEndPoint.Parse(Exigir("NGS_PAINEL_BIND"));
        var aceitos = Exigir("NGS_PAINEL_SOURCES").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Select(IPAddress.Parse).ToHashSet();
        if (destino.Port < 1024 || !Privado(destino.Address) || aceitos.Count is 0 or > 128 ||
            aceitos.Any(ip => !Privado(ip) || ip.AddressFamily != destino.AddressFamily))
            throw new InvalidDataException("Use endereços privados explícitos e uma porta de 1024 a 65535.");
        string? arquivo=Environment.GetEnvironmentVariable("NGS_PAINEL_CHAVES");
        var fixo=string.IsNullOrWhiteSpace(arquivo) ? Exigir("NGS_PAINEL_TOKEN") : null;
        if (fixo!=null && !Valida(fixo)) throw new InvalidDataException("Chave do painel inválida.");
        if (fixo==null) arquivo=Path.GetFullPath(arquivo!);
        bool Autorizar(string cabecalho)
        {
            if (cabecalho.Length!=71) return false;
            var recebido=Encoding.ASCII.GetBytes(cabecalho);
            bool Igual(string v) => CryptographicOperations.FixedTimeEquals(recebido,Encoding.ASCII.GetBytes("Bearer "+v));
            if (fixo!=null) return Igual(fixo);
            try
            {
                if (new FileInfo(arquivo!).Length>65536) return false;
                var chaves=JsonSerializer.Deserialize<Chave[]>(File.ReadAllBytes(arquivo!),PlanoDeColeta.Json);
                if (chaves is not {Length: >=1 and <=256} || chaves.Any(c=>c==null || string.IsNullOrWhiteSpace(c.Id) || !Valida(c.Token)) ||
                    chaves.DistinctBy(c=>c.Id).Count()!=chaves.Length || chaves.DistinctBy(c=>c.Token).Count()!=chaves.Length) return false;
                bool aceito=false;
                foreach (var k in chaves) aceito|=Igual(k.Token) && k.Ate>DateTimeOffset.UtcNow;
                return aceito;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
        }
        using var certificado = X509CertificateLoader.LoadPkcs12FromFile(Exigir("NGS_PAINEL_PFX"),Exigir("NGS_PAINEL_SENHA"));
        if (!certificado.HasPrivateKey || DateTime.Now < certificado.NotBefore || DateTime.Now >= certificado.NotAfter)
            throw new InvalidDataException("Confira o certificado do painel.");
        var cfg = new NpgsqlConnectionStringBuilder(ColetorDeServicos.ConexaoSegura(Exigir("NGS_SONDA_BANCO")));
        if (cfg.Username != "ngs_leitor_"+pop && !(cfg.Username == "ngs_app" && pop == "local" && IPAddress.IsLoopback(destino.Address)))
            throw new InvalidDataException("Crie o usuário de leitura do POP para o painel.");
        await using var bancos=new BancosDaSonda(cfg.ConnectionString);
        var fonte=bancos.Fonte;
        var banco = new RepositorioDeSondas(fonte);
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.Configuration.Sources.Clear();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxConcurrentConnections = 32;
            k.Limits.MaxRequestBodySize = 0;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(6);
            k.Listen(destino.Address,destino.Port,p => p.UseHttps(certificado));
        });
        await using var app = builder.Build();
        using var limite = new SemaphoreSlim(1);
        byte[]? cache = null;
        DateTimeOffset renovar = default;
        app.Run(async ctx =>
        {
            var req = ctx.Request;
            var res = ctx.Response;
            var ct = ctx.RequestAborted;
            res.Headers.CacheControl = "no-store";
            res.Headers.ContentSecurityPolicy = "default-src 'none'; manifest-src 'self'; worker-src 'self'; img-src 'self'; style-src 'self'; script-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            res.Headers.XContentTypeOptions = "nosniff";
            res.Headers["Referrer-Policy"] = "no-referrer";
            if (!req.IsHttps || ctx.Connection.RemoteIpAddress is not { } ip || !aceitos.Contains(ip))
            { res.StatusCode = 403; return; }
            if (!HttpMethods.IsGet(req.Method)) { res.StatusCode = 405; return; }
            if (req.QueryString.HasValue) { res.StatusCode = 400; return; }
            if (req.Path.Value is "/" or "/painel.css" or "/painel.js" or "/app.webmanifest" or "/sw.js" or "/icone192.png" or "/icone512.png")
            {
                var recurso = req.Path.Value == "/" ? "/index.html" : req.Path.Value;
                res.ContentType = (recurso switch { "/index.html" => "text/html", "/app.webmanifest" => "application/manifest+json",
                    "/icone192.png" or "/icone512.png" => "image/png","/painel.css" => "text/css",_ => "text/javascript" })+"; charset=utf-8";
                await using var arq = typeof(PainelMovel).Assembly.GetManifestResourceStream("Movel"+recurso)!;
                await arq.CopyToAsync(res.Body,ct);
                return;
            }
            if (req.Path.Value != "/resumo") { res.StatusCode = 404; return; }
            if (!Autorizar(req.Headers.Authorization.ToString()))
            { res.StatusCode = 401; return; }
            if (!await limite.WaitAsync(TimeSpan.FromSeconds(2),ct)) { res.StatusCode = 429; return; }
            byte[] dados;
            try
            {
                var fim = DateTimeOffset.UtcNow;
                if (cache == null || fim >= renovar)
                {
                    var inicio = fim.AddHours(-1);
                    var ciclos = await banco.ConsultarAsync(pop,inicio,fim,ct);
                    var ciclo = ciclos.FirstOrDefault();
                    var indicadores = AnaliseDeSerieDePop.Calcular(ciclos,inicio,fim);
                    cache = JsonSerializer.SerializeToUtf8Bytes(new { pop,fim,ciclo,indicadores },PlanoDeColeta.Json);
                    renovar = fim.AddSeconds(10);
                }
                dados = cache;
            }
            catch (Exception) when (!ct.IsCancellationRequested) { res.StatusCode = 503; return; }
            finally { limite.Release(); }
            res.ContentType = "application/json";
            await res.Body.WriteAsync(dados,ct);
        });
        await app.RunAsync();
    }
}
