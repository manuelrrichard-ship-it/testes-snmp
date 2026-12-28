using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Netgatewaysaver.Sonda;

internal sealed class QualidadeUdp
{
    private sealed record Resultado(int Recebidos,double Media,double Variacao,double Pico);
    private readonly Dictionary<(string,int,string),(long Inicio,Task<Resultado> Medicao)> cache=new();
    private const int Total=20;
    private static byte[] Chave(string valor)
    {
        var bytes=Convert.FromHexString(valor);
        return bytes.Length==32?bytes:throw new InvalidDataException("Use chave de 32 bytes em hexadecimal.");
    }
    private static void Assinar(byte[] pacote,byte[] chave) =>
        HMACSHA256.HashData(chave,pacote.AsSpan(0,32),pacote.AsSpan(32));
    private static bool Valido(byte[] pacote,byte[] chave) =>
        pacote.Length==64 && CryptographicOperations.FixedTimeEquals(pacote.AsSpan(32),HMACSHA256.HashData(chave,pacote.AsSpan(0,32)));

    internal static async Task RefletirAsync(CancellationToken ct)
    {
        static string Ler(string k)=>Environment.GetEnvironmentVariable(k)??throw new InvalidDataException("Configure "+k);
        var bind=IPEndPoint.Parse(Ler("NGS_QOS_BIND"));
        var origens=Ler("NGS_QOS_SOURCES").Split(',',StringSplitOptions.TrimEntries).Select(IPAddress.Parse).ToHashSet();
        if (bind.Port<1024 || !PainelMovel.Privado(bind.Address) || origens.Count is 0 or >64 ||
            origens.Any(x=>!PainelMovel.Privado(x) || x.AddressFamily!=bind.AddressFamily)) throw new InvalidDataException();
        var chave=Chave(Ler("NGS_CRED_QOS"));
        using var udp=new UdpClient(bind);
        var limites=new Dictionary<IPAddress,(long Inicio,int N)>();
        while(!ct.IsCancellationRequested)
        {
            var req=await udp.ReceiveAsync(ct);
            var ip=req.RemoteEndPoint.Address;
            var b=req.Buffer;
            if (!origens.Contains(ip) || b.Length!=64 || b[0]!=1 || !Valido(b,chave)) continue;
            long instante=BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(2,8));
            long agora=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if(instante<agora-30 || instante>agora+30) continue;
            var l=limites.GetValueOrDefault(ip);
            if(l.Inicio!=agora) l=(agora,0);
            if(l.N>=80) continue;
            limites[ip]=(agora,l.N+1);
            b[0]=2;
            Assinar(b,chave);
            await udp.SendAsync(b,req.RemoteEndPoint,ct);
        }
    }

    internal async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        var k=(m.Alvo,m.Porta!.Value,m.Segredo);
        Task<Resultado> serie;
        lock(cache)
        {
            if(!cache.TryGetValue(k,out var anterior) || Stopwatch.GetElapsedTime(anterior.Inicio).TotalSeconds>3)
                cache[k]=(Stopwatch.GetTimestamp(),ColetarAsync(new IPEndPoint(IPAddress.Parse(m.Alvo),k.Item2),Chave(m.Credencial()),ct));
            serie=cache[k].Medicao;
        }
        var r=await serie.WaitAsync(ct);
        if(m.Tipo=="qos.perda") return (100d*(Total-r.Recebidos)/Total,"%");
        if(r.Recebidos<2) throw new IOException();
        return (m.Tipo switch {"qos.rtt"=>r.Media,"qos.pico"=>r.Pico,_=>r.Variacao},"ms");
    }

    private static async Task<Resultado> ColetarAsync(IPEndPoint destino,byte[] chave,CancellationToken ct)
    {
        using var udp=new UdpClient(destino.AddressFamily);
        udp.Connect(destino);
        var amostra=RandomNumberGenerator.GetBytes(64);
        amostra[0]=1;
        BinaryPrimitives.WriteInt64BigEndian(amostra.AsSpan(2),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var tempos=new List<double>();
        for(byte i=0;i<Total;i++)
        {
            amostra[1]=i;
            Assinar(amostra,chave);
            using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
            prazo.CancelAfter(250);
            long inicio=Stopwatch.GetTimestamp();
            try
            {
                await udp.SendAsync(amostra,prazo.Token);
                while(true)
                {
                    var pacote=(await udp.ReceiveAsync(prazo.Token)).Buffer;
                    if(!Valido(pacote,chave) || pacote[0]!=2 || !pacote.AsSpan(1,31).SequenceEqual(amostra.AsSpan(1,31))) continue;
                    tempos.Add(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
                    break;
                }
            }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested) {}
            catch(SocketException e) when(e.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused) {}
            await Task.Delay(20,ct);
        }
        return new(tempos.Count,tempos.DefaultIfEmpty().Average(),
            tempos.Zip(tempos.Skip(1),(x,y)=>Math.Abs(y-x)).DefaultIfEmpty().Average(),tempos.DefaultIfEmpty().Max());
    }
}
