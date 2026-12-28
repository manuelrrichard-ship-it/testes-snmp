using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Netgatewaysaver.Sonda;

internal static class MetricasDeAplicacao
{
    private sealed record Conta(string Usuario,string Senha);
    internal static async Task<(double,string)> LerAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        using var req=new HttpRequestMessage(HttpMethod.Get,new Uri(m.Alvo));
        if(m.Segredo.Length>0)
        {
            if(m.Tipo.StartsWith("rabbit.",StringComparison.Ordinal))
            {
                var conta=JsonSerializer.Deserialize<Conta>(m.Credencial(),PlanoDeColeta.Json)??throw new InvalidDataException();
                if(conta.Usuario is not {Length:>0 and <=256}||conta.Usuario.Contains(':')||
                   conta.Senha is not {Length:>0 and <=1024})throw new InvalidDataException();
                req.Headers.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(conta.Usuario+":"+conta.Senha)));
            }
            else req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",m.Credencial());
        }
        using var res=await http.SendAsync(req,ct);res.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
        var raiz=doc.RootElement;
        return m.Tipo switch {
            "rabbit.prontas"=>(raiz.GetProperty("messages_ready").GetInt64(),"mensagens"),
            "rabbit.pendentes"=>(raiz.GetProperty("messages_unacknowledged").GetInt64(),"mensagens"),
            "rabbit.consumidores"=>(raiz.GetProperty("consumers").GetInt64(),"consumidores"),
            "elastic.saude"=>(raiz.GetProperty("status").GetString() switch {"green"=>2,"yellow"=>1,"red"=>0,_=>throw new InvalidDataException()},"estado"),
            "elastic.nos"=>(raiz.GetProperty("number_of_nodes").GetInt64(),"nós"),
            "elastic.shards"=>(raiz.GetProperty("unassigned_shards").GetInt64(),"shards"),
            "nats.conexoes"=>(raiz.GetProperty("connections").GetInt64(),"conexões"),
            "nats.subscricoes"=>(raiz.GetProperty("subscriptions").GetInt64(),"inscrições"),
            "nats.memoria"=>(raiz.GetProperty("mem").GetInt64()/1048576d,"MiB"),
            "docker.containers"=>(raiz.GetProperty("ContainersRunning").GetInt64(),"contêineres"),
            "docker.parados"=>(raiz.GetProperty("ContainersStopped").GetInt64(),"contêineres"),
            "docker.imagens"=>(raiz.GetProperty("Images").GetInt64(),"imagens"),
            _=>throw new InvalidDataException()
        };
    }
}
