using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Netgatewaysaver.Sonda;

internal static class ColetorMqtt
{
    private static readonly UTF8Encoding Utf8=new(false,true);
    private const int LimitePacote=65536;
    private sealed record Conta(string Host,int Porta,string Usuario,string Senha,string[] Topicos,
        bool AceitarRetido=false,bool PublicarTeste=false)
    {
        public override string ToString()=>"MQTT [protegido]";
    }
    private sealed record Publicacao(string Topico,byte[] Dados,bool Retido);
    private sealed record Quadro(byte Cabecalho,byte[] Dados);

    private static Conta Configurar(Medicao m,ConsultaMqtt consulta)
    {
        string segredo=m.Credencial();
        if(segredo.Length>16384)throw new InvalidDataException("Credencial MQTT excede o limite.");
        var conta=JsonSerializer.Deserialize<Conta>(segredo,new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=6
        })??throw new InvalidDataException();
        if(!string.Equals(conta.Host,m.Alvo,StringComparison.OrdinalIgnoreCase) || conta.Porta!=m.Porta ||
           conta.Topicos is not {Length:>=1 and <=32} || conta.Topicos.Any(t=>!ConsultaMqtt.TopicoValido(t)) ||
           consulta.Topicos.Any(t=>!conta.Topicos.Contains(t,StringComparer.Ordinal)) ||
           conta.Usuario is not {Length:>=1 and <=128} || conta.Usuario.Any(char.IsControl) ||
           conta.Senha is not {Length:>=1 and <=512} || conta.Senha.Contains('\0') ||
           m.Tipo=="mqtt.roundtrip"&&!conta.PublicarTeste)throw new InvalidDataException("Destino ou operação MQTT não autorizado localmente.");
        return conta;
    }
    private static void Numero(Stream s,ushort n)
    {
        Span<byte> b=stackalloc byte[2];BinaryPrimitives.WriteUInt16BigEndian(b,n);s.Write(b);
    }
    private static void Texto(Stream s,string texto)
    {
        byte[] b=Utf8.GetBytes(texto);
        if(b.Length>4096 || texto.Contains('\0'))throw new InvalidDataException();
        try{Numero(s,(ushort)b.Length);s.Write(b);}
        finally{CryptographicOperations.ZeroMemory(b);}
    }
    private static async Task EnviarAsync(Stream s,byte cabecalho,byte[] carga,CancellationToken ct)
    {
        if(carga.Length>LimitePacote)throw new InvalidDataException();
        using var pacote=new MemoryStream();
        pacote.WriteByte(cabecalho);
        int n=carga.Length;
        do
        {
            int d=n%128;n/=128;pacote.WriteByte((byte)(d|(n>0?128:0)));
        }while(n>0);
        pacote.Write(carga);
        byte[] envio=pacote.ToArray();
        try{await s.WriteAsync(envio,ct);}
        finally
        {
            CryptographicOperations.ZeroMemory(envio);
            if(pacote.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());
        }
    }
    private static async Task<Quadro> LerAsync(Stream s,CancellationToken ct)
    {
        byte[] b=new byte[1];await s.ReadExactlyAsync(b,ct);byte cab=b[0];
        int n=0,multiplicador=1;
        for(int i=0;i<4;i++)
        {
            await s.ReadExactlyAsync(b,ct);
            n+=(b[0]&127)*multiplicador;
            if(n>LimitePacote)throw new InvalidDataException("Pacote MQTT excede 64 KiB.");
            if((b[0]&128)==0)
            {
                if(i>0&&(b[0]&127)==0)throw new InvalidDataException("Comprimento MQTT inválido.");
                byte[] dados=new byte[n];await s.ReadExactlyAsync(dados,ct);return new(cab,dados);
            }
            multiplicador*=128;
        }
        throw new InvalidDataException("Comprimento MQTT inválido.");
    }
    private static Publicacao Interpretar(Quadro q,IReadOnlySet<string> topicos)
    {
        if((q.Cabecalho&0xfe)!=0x30 || q.Dados.Length<3)
            throw new InvalidDataException("Esperava publicação MQTT QoS 0.");
        int n=BinaryPrimitives.ReadUInt16BigEndian(q.Dados);
        if(n<1 || n>q.Dados.Length-2)throw new InvalidDataException();
        string topico=Utf8.GetString(q.Dados,2,n);
        if(!topicos.Contains(topico))throw new InvalidDataException("Publicação fora dos tópicos autorizados.");
        return new(topico,q.Dados[(2+n)..],(q.Cabecalho&1)!=0);
    }
    private static async Task ConectarAsync(Stream s,Conta conta,CancellationToken ct)
    {
        using var carga=new MemoryStream();
        Texto(carga,"MQTT");carga.WriteByte(4);carga.WriteByte(0xc2);
        Numero(carga,30);
        Texto(carga,"ngs"+Convert.ToHexString(RandomNumberGenerator.GetBytes(9)));
        Texto(carga,conta.Usuario);Texto(carga,conta.Senha);
        byte[] dados=carga.ToArray();
        try{await EnviarAsync(s,0x10,dados,ct);}
        finally
        {
            CryptographicOperations.ZeroMemory(dados);
            if(carga.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());
        }
        var q=await LerAsync(s,ct);
        if(q.Cabecalho!=0x20 || !q.Dados.AsSpan().SequenceEqual(new byte[]{0,0}))
            throw new IOException("Conexão MQTT recusada.");
    }
    private static async Task<List<Publicacao>> AssinarAsync(Stream s,HashSet<string> topicos,CancellationToken ct)
    {
        using var carga=new MemoryStream();
        Numero(carga,1);
        foreach(string t in topicos){Texto(carga,t);carga.WriteByte(0);}
        await EnviarAsync(s,0x82,carga.ToArray(),ct);
        List<Publicacao> antes=[];
        int bytes=0;
        for(int i=0;i<33;i++)
        {
            var q=await LerAsync(s,ct);
            if(q.Cabecalho==0x90)
            {
                if(q.Dados.Length!=2+topicos.Count || BinaryPrimitives.ReadUInt16BigEndian(q.Dados)!=1 ||
                   q.Dados.Skip(2).Any(x=>x!=0))throw new IOException("Subscrição MQTT recusada.");
                return antes;
            }
            var p=Interpretar(q,topicos);
            bytes+=p.Dados.Length;
            if(bytes>LimitePacote)throw new InvalidDataException("Publicações iniciais excedem o limite.");
            antes.Add(p);
        }
        throw new InvalidDataException("SUBACK não recebido.");
    }
    private static double Valor(Publicacao p,string? caminho)
    {
        if(caminho==null)
        {
            if(!double.TryParse(Utf8.GetString(p.Dados),NumberStyles.Float,CultureInfo.InvariantCulture,out double n) || !double.IsFinite(n))
                throw new InvalidDataException("Mensagem MQTT não contém número finito.");
            return n;
        }
        using var doc=JsonDocument.Parse(p.Dados,new JsonDocumentOptions{MaxDepth=24});
        var e=doc.RootElement;
        foreach(string token in caminho.Split('/').Skip(1))
        {
            string chave=token.Replace("~1","/",StringComparison.Ordinal).Replace("~0","~",StringComparison.Ordinal);
            if(e.ValueKind==JsonValueKind.Object)
            {
                if(!e.TryGetProperty(chave,out JsonElement filho))throw new InvalidDataException("Campo JSON ausente.");
                e=filho;
            }
            else if(e.ValueKind==JsonValueKind.Array && int.TryParse(chave,NumberStyles.None,CultureInfo.InvariantCulture,out int pos) &&
                pos>=0 && pos<e.GetArrayLength())e=e[pos];
            else throw new InvalidDataException("Caminho JSON não encontrado.");
        }
        if(e.ValueKind==JsonValueKind.True)return 1;
        if(e.ValueKind==JsonValueKind.False)return 0;
        if(e.ValueKind!=JsonValueKind.Number || !e.TryGetDouble(out double v) || !double.IsFinite(v))throw new InvalidDataException("Canal JSON não numérico.");
        return v;
    }

    internal static async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaMqtt.Validar(m))throw new InvalidDataException();
        var consulta=ConsultaMqtt.Interpretar(m.Tipo,m.Campo)!;
        var conta=Configurar(m,consulta);
        using var tcp=new TcpClient();await tcp.ConnectAsync(m.Alvo,conta.Porta,ct);
        using var tls=new SslStream(tcp.GetStream());
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost=m.Alvo,EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13,
            CertificateRevocationCheckMode=X509RevocationMode.Online
        },ct);
        await ConectarAsync(tls,conta,ct);
        var assinados=consulta.Topicos.ToHashSet(StringComparer.Ordinal);
        var iniciais=await AssinarAsync(tls,assinados,ct);
        if(m.Tipo=="mqtt.roundtrip")
        {
            byte[] nonce=RandomNumberGenerator.GetBytes(24);
            using var carga=new MemoryStream();
            Texto(carga,consulta.Topicos[0]);carga.Write(nonce);
            long inicio=Stopwatch.GetTimestamp();
            await EnviarAsync(tls,0x30,carga.ToArray(),ct);
            for(int i=0;i<1024;i++)
            {
                var p=Interpretar(await LerAsync(tls,ct),assinados);
                if(!p.Retido && p.Dados.AsSpan().SequenceEqual(nonce))
                    return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
            }
            throw new IOException("Eco MQTT não confirmado.");
        }
        if(m.Tipo is "mqtt.valor" or "mqtt.json")
        {
            foreach(var p in iniciais)
                if(!p.Retido || conta.AceitarRetido)return (Valor(p,consulta.Caminho),m.Unidade);
            for(int i=0;i<1024;i++)
            {
                var p=Interpretar(await LerAsync(tls,ct),assinados);
                if(!p.Retido || conta.AceitarRetido)return (Valor(p,consulta.Caminho),m.Unidade);
            }
            throw new InvalidDataException("Sem publicação elegível.");
        }

        long mensagens=0,bytes=0,quadros=0,bytesTotais=0;
        HashSet<string> ativos=new(StringComparer.Ordinal);
        using var janela=CancellationTokenSource.CreateLinkedTokenSource(ct);
        janela.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            while(true)
            {
                var p=Interpretar(await LerAsync(tls,janela.Token),assinados);
                if(++quadros>10000 || (bytesTotais+=p.Dados.Length)>16777216)
                    throw new InvalidDataException("Janela MQTT excedeu o limite de tráfego.");
                if(p.Retido)continue;
                mensagens++;bytes+=p.Dados.Length;
                ativos.Add(p.Topico);
            }
        }
        catch(OperationCanceledException) when(janela.IsCancellationRequested&&!ct.IsCancellationRequested){}
        return m.Tipo switch
        {
            "mqtt.mensagens"=>(mensagens,"mensagens"),
            "mqtt.bytes"=>(bytes,"bytes"),
            "mqtt.topicos"=>(ativos.Count,"tópicos"),
            _=>throw new InvalidDataException()
        };
    }
}
