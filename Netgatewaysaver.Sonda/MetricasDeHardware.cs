using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class MetricasDeHardware
{
    private sealed record ContaRedfish(string Usuario,string Senha);
    private static double Percentual(double usado,double total)
    {
        if(!double.IsFinite(usado)||!double.IsFinite(total)||total<=0||usado<0||usado>total)throw new InvalidDataException();
        return 100*usado/total;
    }
    private static double Uso(JsonElement e,string usado,string total)=>Percentual(e.GetProperty(usado).GetDouble(),e.GetProperty(total).GetDouble());
    private static double Saude(JsonElement e)
    {
        var status=e.GetProperty("Status");
        var campo=status.TryGetProperty("HealthRollup",out var r)&&r.ValueKind==JsonValueKind.String?r:status.GetProperty("Health");
        return campo.GetString() switch {"OK"=>2,"Warning"=>1,"Critical"=>0,_=>throw new InvalidDataException()};
    }
    internal static async Task<(double,string)> RedfishAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        var url=new Uri(m.Alvo);
        if(!url.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal))throw new InvalidDataException();
        using var req=new HttpRequestMessage(HttpMethod.Get,url);
        if(m.Segredo.Length>0)
        {
            var conta=JsonSerializer.Deserialize<ContaRedfish>(m.Credencial(),PlanoDeColeta.Json)??throw new InvalidDataException();
            if(conta.Usuario is not {Length:>0 and <=128}||conta.Usuario.Contains(':')||
                conta.Senha is not {Length:>0 and <=512})throw new InvalidDataException();
            req.Headers.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(conta.Usuario+":"+conta.Senha)));
        }
        using var res=await http.SendAsync(req,ct);res.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
        var r=doc.RootElement;
        var tipo=r.GetProperty("@odata.type").GetString()??"";
        if(!tipo.StartsWith('#'))throw new InvalidDataException();
        return m.Tipo switch {
            "redfish.saude"=>(Saude(r),"estado"),
            "redfish.energia" when tipo.StartsWith("#ComputerSystem.",StringComparison.Ordinal)=>
                (r.GetProperty("PowerState").GetString() switch {"On"=>1,"Off" or "PoweringOff" or "PoweringOn"=>0,_=>throw new InvalidDataException()},"ativo"),
            "redfish.memoria" when tipo.StartsWith("#ComputerSystem.",StringComparison.Ordinal)=>
                (r.GetProperty("MemorySummary").GetProperty("TotalSystemMemoryGiB").GetDouble(),"GiB"),
            "redfish.cpu" when tipo.StartsWith("#ComputerSystem.",StringComparison.Ordinal)=>
                (r.GetProperty("ProcessorSummary").GetProperty("Count").GetInt32(),"processadores"),
            "redfish.sensor" when tipo.StartsWith("#Sensor.",StringComparison.Ordinal)=>
                (r.GetProperty("Reading").GetDouble(),r.GetProperty("ReadingUnits").GetString()??throw new InvalidDataException()),
            "redfish.disco.capacidade" when tipo.StartsWith("#Drive.",StringComparison.Ordinal)=>
                (r.GetProperty("CapacityBytes").GetDouble()/1073741824d,"GiB"),
            "redfish.disco.falha" when tipo.StartsWith("#Drive.",StringComparison.Ordinal)=>
                (r.GetProperty("FailurePredicted").GetBoolean()?1:0,"falha prevista"),
            "redfish.disco.vida" when tipo.StartsWith("#Drive.",StringComparison.Ordinal)=>
                (r.GetProperty("PredictedMediaLifeLeftPercent").GetDouble(),"%"),
            _=>throw new InvalidDataException()
        };
    }

    internal static async Task<(double,string)> ProxmoxAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        var url=new Uri(m.Alvo);
        if(!url.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal))throw new InvalidDataException();
        var segredo=m.Credencial();
        if(!Regex.IsMatch(segredo,@"\A[a-zA-Z0-9_.@!-]{3,160}=[a-zA-Z0-9_-]{16,128}\z"))throw new InvalidDataException("Token do Proxmox inválido.");
        using var req=new HttpRequestMessage(HttpMethod.Get,url);
        req.Headers.TryAddWithoutValidation("Authorization","PVEAPIToken="+segredo);
        using var res=await http.SendAsync(req,ct);res.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
        var r=doc.RootElement.GetProperty("data");
        double Cpu()
        {
            double v=r.GetProperty("cpu").GetDouble();
            if(v is <0 or >1||!double.IsFinite(v))throw new InvalidDataException();
            return v*100;
        }
        return m.Tipo switch {
            "proxmox.no.cpu" or "proxmox.vm.cpu"=>(Cpu(),"%"),
            "proxmox.no.memoria"=>(Uso(r.GetProperty("memory"),"used","total"),"%"),
            "proxmox.no.swap"=>(Uso(r.GetProperty("swap"),"used","total"),"%"),
            "proxmox.no.raiz"=>(Uso(r.GetProperty("rootfs"),"used","total"),"%"),
            "proxmox.no.uptime" or "proxmox.vm.uptime"=>(r.GetProperty("uptime").GetInt64(),"s"),
            "proxmox.vm.estado"=>(r.GetProperty("status").GetString() switch {"running"=>1,"stopped"=>0,_=>throw new InvalidDataException()},"ativo"),
            "proxmox.vm.memoria"=>(Uso(r,"mem","maxmem"),"%"),
            "proxmox.storage"=>(Uso(r,"used","total"),"%"),
            _=>throw new InvalidDataException()
        };
    }
}
