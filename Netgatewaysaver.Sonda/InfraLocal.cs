using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Netgatewaysaver.Sonda;

internal static class InfraLocal
{
    internal static async Task<(double,string)> DockerAsync(string nome,CancellationToken ct)
    {
        using var cliente=new HttpClient(new SocketsHttpHandler {
            AllowAutoRedirect=false, UseProxy=false, UseCookies=false,
            ConnectCallback=async (_,token)=>{
                if (OperatingSystem.IsWindows())
                {
                    var pipe=new NamedPipeClientStream(".","docker_engine",PipeDirection.InOut,PipeOptions.Asynchronous,
                        System.Security.Principal.TokenImpersonationLevel.Identification);
                    try { await pipe.ConnectAsync(3000,token); return pipe; }
                    catch { pipe.Dispose(); throw; }
                }
                var socket=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
                try
                {
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint("/var/run/docker.sock"),token);
                    return new NetworkStream(socket,true);
                }
                catch { socket.Dispose(); throw; }
            }
        }) {MaxResponseContentBufferSize=4194304};
        var bytes=await cliente.GetByteArrayAsync("http://localhost/containers/json?all=true",ct);
        using var doc=JsonDocument.Parse(bytes);
        var container=doc.RootElement.EnumerateArray().Single(x=>x.GetProperty("Names").EnumerateArray()
            .Any(n=>n.GetString()=="/"+nome.TrimStart('/')));
        return (container.GetProperty("State").GetString()=="running"?1:0,"ativo");
    }

    internal static async Task<(double,string)> NtpAsync(Medicao m,CancellationToken ct)
    {
        static double Agora() => (DateTime.UtcNow-new DateTime(1900,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
        static double Ler(byte[] b,int i,double local)
        {
            ulong bruto=BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(i));
            if (bruto==0) throw new InvalidDataException();
            double t=bruto/4294967296d;
            return t+4294967296d*Math.Round((local-t)/4294967296d);
        }
        var ip=(await Dns.GetHostAddressesAsync(m.Alvo,ct)).First();
        using var udp=new UdpClient(ip.AddressFamily);
        udp.Connect(ip,m.Porta??123);
        byte[] req=new byte[48];
        req[0]=0x23;
        double t1=Agora();
        BinaryPrimitives.WriteUInt32BigEndian(req.AsSpan(40),unchecked((uint)(long)t1));
        BinaryPrimitives.WriteUInt32BigEndian(req.AsSpan(44),(uint)((t1%1)*4294967296d));
        await udp.SendAsync(req,ct);
        var b=(await udp.ReceiveAsync(ct)).Buffer;
        double t4=Agora();
        if (b.Length<48 || (b[0]&7)!=4 || (b[0]>>6)==3 || ((b[0]>>3)&7) is not (3 or 4) ||
            b[1] is <1 or >15 || !b.AsSpan(24,8).SequenceEqual(req.AsSpan(40,8))) throw new InvalidDataException();
        double t2=Ler(b,32,t1), t3=Ler(b,40,t4);
        if (t3<t2) throw new InvalidDataException();
        return (((t2-t1)+(t3-t4))*500,"ms");
    }
}
