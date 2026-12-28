using System.Net.Sockets;
using System.Net.Security;
using System.Diagnostics;
using System.Text;

namespace Netgatewaysaver.Sonda;

internal static class ServicosTls
{
    public static async Task<(double,string)> LerAsync(Medicao m,CancellationToken ct)
    {
        var inicio=Stopwatch.GetTimestamp();
        using var tcp=new TcpClient();
        await tcp.ConnectAsync(m.Alvo,m.Porta!.Value,ct);
        using var tls=new SslStream(tcp.GetStream());
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions {TargetHost=m.Alvo},ct);
        var prefixo=m.Tipo switch {"imaps"=>"* OK","pop3s"=>"+OK","smtps"=>"220",_=>throw new InvalidDataException()};
        var dados=new byte[1024];
        int total=0;
        while(total<dados.Length)
        {
            int n=await tls.ReadAsync(dados.AsMemory(total),ct);
            if(n==0) break;
            total+=n;
            int fim=Array.IndexOf(dados,(byte)10,0,total);
            if(fim<0) continue;
            string linha=Encoding.ASCII.GetString(dados,0,fim).TrimEnd('\r');
            if(!linha.StartsWith(prefixo,StringComparison.OrdinalIgnoreCase) ||
                (linha.Length>prefixo.Length && linha[prefixo.Length]!=' ' && !(m.Tipo=="smtps" && linha[prefixo.Length]=='-'))) break;
            return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
        }
        throw new IOException();
    }
}
