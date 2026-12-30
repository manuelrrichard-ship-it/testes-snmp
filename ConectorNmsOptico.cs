using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;

namespace Netgatewaysaver;

internal sealed record CampoNms(string Registro,string Campo,string Valor,string Inventario);
internal sealed record ResultadoNmsOptico(int Http,double Milissegundos,int Bytes,int Objetos,bool Parcial,CampoNms[] Campos);

internal static class ConectorNmsOptico
{
    internal static readonly string[] Perfis=["Cisco EPN Manager","Huawei NCE-T ACTN","Huawei NCE-T TAPI"];
    private static readonly Dictionary<string,(string Nome,string Caminho)[]> Recursos=new(StringComparer.Ordinal)
    {
        [Perfis[0]]=[
            ("Equipamentos e placas","/restconf/data/v1/cisco-resource-physical:node"),
            ("Portas","/restconf/data/v1/cisco-resource-ems:termination-point"),
            ("Enlaces físicos","/restconf/data/v1/cisco-resource-network:topological-link?topo-layer=physical-link-layer"),
            ("Conexões ópticas","/restconf/data/v1/cisco-service-network:virtual-connection?type=optical"),
            ("Riscos compartilhados","/restconf/data/v1/cisco-resource-network:shared-risk-resource-group")],
        [Perfis[1]]=[
            ("Elementos de rede","/restconf/v2/data/huawei-nce-resource-inventory:network-elements"),
            ("Chassis","/restconf/v2/data/huawei-nce-resource-inventory:frames"),
            ("Placas","/restconf/v2/data/huawei-nce-resource-inventory:cards"),
            ("Portas","/restconf/v2/data/huawei-nce-resource-inventory:ltps?limit=5000"),
            ("Túneis TE / ODU / OTU / OCH","/restconf/data/ietf-te:te"),
            ("Serviço OTN","/restconf/data/ietf-trans-client-service:client-svc")],
        [Perfis[2]]=[
            ("Equipamentos e placas","/restconf/data/tapi-common:context/tapi-equipment:physical-context/device?limit=100"),
            ("Identificadores de topologia","/restconf/data/tapi-common:context/tapi-topology:topology-context?fields=topology(uuid)"),
            ("Nós de uma topologia","/restconf/data/tapi-common:context/tapi-topology:topology-context/topology={uuid}/node?limit=10"),
            ("Enlaces de uma topologia","/restconf/data/tapi-common:context/tapi-topology:topology-context/topology={uuid}/link?limit=1000"),
            ("Portas de serviço","/restconf/data/tapi-common:context/service-interface-point?limit=1000"),
            ("Conexões","/restconf/data/tapi-common:context/tapi-connectivity:connectivity-context/connection?limit=1000")]
    };
    private static readonly HashSet<string> Permitidos=new(StringComparer.OrdinalIgnoreCase)
    {
        "id","uuid","name","value-name","ne-id","ne-name","network-element-id","network-element-name","node-id","node-name","device-id",
        "system-name","sys-name","ip-address","management-ip","management-address","ip","ipv4-address","ipv6-address","ne-ip","address",
        "type","ne-type","device-type","product-name","product-type","model","vendor","manufacturer","serial-number","software-version","hardware-version",
        "location","slot","slot-id","slot-number","port-id","port-name","port-number","port-type","card-id","card-name","frame-id","shelf-id",
        "administrative-state","operational-state","lifecycle-state","admin-state","oper-state","state","status","topology-id","link-id","link-name",
        "source-node","destination-node","source-port","destination-port","source-tp","dest-tp","termination-point-id","layer-protocol-name",
        "layer-rate","capacity","bandwidth","central-frequency","frequency","wavelength","slot-width","optical-channel","direction",
        "rx-power","tx-power","optical-power","osnr","ber","optical-power-unit","unit","units","description"
    };
    private static readonly HashSet<string> CamposIp=new(StringComparer.OrdinalIgnoreCase)
    {"ip-address","management-ip","management-address","ip","ipv4-address","ipv6-address","ne-ip","address"};
    internal static string[] Operacoes(string perfil)=>Recursos.TryGetValue(perfil,out var lista)?lista.Select(x=>x.Nome).ToArray():[];

    internal static async Task<ResultadoNmsOptico> ConsultarAsync(string perfil,string operacao,string host,int porta,string autenticacao,
        string usuario,string segredo,string topologia,IReadOnlyList<DispositivoInventariado> inventario,CancellationToken ct)
    {
        if(Uri.CheckHostName(host) is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)||porta is <1 or >65535||
            !Recursos.TryGetValue(perfil,out var lista)||segredo.Length is <1 or >4096||segredo.Any(char.IsControl))
            throw new InvalidDataException("Destino ou credencial inválida.");
        var recurso=lista.SingleOrDefault(x=>x.Nome==operacao);
        if(string.IsNullOrEmpty(recurso.Caminho))throw new InvalidDataException("Operação inválida.");
        string caminho=recurso.Caminho;
        if(caminho.Contains("{uuid}",StringComparison.Ordinal))
        {
            if(!Guid.TryParse(topologia,out var uuid)||uuid==Guid.Empty)throw new InvalidDataException("Informe UUID da topologia.");
            caminho=caminho.Replace("{uuid}",uuid.ToString("D"),StringComparison.Ordinal);
        }
        var uri=new Uri(new UriBuilder("https",host,porta).Uri,caminho);
        using var handler=new HttpClientHandler {AllowAutoRedirect=false,UseProxy=false,UseCookies=false,MaxResponseHeadersLength=32};
        using var cliente=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(25)};
        using var req=new HttpRequestMessage(HttpMethod.Get,uri);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/yang-data+json"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if(autenticacao=="Basic")
        {
            if(usuario.Length is <1 or >128||usuario.Contains(':')||usuario.Any(char.IsControl))throw new InvalidDataException("Usuário inválido.");
            byte[] credencial=Encoding.UTF8.GetBytes(usuario+":"+segredo);
            try{req.Headers.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(credencial));}
            finally{CryptographicOperations.ZeroMemory(credencial);}
        }
        else if(perfil!=Perfis[0]&&autenticacao=="X-Auth-Token")req.Headers.Add("X-Auth-Token",segredo);
        else throw new InvalidDataException("Modo de autenticação inválido.");
        long inicio=Stopwatch.GetTimestamp();
        using var resp=await cliente.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
        if(!resp.IsSuccessStatusCode)return new((int)resp.StatusCode,Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,0,0,false,[]);
        string? tipo=resp.Content.Headers.ContentType?.MediaType;
        if(tipo is null||!(tipo.Equals("application/json",StringComparison.OrdinalIgnoreCase)||tipo.EndsWith("+json",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Resposta não JSON.");
        const int maximo=8_388_608;
        if(resp.Content.Headers.ContentLength>maximo)throw new InvalidDataException("Resposta excede limite.");
        await using var entrada=await resp.Content.ReadAsStreamAsync(ct);
        using var memoria=new MemoryStream();
        byte[] buffer=new byte[16384];int n;
        while((n=await entrada.ReadAsync(buffer.AsMemory(),ct))>0)
        {
            if(memoria.Length+n>maximo)throw new InvalidDataException("Resposta excede limite.");
            memoria.Write(buffer,0,n);
        }
        memoria.Position=0;
        using var doc=await JsonDocument.ParseAsync(memoria,new JsonDocumentOptions{MaxDepth=48},ct);
        if(doc.RootElement.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))throw new InvalidDataException("Estrutura inválida.");
        var ips=inventario.Where(x=>IPAddress.TryParse(x.Address,out _)).GroupBy(x=>IPAddress.Parse(x.Address)).ToDictionary(x=>x.Key,x=>x.Select(y=>y.Name).Take(4).ToArray());
        var campos=new List<CampoNms>();int objetos=0;bool parcial=false;
        void Extrair(JsonElement e,string registro,int nivel)
        {
            ct.ThrowIfCancellationRequested();
            if(nivel>20||campos.Count>=3500||objetos>=20000){parcial=true;return;}
            if(e.ValueKind==JsonValueKind.Array)
            {
                int i=0;
                foreach(var item in e.EnumerateArray()){if(i>=5000){parcial=true;break;}Extrair(item,registro+"["+(i++).ToString(System.Globalization.CultureInfo.InvariantCulture)+"]",nivel+1);}
            }
            else if(e.ValueKind==JsonValueKind.Object)
            {
                objetos++;
                foreach(var prop in e.EnumerateObject())
                {
                    string chave=prop.Name.Split(':').Last();
                    if(chave.Length is <1 or >80||chave.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.')))continue;
                    if(chave.Contains("credential",StringComparison.OrdinalIgnoreCase)||chave.Contains("secret",StringComparison.OrdinalIgnoreCase)||
                        chave.Contains("password",StringComparison.OrdinalIgnoreCase)||chave.Contains("token",StringComparison.OrdinalIgnoreCase)||chave.Contains("auth",StringComparison.OrdinalIgnoreCase)||
                        chave.Contains("community",StringComparison.OrdinalIgnoreCase)||chave.Contains("private",StringComparison.OrdinalIgnoreCase))continue;
                    if(prop.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object){Extrair(prop.Value,registro+"/"+chave,nivel+1);continue;}
                    if(!Permitidos.Contains(chave)||prop.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))continue;
                    string valor=prop.Value.ValueKind==JsonValueKind.String?prop.Value.GetString()??"":prop.Value.GetRawText();
                    if(valor.Length>300||valor.Any(char.IsControl)||valor.Contains(segredo,StringComparison.Ordinal))continue;
                    string vinculo=CamposIp.Contains(chave)&&IPAddress.TryParse(valor,out var ip)&&ips.TryGetValue(ip,out var correspondencias)
                        ? correspondencias.Length==1?"Candidato: "+correspondencias[0]:"IP ambíguo: "+string.Join(", ",correspondencias):"";
                    if(campos.Count>=3500){parcial=true;return;}
                    campos.Add(new(registro,chave,valor,vinculo));
                }
            }
        }
        Extrair(doc.RootElement,"$",0);
        return new((int)resp.StatusCode,Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,(int)memoria.Length,objetos,parcial,campos.ToArray());
    }
}
