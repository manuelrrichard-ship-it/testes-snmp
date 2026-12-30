using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Netgatewaysaver.Sonda;

internal sealed class QualidadeRtp
{
    private sealed record Amostra(int Pacotes,double Perda,double Jitter,int Duplicados);
    private readonly Dictionary<(string,int,string),(long,Task<Amostra>)> cache=[];

    internal async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaRtp.Validar(m))throw new InvalidDataException();
        var c=ConsultaRtp.Interpretar(m.Campo)!;
        var origem=IPAddress.Parse(m.Alvo);
        if(!(Environment.GetEnvironmentVariable("NGS_RTP_ORIGENS")??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Contains(origem.ToString(),StringComparer.Ordinal))throw new InvalidDataException("Origem RTP não autorizada.");
        var autorizados=(Environment.GetEnvironmentVariable("NGS_RTP_BIND")??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var binds=autorizados.Where(x=>IPEndPoint.TryParse(x,out var ep)&&ep.Port==m.Porta &&
            ConsultaModbus.EnderecoPrivado(ep.Address.ToString())).Select(IPEndPoint.Parse).ToArray();
        if(binds.Length!=1)throw new InvalidDataException("Porta RTP precisa de um endereço de escuta local explícito.");
        var chave=(origem.ToString(),m.Porta!.Value,m.Campo);
        Task<Amostra> tarefa;
        lock(cache)
        {
            if(cache.Count>32)
                foreach(var k in cache.Where(x=>x.Value.Item2.IsCompleted).Select(x=>x.Key).ToArray())cache.Remove(k);
            if(!cache.TryGetValue(chave,out var anterior) || Stopwatch.GetElapsedTime(anterior.Item1)>TimeSpan.FromSeconds(8))
                cache[chave]=(Stopwatch.GetTimestamp(),ColetarAsync(binds[0],origem,c,ct));
            tarefa=cache[chave].Item2;
        }
        var r=await tarefa.WaitAsync(ct);
        return m.Tipo switch
        {
            "rtp.pacotes"=>(r.Pacotes,"pacotes"),
            "rtp.perda"=>(r.Perda,"%"),
            "rtp.jitter"=>(r.Jitter,"ms"),
            "rtp.duplicados"=>(r.Duplicados,"pacotes"),
            "rtp.mos"=>(Mos(c.Atraso+2*r.Jitter,r.Perda),"MOS estimado"),
            _=>throw new InvalidDataException()
        };
    }

    private static async Task<Amostra> ColetarAsync(IPEndPoint bind,IPAddress origem,ConsultaRtp c,CancellationToken ct)
    {
        using var udp=new UdpClient(AddressFamily.InterNetwork);
        udp.Client.ExclusiveAddressUse=true;
        udp.Client.Bind(bind);
        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(5));
        var unicos=new HashSet<long>();
        long maior=0,menor=0,prev=0;
        uint timestampAnterior=0;
        int duplicados=0;
        double jitter=0;
        bool iniciado=false;
        while(!prazo.IsCancellationRequested && unicos.Count<5000)
        {
            UdpReceiveResult pacote;
            try{pacote=await udp.ReceiveAsync(prazo.Token);}
            catch(OperationCanceledException)when(!ct.IsCancellationRequested){break;}
            long chegada=Stopwatch.GetTimestamp();
            var b=pacote.Buffer;
            if(!pacote.RemoteEndPoint.Address.Equals(origem) || b.Length<12 || (b[0]>>6)!=2 ||
                (b[1]&127)!=c.Payload || BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(8))!=c.Ssrc)continue;
            int cab=12+4*(b[0]&15);
            if(cab>b.Length)continue;
            if((b[0]&16)!=0)
            {
                if(cab+4>b.Length)continue;
                cab+=4+4*BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(cab+2));
                if(cab>b.Length)continue;
            }
            int padding=(b[0]&32)!=0?b[^1]:0;
            if((b[0]&32)!=0 && padding==0 || cab+padding>=b.Length)continue;
            ushort seq=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(2));
            uint timestamp=BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(4));
            long estendido=iniciado?maior+unchecked((short)(seq-(ushort)maior)):seq;
            if(iniciado && Math.Abs(estendido-maior)>2048)throw new InvalidDataException("Descontinuidade da sessão RTP.");
            if(!unicos.Add(estendido)){duplicados++;continue;}
            if(!iniciado){menor=maior=estendido;iniciado=true;}
            else
            {
                menor=Math.Min(menor,estendido);
                maior=Math.Max(maior,estendido);
                double dif=Stopwatch.GetElapsedTime(prev,chegada).TotalSeconds*c.Relogio-unchecked((int)(timestamp-timestampAnterior));
                jitter+=(Math.Abs(dif)-jitter)/16;
            }
            prev=chegada;timestampAnterior=timestamp;
        }
        ct.ThrowIfCancellationRequested();
        if(unicos.Count<20)throw new InvalidDataException("Amostra RTP insuficiente (mínimo 20 pacotes válidos).");
        long esperados=maior-menor+1;
        return new(unicos.Count,100d*(esperados-unicos.Count)/esperados,1000*jitter/c.Relogio,duplicados);
    }

    internal static double Mos(double atraso,double perda)
    {
        double id=0.024*atraso+0.11*Math.Max(0,atraso-177.3);
        double ie=95*perda/(perda+25.1);
        double r=Math.Clamp(93.2-id-ie,0,100);
        return Math.Clamp(1+0.035*r+7e-6*r*(r-60)*(100-r),1,4.5);
    }
}
