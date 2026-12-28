using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Netgatewaysaver.Sonda;

internal sealed class QualidadeRtcp
{
    private readonly Dictionary<(string,int,string),(long Inicio,Task<Dictionary<string,(double,string)>> Tarefa)> cache=[];

    internal async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaRtcp.Validar(m))throw new InvalidDataException();
        var c=ConsultaRtcp.Interpretar(m.Campo)!;
        var origem=IPAddress.Parse(m.Alvo);
        if(!(Environment.GetEnvironmentVariable("NGS_RTCP_ORIGENS")??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Contains(origem.ToString(),StringComparer.Ordinal))throw new InvalidDataException("Origem RTCP não autorizada.");
        var binds=(Environment.GetEnvironmentVariable("NGS_RTCP_BIND")??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Where(x=>IPEndPoint.TryParse(x,out var ep) && ep.Port==m.Porta && ConsultaModbus.EnderecoPrivado(ep.Address.ToString()))
            .Select(IPEndPoint.Parse).ToArray();
        if(binds.Length!=1)throw new InvalidDataException("Defina o endereço de escuta RTCP local explícito.");
        var chave=(origem.ToString(),m.Porta!.Value,m.Campo);
        Task<Dictionary<string,(double,string)>> tarefa;
        lock(cache)
        {
            foreach(var k in cache.Where(x=>x.Value.Tarefa.IsCompleted && Stopwatch.GetElapsedTime(x.Value.Inicio)>TimeSpan.FromSeconds(13))
                .Select(x=>x.Key).ToArray())cache.Remove(k);
            if(!cache.TryGetValue(chave,out var anterior))
            {
                if(cache.Count>=8)throw new InvalidDataException("Limite de sessões RTCP.");
                anterior=(Stopwatch.GetTimestamp(),ColetarAsync(binds[0],origem,c,ct));
                cache.Add(chave,anterior);
            }
            tarefa=anterior.Tarefa;
        }
        var r=await tarefa.WaitAsync(ct);
        if(!r.TryGetValue(m.Tipo,out var valor))throw new InvalidDataException("Métrica RTCP não reportada ou indisponível nesta janela.");
        return valor;
    }

    private static async Task<Dictionary<string,(double,string)>> ColetarAsync(IPEndPoint bind,IPAddress origem,ConsultaRtcp c,CancellationToken ct)
    {
        using var udp=new UdpClient(AddressFamily.InterNetwork);
        udp.Client.ExclusiveAddressUse=true;
        udp.Client.Bind(bind);
        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(6));
        Dictionary<string,(double,string)> ultimoRR=[],ultimoXR=[];
        for(int i=0;i<512 && !prazo.IsCancellationRequested;i++)
        {
            UdpReceiveResult datagrama;
            try{datagrama=await udp.ReceiveAsync(prazo.Token);}
            catch(OperationCanceledException)when(!ct.IsCancellationRequested){break;}
            if(!datagrama.RemoteEndPoint.Address.Equals(origem) || !Interpretar(datagrama.Buffer,c,out var rr,out var xr))continue;
            if(rr.Count>0)ultimoRR=rr;
            if(xr.Count>0)ultimoXR=xr;
        }
        ct.ThrowIfCancellationRequested();
        if(ultimoRR.Count==0 && ultimoXR.Count==0)throw new InvalidDataException("Nenhum relatório RTCP válido da sessão configurada.");
        foreach(var par in ultimoXR)ultimoRR[par.Key]=par.Value;
        return ultimoRR;
    }

    internal static bool Interpretar(ReadOnlySpan<byte> dados,ConsultaRtcp c,out Dictionary<string,(double,string)> rr,
        out Dictionary<string,(double,string)> xr)
    {
        rr=[];xr=[];
        if(dados.Length is <8 or >8192 || dados.Length%4!=0)return false;
        for(int pos=0;pos<dados.Length;)
        {
            var restante=dados[pos..];
            if(restante.Length<4 || restante[0]>>6!=2 || restante[1] is <192 or >223)return false;
            int tamanho=4*(U16(restante,2)+1);
            if(tamanho>restante.Length)return false;
            var p=restante[..tamanho];
            pos+=tamanho;
            if((p[0]&32)!=0)
            {
                int padding=p[^1];
                if(pos!=dados.Length || padding==0 || padding>p.Length-4)return false;
                p=p[..^padding];
            }
            if(p[1] is 200 or 201)
            {
                int inicio=p[1]==200?28:8, quantidade=p[0]&31;
                if(p.Length<inicio+24*quantidade)return false;
                if(U32(p,4)!=c.Emissor)continue;
                for(int i=0;i<quantidade;i++)
                {
                    var bloco=p.Slice(inicio+i*24,24);
                    if(U32(bloco,0)!=c.Fluxo)continue;
                    int acumulada=bloco[5]<<16|bloco[6]<<8|bloco[7];
                    if((acumulada&0x800000)!=0)acumulada-=0x1000000;
                    rr["rtcp.perda"]=(bloco[4]*100d/256,"%");
                    rr["rtcp.perdidos"]=(acumulada,"pacotes");
                    rr["rtcp.jitter"]=(1000d*U32(bloco,12)/c.Relogio,"ms");
                    rr.Remove("rtcp.dlsr");
                    if(U32(bloco,16)!=0)rr["rtcp.dlsr"]=(1000d*U32(bloco,20)/65536,"ms");
                }
            }
            else if(p[1]==207)
            {
                if(p.Length<8)return false;
                bool corresponde=U32(p,4)==c.Emissor;
                for(int k=8;k<p.Length;)
                {
                    if(p.Length-k<4)return false;
                    int comprimento=4*(U16(p,k+2)+1);
                    if(comprimento>p.Length-k)return false;
                    var b=p.Slice(k,comprimento);
                    k+=comprimento;
                    if(b[0]!=7)continue;
                    if(b.Length!=36)return false;
                    if(!corresponde || U32(b,4)!=c.Fluxo)continue;
                    xr.Clear();
                    xr["rtcp.xr.perda"]=(b[8]*100d/256,"%");
                    xr["rtcp.xr.descarte"]=(b[9]*100d/256,"%");
                    xr["rtcp.xr.rajada"]=(U16(b,12),"ms");
                    xr["rtcp.xr.intervalo"]=(U16(b,14),"ms");
                    if(U16(b,16)>0)xr["rtcp.xr.rtt"]=(U16(b,16),"ms");
                    if(U16(b,18)>0)xr["rtcp.xr.atrasoterminal"]=(U16(b,18),"ms");
                    if(b[24]<=100)xr["rtcp.xr.r"]=(b[24],"R");
                    if(b[26] is >=10 and <=50)xr["rtcp.xr.moslq"]=(b[26]/10d,"MOS reportado");
                    if(b[27] is >=10 and <=50)xr["rtcp.xr.moscq"]=(b[27]/10d,"MOS reportado");
                    xr["rtcp.xr.buffer"]=(U16(b,30),"ms");
                    xr["rtcp.xr.buffermax"]=(U16(b,32),"ms");
                }
            }
        }
        return true;
    }

    private static ushort U16(ReadOnlySpan<byte> b,int o)=>BinaryPrimitives.ReadUInt16BigEndian(b[o..]);
    private static uint U32(ReadOnlySpan<byte> b,int o)=>BinaryPrimitives.ReadUInt32BigEndian(b[o..]);
}
