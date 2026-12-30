using System.Text.Json;

namespace Netgatewaysaver.Sonda;

internal static class InfraestruturaVirtual
{
    public static async Task<(double,string)> LerAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        var recurso=m.Tipo switch {
            "vmware.cpu"=>"vm/"+m.Campo+"/hardware/cpu",
            "vmware.memoria"=>"vm/"+m.Campo+"/hardware/memory",
            "vmware.datastore"=>"datastore/"+m.Campo,
            _=>throw new InvalidDataException()
        };
        using var pedido=new HttpRequestMessage(HttpMethod.Get,new UriBuilder("https",m.Alvo,m.Porta??443,"/api/vcenter/"+recurso).Uri);
        pedido.Headers.Add("vmware-api-session-id",m.Credencial());
        using var resposta=await http.SendAsync(pedido,ct);
        resposta.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await resposta.Content.ReadAsByteArrayAsync(ct));
        var item=doc.RootElement;
        if(m.Tipo=="vmware.cpu") return (item.GetProperty("count").GetInt32(),"vCPUs");
        if(m.Tipo=="vmware.memoria") return (item.GetProperty("size_MiB").GetInt64(),"MiB");
        double total=item.GetProperty("capacity").GetInt64(),livre=item.GetProperty("free_space").GetInt64();
        if(total<=0 || livre<0 || livre>total) throw new InvalidDataException();
        return (100*(1-livre/total),"%");
    }
}
