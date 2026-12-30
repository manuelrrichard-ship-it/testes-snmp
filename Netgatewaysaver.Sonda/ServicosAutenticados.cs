using System.Diagnostics;
using System.Formats.Asn1;
using System.Globalization;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace Netgatewaysaver.Sonda;

internal static class ServicosAutenticados
{
    private static async Task<string> Linha(Stream s,CancellationToken ct)
    {
        using var ms=new MemoryStream();
        var b=new byte[1];
        while(ms.Length<4096)
        {
            await s.ReadExactlyAsync(b,ct);
            if(b[0]==10)return Encoding.UTF8.GetString(ms.ToArray()).TrimEnd('\r');
            ms.WriteByte(b[0]);
        }
        throw new InvalidDataException();
    }

    private static string Texto(string s,int max=512)
    {
        if(s.Length>max||s.Any(char.IsControl))throw new InvalidDataException();
        return s;
    }
    private static string Aspas(string s)=>"\""+Texto(s).Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
    private static Task Enviar(Stream stream,string linha,CancellationToken ct)=>
        stream.WriteAsync(Encoding.UTF8.GetBytes(linha+"\r\n").AsMemory(),ct).AsTask();

    internal static async Task<(double,string)> EmailAsync(Medicao m,CancellationToken ct)
    {
        long inicio=Stopwatch.GetTimestamp();
        bool oauth=Medicao.TipoEmailOAuth(m.Tipo);
        string tipo=oauth?m.Tipo[..^6]:m.Tipo;
        bool pop=tipo.StartsWith("pop3s.",StringComparison.Ordinal);
        string? token=null;
        if(oauth)
        {
            using var doc=JsonDocument.Parse(m.Credencial(),new JsonDocumentOptions{MaxDepth=8});
            var identidade=new OAuthDeEmail(doc.RootElement);
            identidade.Vincular(pop?"pop":"imap",m.Alvo,m.Porta!.Value,m.Campo);
            token=await identidade.ObterTokenAsync(ct);
        }
        using var cliente=new TcpClient();
        await cliente.ConnectAsync(m.Alvo,m.Porta!.Value,ct);
        using var tls=new SslStream(cliente.GetStream());
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=m.Alvo,
            EnabledSslProtocols=System.Security.Authentication.SslProtocols.Tls12|System.Security.Authentication.SslProtocols.Tls13,
            CertificateRevocationCheckMode=System.Security.Cryptography.X509Certificates.X509RevocationMode.Online},ct);
        if(pop)
        {
            async Task<string> Ok()
            {
                var r=await Linha(tls,ct);
                if(r!="+OK"&&!r.StartsWith("+OK ",StringComparison.OrdinalIgnoreCase))throw new IOException();
                return r;
            }
            await Ok();
            if(oauth)await OAuthDeEmail.AutenticarAsync(tls,"pop",m.Campo,token!,ct);
            else
            {
                await Enviar(tls,"USER "+Texto(m.Campo),ct);await Ok();
                await Enviar(tls,"PASS "+Texto(m.Credencial()),ct);await Ok();
            }
            if(tipo=="pop3s.login")return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
            await Enviar(tls,"STAT",ct);
            var p=(await Ok()).Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if(p.Length<3 || !long.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out long mensagens) ||
                !long.TryParse(p[2],NumberStyles.None,CultureInfo.InvariantCulture,out long bytes))throw new InvalidDataException();
            return tipo=="pop3s.bytes"?(bytes,"bytes"):(mensagens,"mensagens");
        }
        var saudacao=await Linha(tls,ct);
        if(!saudacao.StartsWith("* OK",StringComparison.OrdinalIgnoreCase))throw new IOException();
        async Task<string[]> Imap(string marca)
        {
            List<string> linhas=[];
            for(int i=0;i<64;i++)
            {
                var l=await Linha(tls,ct);
                if(l.StartsWith(marca+" ",StringComparison.Ordinal))
                {
                    if(!l.StartsWith(marca+" OK",StringComparison.OrdinalIgnoreCase))throw new IOException();
                    return linhas.ToArray();
                }
                if(l.EndsWith('}')||l.StartsWith('+'))throw new InvalidDataException();
                linhas.Add(l);
            }
            throw new InvalidDataException();
        }
        if(oauth)await OAuthDeEmail.AutenticarAsync(tls,"imap",m.Campo,token!,ct);
        else
        {
            await Enviar(tls,"A1 LOGIN "+Aspas(m.Campo)+" "+Aspas(m.Credencial()),ct);
            await Imap("A1");
        }
        if(tipo=="imaps.login")return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
        await Enviar(tls,"A2 STATUS INBOX (MESSAGES UNSEEN)",ct);
        var status=string.Join("\n",await Imap("A2"));
        var chave=tipo=="imaps.naolidas"?"UNSEEN":"MESSAGES";
        var r=Regex.Match(status,@"\b"+chave+@"\s+([0-9]{1,18})\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        if(!r.Success)throw new InvalidDataException();
        return (long.Parse(r.Groups[1].Value,CultureInfo.InvariantCulture),"mensagens");
    }

    internal static async Task<(double,string)> RedisAsync(Medicao m,CancellationToken ct)
    {
        long inicio=Stopwatch.GetTimestamp();
        using var cliente=new TcpClient();
        await cliente.ConnectAsync(m.Alvo,m.Porta!.Value,ct);
        using var tls=new SslStream(cliente.GetStream());
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=m.Alvo},ct);
        async Task<string> Comando(params string[] partes)
        {
            using var buffer=new MemoryStream();
            void Gravar(string s)=>buffer.Write(Encoding.UTF8.GetBytes(s));
            Gravar("*"+partes.Length.ToString(CultureInfo.InvariantCulture)+"\r\n");
            foreach(var p in partes)
            {
                var n=Encoding.UTF8.GetByteCount(p);
                if(n>2048)throw new InvalidDataException();
                Gravar("$"+n.ToString(CultureInfo.InvariantCulture)+"\r\n"+p+"\r\n");
            }
            await tls.WriteAsync(buffer.ToArray(),ct);
            var linha=await Linha(tls,ct);
            if(linha.StartsWith('-'))throw new IOException();
            return linha;
        }
        if(m.Segredo.Length>0)
        {
            string resposta=m.Campo.Length==0?await Comando("AUTH",m.Credencial()):await Comando("AUTH",m.Campo,m.Credencial());
            if(resposta!="+OK")throw new IOException();
        }
        if(m.Tipo=="redis.tls")
        {
            if(await Comando("PING")!="+PONG")throw new IOException();
            return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
        }
        if(m.Tipo=="redis.chaves")
        {
            var l=await Comando("DBSIZE");
            if(!l.StartsWith(':')||!long.TryParse(l.AsSpan(1),NumberStyles.None,CultureInfo.InvariantCulture,out long n))
                throw new InvalidDataException();
            return (n,"chaves");
        }
        throw new InvalidDataException();
    }

    internal static Asn1Tag Aplicacao(int numero)=>new(TagClass.Application,numero,true);
    private enum ResultadoLdap {Sucesso=0,Outro=80}

    internal static async Task<AsnReader> QuadroAsync(Stream s,CancellationToken ct)
    {
        var inicio=new byte[2];await s.ReadExactlyAsync(inicio,ct);
        if(inicio[0]!=0x30)throw new InvalidDataException();
        int n=inicio[1]&0x7f;
        byte[] extra=[];
        if(inicio[1]>=128)
        {
            if(n is <1 or >3)throw new InvalidDataException();
            extra=new byte[n];await s.ReadExactlyAsync(extra,ct);
            n=0;foreach(byte b in extra)n=n*256+b;
        }
        if(n is <1 or >65536)throw new InvalidDataException();
        byte[] quadro=new byte[2+extra.Length+n];inicio.CopyTo(quadro,0);extra.CopyTo(quadro,2);
        await s.ReadExactlyAsync(quadro.AsMemory(2+extra.Length,n),ct);
        return new AsnReader(quadro,AsnEncodingRules.BER).ReadSequence();
    }

    internal static byte[] Ldap(int id,Asn1Tag op,Action<AsnWriter> preencher)
    {
        var w=new AsnWriter(AsnEncodingRules.BER);
        w.PushSequence();w.WriteInteger(id);
        w.PushSequence(op);preencher(w);w.PopSequence(op);w.PopSequence();
        return w.Encode();
    }
    internal static void Sucesso(AsnReader mensagem,int tag)
    {
        var op=mensagem.ReadSequence(Aplicacao(tag));
        if(op.ReadEnumeratedValue<ResultadoLdap>()!=ResultadoLdap.Sucesso)throw new IOException();
        op.ReadOctetString();op.ReadOctetString();
    }

    internal static async Task<(double,string)> LdapAsync(Medicao m,CancellationToken ct)
    {
        long inicio=Stopwatch.GetTimestamp();
        using var cliente=new TcpClient();
        await cliente.ConnectAsync(m.Alvo,m.Porta!.Value,ct);
        using var tls=new SslStream(cliente.GetStream());
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=m.Alvo},ct);
        bool anonimo=m.Segredo.Length==0;
        string senha=anonimo?"":m.Credencial();
        if(!anonimo && senha.Length==0)throw new InvalidDataException();
        await tls.WriteAsync(Ldap(1,Aplicacao(0),w=>{
            w.WriteInteger(3);
            w.WriteOctetString(Encoding.UTF8.GetBytes(anonimo?"":m.Campo));
            w.WriteOctetString(Encoding.UTF8.GetBytes(senha),new Asn1Tag(TagClass.ContextSpecific,0));
        }),ct);
        var resposta=await QuadroAsync(tls,ct);
        if(resposta.ReadInteger()!=1)throw new InvalidDataException();
        Sucesso(resposta,1);
        if(m.Tipo=="ldaps.bind")return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
        await tls.WriteAsync(Ldap(2,Aplicacao(3),w=>{
            w.WriteOctetString([]);
            w.WriteEnumeratedValue(Escopo.Base);
            w.WriteEnumeratedValue(Alias.Nunca);
            w.WriteInteger(1);w.WriteInteger(4);w.WriteBoolean(false);
            w.WriteOctetString("objectClass"u8,new Asn1Tag(TagClass.ContextSpecific,7));
            w.PushSequence();w.WriteOctetString("supportedLDAPVersion"u8);w.PopSequence();
        }),ct);
        bool recebeu=false;
        for(int i=0;i<4;i++)
        {
            var msg=await QuadroAsync(tls,ct);
            if(msg.ReadInteger()!=2)throw new InvalidDataException();
            if(msg.PeekTag().HasSameClassAndValue(Aplicacao(4)))
            {
                var entrada=msg.ReadSequence(Aplicacao(4));
                entrada.ReadOctetString();
                var atributos=entrada.ReadSequence();
                recebeu|=atributos.HasData;
            }
            else if(msg.PeekTag().HasSameClassAndValue(Aplicacao(5)))
            {
                Sucesso(msg,5);
                if(!recebeu)throw new IOException();
                return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
            }
            else throw new InvalidDataException();
        }
        throw new InvalidDataException();
    }
    private enum Escopo {Base=0}
    private enum Alias {Nunca=0}
}
