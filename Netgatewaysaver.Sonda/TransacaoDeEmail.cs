using System.Diagnostics;
using System.Globalization;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Services.Notificacoes;

namespace Netgatewaysaver.Sonda;

internal static class TransacaoDeEmail
{
    private static string Campo(JsonElement e,string nome,int max)
    {
        var valor=e.GetProperty(nome).GetString();
        if(string.IsNullOrEmpty(valor) || valor.Length>max || valor.Any(char.IsControl)) throw new InvalidDataException();
        return valor;
    }
    private static string Aspas(string s)=>"\""+s.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";

    internal static async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(Environment.GetEnvironmentVariable("NGS_EMAIL_TRANSACAO")!="1") throw new InvalidDataException("Transação de e-mail não autorizada.");
        bool oauth=m.Tipo=="email.transacao.oauth";
        using var doc=JsonDocument.Parse(m.Credencial(),new JsonDocumentOptions{MaxDepth=8});
        var e=doc.RootElement;
        int porta=e.TryGetProperty("portaImap",out var v)?v.GetInt32():993;
        if(porta is <1 or >65535)throw new InvalidDataException();
        string remetente=Campo(e,"remetente",254),destinatario=Campo(e,"destinatario",254);
        string usuarioSmtp,senhaSmtp,usuario,senha;
        if(oauth)
        {
            var envio=new OAuthDeEmail(e.GetProperty("smtp"));
            var recepcao=new OAuthDeEmail(e.GetProperty("imap"));
            envio.Vincular("smtp",m.Alvo,m.Porta??587,remetente);
            recepcao.Vincular("imap",m.Campo,porta,destinatario);
            usuarioSmtp=envio.Usuario;usuario=recepcao.Usuario;
            senhaSmtp=await envio.ObterTokenAsync(ct);
            senha=await recepcao.ObterTokenAsync(ct);
        }
        else
        {
            usuarioSmtp=Campo(e,"usuarioSmtp",128);senhaSmtp=Campo(e,"senhaSmtp",256);
            usuario=Campo(e,"usuarioImap",254);senha=Campo(e,"senhaImap",512);
        }
        var conf=new ConfiguracaoSmtpSeguro(m.Alvo,m.Porta??587,remetente,[destinatario],usuarioSmtp,senhaSmtp,
            Timeout:TimeSpan.FromSeconds(18),UsarOAuth2:oauth);
        conf.Validar();
        using var cliente=new TcpClient();
        await cliente.ConnectAsync(m.Campo,porta,ct);
        using var tls=new SslStream(cliente.GetStream());
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost=m.Campo,EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13,
            CertificateRevocationCheckMode=X509RevocationMode.Online
        },ct);
        async Task<string> Linha()
        {
            var b=new byte[1];
            using var ms=new MemoryStream();
            while(ms.Length<8192)
            {
                await tls.ReadExactlyAsync(b,ct);
                if(b[0]==10)return Encoding.ASCII.GetString(ms.ToArray()).TrimEnd('\r');
                ms.WriteByte(b[0]);
            }
            throw new InvalidDataException("Linha IMAP excessiva.");
        }
        int tag=0;
        async Task<string[]> Comando(string cmd)
        {
            string marca="A"+(++tag).ToString(CultureInfo.InvariantCulture);
            await tls.WriteAsync(Encoding.UTF8.GetBytes(marca+" "+cmd+"\r\n"),ct);
            List<string> linhas=[];
            int bytes=0;
            for(int i=0;i<64;i++)
            {
                string l=await Linha();
                bytes+=l.Length;
                if(bytes>65536 || l.EndsWith('}') || l.StartsWith('+'))throw new InvalidDataException("Resposta IMAP inesperada.");
                if(l.StartsWith(marca+" ",StringComparison.Ordinal))
                {
                    string estado=l[(marca.Length+1)..].Split(' ',2)[0];
                    if(!estado.Equals("OK",StringComparison.OrdinalIgnoreCase))throw new IOException("Comando IMAP recusado.");
                    return linhas.ToArray();
                }
                linhas.Add(l);
            }
            throw new InvalidDataException();
        }
        if(!(await Linha()).StartsWith("* OK",StringComparison.OrdinalIgnoreCase))throw new IOException();
        if(oauth)await OAuthDeEmail.AutenticarAsync(tls,"imap",usuario,senha,ct);
        else await Comando("LOGIN "+Aspas(usuario)+" "+Aspas(senha));
        await Comando("EXAMINE INBOX");
        var id=Guid.NewGuid();
        long inicio=Stopwatch.GetTimestamp();
        await new CanalSmtpSeguro(conf).EnviarAsync(new(id,DateTimeOffset.UtcNow,"sensor-email",
            SeveridadeDeNotificacao.Informativa,"Verificação de entrega "+id.ToString("N"),
            "Mensagem automática de teste da transação de e-mail. Caixa dedicada ao monitoramento.",
            new Dictionary<string,string>()),ct);
        while(Stopwatch.GetElapsedTime(inicio)<TimeSpan.FromSeconds(75))
        {
            await Comando("NOOP");
            var linhas=await Comando("UID SEARCH HEADER Message-ID \"<"+id.ToString("D")+"@netgatewaysaver.invalid>\"");
            bool achou=linhas.Where(l=>l.StartsWith("* SEARCH ",StringComparison.OrdinalIgnoreCase))
                .SelectMany(l=>l[9..].Split(' ',StringSplitOptions.RemoveEmptyEntries))
                .Any(x=>uint.TryParse(x,NumberStyles.None,CultureInfo.InvariantCulture,out var uid)&&uid>0);
            if(achou)return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
            await Task.Delay(TimeSpan.FromSeconds(3),ct);
        }
        throw new TimeoutException("A mensagem de teste não foi localizada no INBOX.");
    }
}
