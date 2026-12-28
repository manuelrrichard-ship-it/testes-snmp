using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Netgatewaysaver.Sonda;

internal static class ColetorDeProtocolos
{
    private static async Task<string> LinhaAsync(Stream s,CancellationToken ct)
    {
        using var dados=new MemoryStream();
        byte[] b=new byte[1];
        while(dados.Length<2048)
        {
            await s.ReadExactlyAsync(b,ct);
            if(b[0]==10)return Encoding.ASCII.GetString(dados.ToArray()).TrimEnd('\r');
            dados.WriteByte(b[0]);
        }
        throw new InvalidDataException();
    }

    private static async Task<string> RespostaAsync(Stream s,string codigo,CancellationToken ct)
    {
        string l=await LinhaAsync(s,ct);
        if(l.StartsWith(codigo+" ",StringComparison.Ordinal)||l==codigo)return l;
        if(!l.StartsWith(codigo+"-",StringComparison.Ordinal)) throw new IOException();
        for(int i=0;i<64;i++)
        {
            l=await LinhaAsync(s,ct);
            if(l.StartsWith(codigo+" ",StringComparison.Ordinal))return l;
        }
        throw new InvalidDataException();
    }
    private static Task EnviarAsync(Stream s,string comando,CancellationToken ct)=>
        s.WriteAsync(Encoding.UTF8.GetBytes(comando+"\r\n").AsMemory(),ct).AsTask();

    internal static async Task<(double,string)> FtpAsync(Medicao m,CancellationToken ct)
    {
        long inicio=Stopwatch.GetTimestamp();
        using var tcp=new TcpClient();
        await tcp.ConnectAsync(m.Alvo,m.Porta!.Value,ct);
        using var rede=tcp.GetStream();
        await RespostaAsync(rede,"220",ct);
        await EnviarAsync(rede,"AUTH TLS",ct);
        await RespostaAsync(rede,"234",ct);
        using var tls=new SslStream(rede);
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=m.Alvo},ct);
        if(m.Tipo=="ftps.login")
        {
            var senha=m.Credencial();
            if(senha.Length>512||senha.Any(char.IsControl))throw new InvalidDataException();
            await EnviarAsync(tls,"USER "+m.Campo,ct);
            string r=await LinhaAsync(tls,ct);
            if(r.StartsWith("331 ",StringComparison.Ordinal))
            {
                await EnviarAsync(tls,"PASS "+senha,ct);
                await RespostaAsync(tls,"230",ct);
            }
            else if(!r.StartsWith("230 ",StringComparison.Ordinal))throw new IOException();
            await EnviarAsync(tls,"PWD",ct);
            await RespostaAsync(tls,"257",ct);
        }
        return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
    }
    internal static async Task<(double,string)> SshAsync(Medicao m,CancellationToken ct)
    {
        long inicio=Stopwatch.GetTimestamp();
        using var tcp=new TcpClient();
        await tcp.ConnectAsync(m.Alvo,m.Porta!.Value,ct);
        for(int i=0;i<16;i++)
        {
            string l=await LinhaAsync(tcp.GetStream(),ct);
            if(l.StartsWith("SSH-2.0-",StringComparison.Ordinal)||l.StartsWith("SSH-1.99-",StringComparison.Ordinal))
                return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
        }
        throw new IOException();
    }

    internal static async Task<(double,string)> MqttAsync(Medicao m,CancellationToken ct)
    {
        long inicio=Stopwatch.GetTimestamp();
        using var tcp=new TcpClient();
        await tcp.ConnectAsync(m.Alvo,m.Porta!.Value,ct);
        using var tls=new SslStream(tcp.GetStream());
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=m.Alvo},ct);
        bool auth=m.Segredo.Length!=0;
        using var carga=new MemoryStream();
        void Texto(string s)
        {
            var b=Encoding.UTF8.GetBytes(s);
            if(b.Length>512 || s.Contains('\0'))throw new InvalidDataException();
            var tam=new byte[2];BinaryPrimitives.WriteUInt16BigEndian(tam,(ushort)b.Length);
            carga.Write(tam);carga.Write(b);
        }
        Texto("MQTT");carga.WriteByte(4);carga.WriteByte(auth?(byte)0xc2:(byte)2);
        carga.WriteByte(0);carga.WriteByte(15);
        Texto("ngs-"+Convert.ToHexString(RandomNumberGenerator.GetBytes(8)));
        if(auth){Texto(m.Campo);Texto(m.Credencial());}
        using var pacote=new MemoryStream();
        pacote.WriteByte(0x10);
        int n=(int)carga.Length;
        do{int digito=n%128;n/=128;pacote.WriteByte((byte)(digito|(n>0?128:0)));}while(n>0);
        pacote.Write(carga.ToArray());
        await tls.WriteAsync(pacote.ToArray(),ct);
        byte[] resp=new byte[4];await tls.ReadExactlyAsync(resp,ct);
        if(!resp.AsSpan().SequenceEqual(new byte[]{0x20,2,0,0}))throw new IOException();
        if(m.Tipo=="mqtt.ping")
        {
            inicio=Stopwatch.GetTimestamp();
            await tls.WriteAsync(new byte[]{0xc0,0},ct);
            await tls.ReadExactlyAsync(resp.AsMemory(0,2),ct);
            if(resp[0]!=0xd0||resp[1]!=0)throw new IOException();
        }
        await tls.WriteAsync(new byte[]{0xe0,0},ct);
        return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
    }

    internal static async Task<(double,string)> DnsAsync(Medicao m,CancellationToken ct)
    {
        var p=m.Campo.Split('|',StringSplitOptions.TrimEntries);
        if(p.Length!=2)throw new InvalidDataException();
        ushort tipo=p[1].ToUpperInvariant() switch {"A"=>1,"AAAA"=>28,"MX"=>15,"TXT"=>16,"NS"=>2,"SOA"=>6,"CNAME"=>5,_=>throw new InvalidDataException()};
        string dominio=new IdnMapping().GetAscii(p[0].TrimEnd('.')).ToLowerInvariant();
        if(dominio.Length>253||Uri.CheckHostName(dominio)!=UriHostNameType.Dns)throw new InvalidDataException();
        using var pergunta=new MemoryStream();
        ushort id=(ushort)RandomNumberGenerator.GetInt32(65536);
        void Numero(ushort x){byte[] b=new byte[2];BinaryPrimitives.WriteUInt16BigEndian(b,x);pergunta.Write(b);}
        Numero(id);Numero(0x0100);Numero(1);Numero(0);Numero(0);Numero(0);
        foreach(var parte in dominio.Split('.'))
        {
            if(parte.Length is <1 or >63)throw new InvalidDataException();
            pergunta.WriteByte((byte)parte.Length);pergunta.Write(Encoding.ASCII.GetBytes(parte));
        }
        pergunta.WriteByte(0);Numero(tipo);Numero(1);
        byte[] query=pergunta.ToArray(), tamanho=new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(tamanho,(ushort)query.Length);
        long inicio=Stopwatch.GetTimestamp();
        using var tcp=new TcpClient();
        await tcp.ConnectAsync(m.Alvo,m.Porta??53,ct);
        var stream=tcp.GetStream();await stream.WriteAsync(tamanho,ct);await stream.WriteAsync(query,ct);
        await stream.ReadExactlyAsync(tamanho,ct);
        int len=BinaryPrimitives.ReadUInt16BigEndian(tamanho);
        if(len<12)throw new InvalidDataException();
        byte[] resposta=new byte[len];await stream.ReadExactlyAsync(resposta,ct);
        ushort U(int pos)=>BinaryPrimitives.ReadUInt16BigEndian(resposta.AsSpan(pos,2));
        if(U(0)!=id||(U(2)&0xfa00)!=0x8000||U(4)!=1||(U(2)&15)!=0)throw new IOException();
        int cursor=12;
        string Nome(ref int pos)
        {
            List<string> partes=[];int indice=pos;
            bool salto=false;
            for(int i=0;i<128;i++)
            {
                if(indice>=resposta.Length)throw new InvalidDataException();
                int n=resposta[indice++];
                if(n==0){if(!salto)pos=indice;return string.Join(".",partes);}
                if((n&0xc0)==0xc0)
                {
                    if(indice>=resposta.Length)throw new InvalidDataException();
                    int alvo=(n&63)*256+resposta[indice++];
                    if(alvo>=indice-2)throw new InvalidDataException();
                    if(!salto)pos=indice;
                    salto=true;indice=alvo;continue;
                }
                if(n>63||indice+n>resposta.Length)throw new InvalidDataException();
                partes.Add(Encoding.ASCII.GetString(resposta,indice,n));indice+=n;
            }
            throw new InvalidDataException();
        }
        if(!string.Equals(Nome(ref cursor),dominio,StringComparison.OrdinalIgnoreCase)||cursor+4>len||U(cursor)!=tipo||U(cursor+2)!=1)
            throw new InvalidDataException();
        cursor+=4;
        int ocorrencias=0, menor=int.MaxValue;
        for(int i=0;i<U(6);i++)
        {
            Nome(ref cursor);
            if(cursor+10>len)throw new InvalidDataException();
            int rd=U(cursor+8);
            if(cursor+10+rd>len)throw new InvalidDataException();
            if(U(cursor)==tipo && U(cursor+2)==1)
            {
                uint ttl=BinaryPrimitives.ReadUInt32BigEndian(resposta.AsSpan(cursor+4,4));
                menor=Math.Min(menor,(int)Math.Min(ttl,int.MaxValue));
                ocorrencias++;
            }
            cursor+=10+rd;
        }
        if(ocorrencias==0)throw new IOException();
        return m.Tipo switch {"dns.ttl"=>(menor,"s"),"dns.registros"=>(ocorrencias,"registros"),_=>(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms")};
    }

    internal static async Task<(double,string)> TransacaoAsync(Medicao m,CancellationToken ct)
    {
        var raiz=new Uri(m.Alvo);
        using var cliente=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=true,UseProxy=false}){MaxResponseContentBufferSize=1048576};
        long inicio=Stopwatch.GetTimestamp();
        foreach(var caminho in m.Campo.Split('|',StringSplitOptions.TrimEntries))
        {
            if(!caminho.StartsWith('/')||caminho.StartsWith("//",StringComparison.Ordinal)||caminho.Contains('\\')||
                !Uri.TryCreate(raiz,caminho,out var uri)||uri.Scheme!=raiz.Scheme||uri.IdnHost!=raiz.IdnHost||uri.Port!=raiz.Port||uri.Fragment!="")
                throw new InvalidDataException();
            using var req=new HttpRequestMessage(HttpMethod.Get,uri);
            if(m.Segredo.Length>0)req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",m.Credencial());
            using var res=await cliente.SendAsync(req,ct);
            res.EnsureSuccessStatusCode();
        }
        return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
    }
}
