using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoDeDescoberta(string Rede,int? Porta);
internal sealed record HostDescoberto(string Ip,bool Icmp,bool Tcp);
internal sealed record ResultadoDeDescoberta(int Consultados,HostDescoberto[] Respondem);
internal static class DescobertaDeRede
{
    private static readonly SemaphoreSlim simultaneas=new(1);
    internal static (uint Endereco,int Primeiro,int Ultimo) Validar(PedidoDeDescoberta pedido)
    {
        string[] partes=(pedido.Rede??"").Split('/');
        if(partes.Length!=2 || !IPAddress.TryParse(partes[0],out var ip) ||
           ip.AddressFamily!=AddressFamily.InterNetwork || !int.TryParse(partes[1],out int prefixo) ||
           prefixo is <24 or >32 || pedido.Porta is <1 or >65535)
            throw new InvalidDataException("Informe rede IPv4 /24 a /32 e porta opcional.");
        uint endereco=BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());
        uint mascara=uint.MaxValue<<(32-prefixo);
        if((endereco&mascara)!=endereco ||
            (endereco>>24!=10 && endereco>>20!=0xac1 && endereco>>16!=0xc0a8))
            throw new InvalidDataException("Use o endereço de rede de uma sub-rede RFC 1918.");
        int total=1<<(32-prefixo);
        int primeiro=total>2?1:0,ultimo=total>2?total-1:total;
        return (endereco,primeiro,ultimo);
    }

    internal static async Task<ResultadoDeDescoberta> ConsultarAsync(PedidoDeDescoberta pedido,CancellationToken ct)
    {
        var (endereco,primeiro,ultimo)=Validar(pedido);
        if(!await simultaneas.WaitAsync(0,ct))throw new InvalidDataException("Já existe uma descoberta em execução.");
        try
        {
            var ativos=new ConcurrentDictionary<uint,HostDescoberto>();
            await Parallel.ForEachAsync(Enumerable.Range(primeiro,ultimo-primeiro),
                new ParallelOptions{MaxDegreeOfParallelism=16,CancellationToken=ct},async (i,token)=>{
                    uint num=endereco+(uint)i;
                    var bytes=new byte[4];
                    BinaryPrimitives.WriteUInt32BigEndian(bytes,num);
                    var destino=new IPAddress(bytes);
                    bool icmp=false,tcp=false;
                    try
                    {
                        using var ping=new Ping();
                        var r=await ping.SendPingAsync(destino,TimeSpan.FromMilliseconds(500),new byte[16],new PingOptions(64,true),token);
                        icmp=r.Status==IPStatus.Success;
                    }
                    catch(Exception e) when(!token.IsCancellationRequested && e is PingException or SocketException){}
                    if(pedido.Porta is int porta)
                    {
                        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(token);
                        prazo.CancelAfter(450);
                        try
                        {
                            using var conexao=new TcpClient(AddressFamily.InterNetwork);
                            await conexao.ConnectAsync(destino,porta,prazo.Token);tcp=true;
                        }
                        catch(Exception e) when(!token.IsCancellationRequested && e is SocketException or OperationCanceledException){}
                    }
                    if(icmp||tcp)ativos[num]=new(destino.ToString(),icmp,tcp);
                });
            return new(ultimo-primeiro,ativos.OrderBy(x=>x.Key).Select(x=>x.Value).ToArray());
        }
        finally{simultaneas.Release();}
    }
}
