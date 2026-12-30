using System.Net.Http.Json;
using System.Text.Json;
using Netgatewaysaver.Services.Notificacoes;
using Netgatewaysaver.Sonda;

namespace Netgatewaysaver.Noc;

internal sealed class CanaisOperacionais : IDisposable
{
    private readonly List<(string Nome,ICanalDeNotificacao Canal,FilaPersistenteDeNotificacoes Fila,string Arquivo)> canais = [];
    private readonly AssinadorHmacDeWebhook? assinador;
    private readonly RoteadorDeAvisos roteador;
    internal bool Ativo => canais.Count > 0;

    private FilaPersistenteDeNotificacoes? plantao;
    private readonly FilaPersistenteDeNotificacoes? email;
    internal bool TemCorreio=>email!=null;
    internal Task RelatarAsync(NotificacaoOperacional aviso,CancellationToken ct)=>email?.EnfileirarAsync(aviso,ct)??Task.CompletedTask;
    internal bool TemPlantao => plantao!=null || roteador.TemEscala;
    internal CanaisOperacionais(string pasta,bool correio=false,bool noc=false)
    {
        roteador=RoteadorDeAvisos.Abrir();
        void Incluir(string nome,ICanalDeNotificacao canal,string? nomeFila=null) => canais.Add((nome,canal,
            new(Path.Combine(pasta,"fila-"+(nomeFila??nome)+".json")),Path.Combine(pasta,"arquivo-"+(nomeFila??nome))));

        static string Config(string chave)=>Environment.GetEnvironmentVariable("NGS_SMTP_"+chave)??"";
        if ((correio || noc) && (Config("HOST").Length>0 || Config("OAUTH").Length>0))
        {
            OAuthDeEmail? oauth=null;
            string host=Config("HOST"), usuario=Config("USER"), remetente=Config("FROM");
            int porta=int.TryParse(Config("PORT"),out int valorPorta)?valorPorta:587;
            if(Config("OAUTH") is {Length:>0} segredo)
            {
                if(segredo.Length>16384 || Config("PASSWORD").Length>0)
                    throw new InvalidDataException("Configure somente OAuth2 ou senha SMTP.");
                using var doc=JsonDocument.Parse(segredo,new JsonDocumentOptions {MaxDepth=8});
                oauth=new OAuthDeEmail(doc.RootElement);
                if(host.Length==0)host=oauth.Host("smtp");
                if(usuario.Length==0)usuario=oauth.Usuario;
                if(remetente.Length==0)remetente=oauth.Usuario;
                oauth.Vincular("smtp",host,porta,usuario);
                if(!remetente.Equals(oauth.Usuario,StringComparison.Ordinal))
                    throw new InvalidDataException("O remetente OAuth2 deve ser a caixa configurada.");
            }
            void Canal(string nome,IEnumerable<string> destinatarios,string? nomeFila=null)
            {
                var cfg=new ConfiguracaoSmtpSeguro(host,porta,remetente,destinatarios.ToArray(),usuario,
                    oauth==null?Config("PASSWORD"):"validacao",UsarOAuth2:oauth!=null);
                cfg.Validar();
                ICanalDeNotificacao canal=oauth==null?new CanalSmtpSeguro(cfg):new CanalSmtpOAuth(cfg,oauth);
                Incluir(nome,canal,nomeFila);
            }
            static string[] Emails(string lista)=>lista.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
            Canal("smtp-pop",Emails(Config("TO")),noc?"sensores":null);
            email=canais[^1].Fila;
            if (Config("ESCALA_TO").Length>0)
            {
                Canal("plantao",Emails(Config("ESCALA_TO")));
                plantao=canais[^1].Fila;
            }
            foreach(var destino in roteador.DestinosSmtp) Canal(destino.Nome,destino.Destinatarios);
        }
        else if(roteador.DestinosSmtp.Length>0)
            throw new InvalidDataException("Configure o servidor SMTP antes de cadastrar destinos.");
        if (Environment.GetEnvironmentVariable("NGS_WEBHOOK_URL") is { Length: > 0 } url)
        {
            var destino = new Uri(url,UriKind.Absolute);
            assinador = new("noc",Convert.FromBase64String(Environment.GetEnvironmentVariable("NGS_WEBHOOK_CHAVE") ?? ""));
            Incluir("webhook",new CanalWebhookHttps(new("NOC",destino,new HashSet<string> { destino.IdnHost },
                Enum.GetValues<SeveridadeDeNotificacao>().ToHashSet()),assinador));
        }
        if(Environment.GetEnvironmentVariable("NGS_NTFY_URL") is {Length:>0} topico)
        {
            var chave=Environment.GetEnvironmentVariable("NGS_NTFY_TOKEN");
            if(!Uri.TryCreate(topico,UriKind.Absolute,out var destinoPush) || destinoPush.Scheme!="https" ||
               destinoPush.UserInfo!="" || destinoPush.Query!="" || destinoPush.Fragment!="" ||
               !System.Text.RegularExpressions.Regex.IsMatch(destinoPush.AbsolutePath,@"\A/[a-zA-Z0-9_-]{1,64}\z") ||
               chave is not {Length:>=12 and <=512} || chave.Any(c=>c<33 || c>126))
                throw new InvalidDataException("Confira o endereço HTTPS e a chave privada do ntfy.");
            Incluir("ntfy",new CanalNtfy(destinoPush,chave));
        }
        if (Environment.GetEnvironmentVariable("NGS_TELEGRAM_TOKEN") is { Length: > 0 } token)
        {
            if (!long.TryParse(Environment.GetEnvironmentVariable("NGS_TELEGRAM_CHAT"),out long chat) ||
                !System.Text.RegularExpressions.Regex.IsMatch(token,@"\A[0-9]+:[a-zA-Z0-9_-]{20,128}\z"))
                throw new InvalidDataException("Confira as variáveis do Telegram.");
            Incluir("telegram",new Telegram(token,chat));
        }
        if(Environment.GetEnvironmentVariable("NGS_PUSH_CONFIG") is {Length:>0} push)
            foreach(var d in CanalPushMovel.AbrirDestinos(push))Incluir(d.Nome,new CanalPushMovel(d));
        roteador.Validar(canais.Select(c=>c.Nome).ToHashSet(StringComparer.Ordinal));
    }

    public Task ExecutarAsync(CancellationToken ct) => Task.WhenAll(canais.SelectMany(c => new[]
    {
        new DespachanteDeNotificacoes(c.Fila,c.Canal).ExecutarAsync(ct),
        new ServicoDeRetencaoDaFila(c.Fila,c.Arquivo).ExecutarAsync(ct)
    }));

    private async Task<bool> EnviarRotaAsync(NotificacaoOperacional aviso,bool escala,CancellationToken ct)
    {
        var padrao=canais.Where(c=>escala?c.Fila==plantao:
            c.Fila!=plantao && !c.Nome.StartsWith("push-",StringComparison.Ordinal) && (c.Nome=="smtp-pop" || !c.Nome.StartsWith("smtp-",StringComparison.Ordinal)))
            .Select(c=>c.Nome).ToArray();
        var destinos=roteador.Selecionar(aviso,escala,padrao);
        await Task.WhenAll(canais.Where(c=>destinos.Contains(c.Nome)).Select(c=>c.Fila.EnfileirarAsync(aviso,ct)));
        return destinos.Count>0;
    }

    public Task AvisarAsync(NotificacaoOperacional aviso,CancellationToken ct)=>EnviarRotaAsync(aviso,false,ct);

    public Task<bool> EscalarAsync(NotificacaoOperacional aviso,CancellationToken ct)=>EnviarRotaAsync(aviso,true,ct);

    public void Dispose()
    {
        foreach (var item in canais) (item.Canal as IDisposable)?.Dispose();
        assinador?.Dispose();
    }

    private sealed class CanalSmtpOAuth(ConfiguracaoSmtpSeguro configuracao,OAuthDeEmail identidade) : ICanalDeNotificacao
    {
        public async Task EnviarAsync(NotificacaoOperacional aviso,CancellationToken ct=default)
        {
            string token=await identidade.ObterTokenAsync(ct);
            try
            {
                await new CanalSmtpSeguro(configuracao with {Senha=token,UsarOAuth2=true}).EnviarAsync(aviso,ct);
            }
            catch(Exception e) when(!ct.IsCancellationRequested && e is not OutOfMemoryException)
            {
                identidade.InvalidarToken(token);
                throw;
            }
        }
    }

    private sealed class Telegram(string token,long chat) : ICanalDeNotificacao, IDisposable
    {
        private readonly HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect=false,UseCookies=false,UseProxy=false })
            { Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=65536 };
        public async Task EnviarAsync(NotificacaoOperacional aviso,CancellationToken cancellationToken = default)
        {
            if (aviso.Simulada) throw new InvalidDataException();
            try
            {
                using var resposta = await http.PostAsJsonAsync("https://api.telegram.org/bot"+token+"/sendMessage",
                    new { chat_id = chat, text = $"{aviso.Severidade} · {aviso.Titulo}\n{aviso.Mensagem}" },cancellationToken);
                if (!resposta.IsSuccessStatusCode || !(await resposta.Content.ReadFromJsonAsync<JsonElement>(cancellationToken))
                    .GetProperty("ok").GetBoolean()) throw new IOException();
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested) { throw new IOException("Falha ao enviar pelo Telegram."); }
        }
        public void Dispose() => http.Dispose();
    }
}
