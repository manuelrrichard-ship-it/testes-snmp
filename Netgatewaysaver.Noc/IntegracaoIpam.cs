using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoDhcpIpam(Guid Servidor,string Tipo,int? SubredeKea,int? Porta);
internal sealed record PedidoDnsIpam(Guid Servidor,string[] Enderecos);
internal sealed record LocacaoIpam(string Ip,string? Nome,string? Mac,string Estado,DateTimeOffset? Expiracao);
internal static class IntegracaoIpam
{
    private static string Limpar(string? s,int max=255)=>new((s??"").Where(x=>!char.IsControl(x)).Take(max).ToArray());
    private static string? Texto(JsonElement e,string p)=>e.TryGetProperty(p,out var v)&&v.ValueKind==JsonValueKind.String?Limpar(v.GetString()):null;
    private static long? Numero(JsonElement e,string p)=>e.TryGetProperty(p,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt64(out long n)?n:null;
    private static DateTimeOffset? Data(string? s)=>DateTimeOffset.TryParseExact(s,"o",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out var d)?d:null;

    internal static async Task<object> DhcpAsync(RedeIpam rede,DispositivoInventariado servidor,PedidoDhcpIpam pedido,CancellationToken ct)
    {
        var faixa=FaixaIpam.Analisar(rede.Cidr);
        if(faixa.Bits!=32||faixa.Prefixo<16||faixa.Prefixo>30)throw new InvalidDataException("Consulta DHCPv4 exige rede entre /16 e /30.");
        if(Uri.CheckHostName(servidor.Address.Trim()) is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
            throw new InvalidDataException("Servidor inválido.");
        LocacaoIpam[] locacoes;
        bool parcial;
        if(pedido.Tipo=="Windows")
        {
            const string script="""
                $ErrorActionPreference='Stop'
                $ProgressPreference='SilentlyContinue'
                [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
                Import-Module DhcpServer -ErrorAction Stop
                $dados=@(Get-DhcpServerv4Lease -ComputerName $env:NGS_ALVO -ScopeId ([ipaddress]$env:NGS_REDE) -AllLeases -ErrorAction Stop |
                  Select-Object -First 5001 | ForEach-Object {
                    [pscustomobject]@{ip=[string]$_.IPAddress; nome=[string]$_.HostName; mac=[string]$_.ClientId; estado=[string]$_.AddressState;
                    expiracao=if($_.LeaseExpiryTime){$_.LeaseExpiryTime.ToUniversalTime().ToString('o')}else{$null}}
                  })
                ConvertTo-Json -InputObject $dados -Compress -Depth 3
                """;
            using var doc=await ExecutarWindowsAsync(script,new Dictionary<string,string>{{"NGS_ALVO",servidor.Address.Trim()},{"NGS_REDE",faixa.Formatar(faixa.Inicio)}},ct);
            if(doc.RootElement.ValueKind!=JsonValueKind.Array)throw new InvalidDataException();
            parcial=doc.RootElement.GetArrayLength()>5000;
            locacoes=doc.RootElement.EnumerateArray().Take(5000).Select(x=>new LocacaoIpam(Texto(x,"ip")??"",Texto(x,"nome"),Texto(x,"mac"),
                Texto(x,"estado")??"Desconhecido",Data(Texto(x,"expiracao")))).ToArray();
        }
        else if(pedido.Tipo=="Kea")
        {
            if(pedido.SubredeKea is not >0||pedido.Porta is not (>=1 and <=65535))throw new InvalidDataException("Informe ID de sub-rede e porta Kea.");
            (locacoes,parcial)=await KeaAsync(servidor,pedido.SubredeKea.Value,pedido.Porta.Value,ct);
        }
        else throw new InvalidDataException("Tipo DHCP inválido.");
        var reservas=rede.Reservas.ToDictionary(x=>FaixaIpam.Endereco(x.Endereco),x=>x);
        var agora=DateTimeOffset.UtcNow;
        var validos=locacoes.Where(x=>IPAddress.TryParse(x.Ip,out var ip)&&faixa.Contem(ip,true)).ToArray();
        return new {instante=agora,tipo=pedido.Tipo,servidor=servidor.Name,parcial,foraDaRede=locacoes.Length-validos.Length,
            leases=validos.Select(x=>new {x.Ip,x.Nome,x.Mac,x.Estado,x.Expiracao,reserva=reservas.TryGetValue(IPAddress.Parse(x.Ip),out var v)?v.Finalidade:null,
                equipamento=reservas.GetValueOrDefault(IPAddress.Parse(x.Ip))?.Equipamento}),
            duplicados=validos.GroupBy(x=>x.Ip,StringComparer.Ordinal).Where(g=>g.Count()>1).Select(g=>g.Key)};
    }

    private static async Task<(LocacaoIpam[],bool)> KeaAsync(DispositivoInventariado servidor,int subrede,int porta,CancellationToken ct)
    {
        string nome="NGS_CRED_KEA_"+servidor.Id.ToString("N").ToUpperInvariant();
        string? configuracao=Environment.GetEnvironmentVariable(nome);
        if(configuracao is not {Length:>0 and <=8192})throw new InvalidDataException("Credencial Kea dedicada ausente.");
        using var conf=JsonDocument.Parse(configuracao,new JsonDocumentOptions{MaxDepth=4});
        var root=conf.RootElement;
        string host=root.GetProperty("host").GetString()??"";
        string usuario=root.GetProperty("usuario").GetString()??"",senha=root.GetProperty("senha").GetString()??"";
        if(!string.Equals(host,servidor.Address.Trim(),StringComparison.OrdinalIgnoreCase)||root.GetProperty("porta").GetInt32()!=porta||
            usuario.Length is <1 or >128||senha.Length is <1 or >4096||usuario.Contains(':')||usuario.Any(char.IsControl)||senha.Any(char.IsControl))
            throw new InvalidDataException("Credencial não corresponde ao servidor.");
        using var handler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false,MaxResponseHeadersLength=32};
        using var http=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(30)};
        using var req=new HttpRequestMessage(HttpMethod.Post,new UriBuilder("https",host,porta,"/").Uri);
        byte[] bruto=Encoding.UTF8.GetBytes(usuario+":"+senha);
        try{req.Headers.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(bruto));}
        finally{CryptographicOperations.ZeroMemory(bruto);}
        req.Content=new StringContent(JsonSerializer.Serialize(new {command="lease4-get-all",service=new[]{"dhcp4"},arguments=new {subnets=new[]{subrede}}}),Encoding.UTF8,"application/json");
        using var resp=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
        resp.EnsureSuccessStatusCode();
        using var doc=await LerJsonAsync(await resp.Content.ReadAsStreamAsync(ct),ct);
        var resultado=doc.RootElement;
        if(resultado.ValueKind==JsonValueKind.Array)
        {
            if(resultado.GetArrayLength()!=1)throw new InvalidDataException("Resposta Kea ambígua.");
            resultado=resultado[0];
        }
        if(resultado.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Resposta Kea inválida.");
        long? codigo=Numero(resultado,"result");
        if(codigo==3)return ([],false);
        if(codigo!=0||!resultado.TryGetProperty("arguments",out var args)||!args.TryGetProperty("leases",out var leases)||leases.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("Kea não forneceu leases; confira lease_cmds.");
        var locacoes=leases.EnumerateArray().Take(5000).Select(x=>
        {
            if(Numero(x,"subnet-id")!=subrede)throw new InvalidDataException("Lease de outra sub-rede.");
            long? cltt=Numero(x,"cltt"),vida=Numero(x,"valid-lft"),state=Numero(x,"state");
            DateTimeOffset? expiracao=null;
            if(cltt is >=0 and <=253402300799L&&vida is >=0 and <4294967295L&&cltt+vida<=253402300799L)
                expiracao=DateTimeOffset.FromUnixTimeSeconds(cltt.Value+vida.Value);
            string estado=state switch{0=>expiracao is DateTimeOffset t&&t<=DateTimeOffset.UtcNow?"Expirada":vida==4294967295L?"Infinita":"Normal",1=>"Declinada",2=>"Recuperada",_=>"Desconhecida"};
            return new LocacaoIpam(Texto(x,"ip-address")??"",Texto(x,"hostname"),Texto(x,"hw-address"),estado,expiracao);
        }).ToArray();
        return (locacoes,leases.GetArrayLength()>5000);
    }

    internal static async Task<object> DnsAsync(RedeIpam rede,DispositivoInventariado servidor,PedidoDnsIpam pedido,CancellationToken ct)
    {
        var faixa=FaixaIpam.Analisar(rede.Cidr);
        if(pedido.Enderecos is not {Length:>=1 and <=16}||!IPAddress.TryParse(servidor.Address,out var dns)||dns.IsIPv4MappedToIPv6)
            throw new InvalidDataException("Escolha de 1 a 16 IPs e servidor DNS com endereço registrado.");
        var ips=pedido.Enderecos.Select(FaixaIpam.Endereco).Distinct().ToArray();
        if(ips.Length!=pedido.Enderecos.Length||ips.Any(x=>!faixa.Contem(x,true)))throw new InvalidDataException("Endereço repetido ou fora da rede.");
        const string script="""
            $ErrorActionPreference='Stop'
            $ProgressPreference='SilentlyContinue'
            [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
            $respostas=@(foreach($texto in $env:NGS_IPS.Split(',')){
              $ip=[ipaddress]$texto
              if($ip.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork){
                $octetos=$ip.GetAddressBytes(); [array]::Reverse($octetos); $ptr=($octetos -join '.')+'.in-addr.arpa.'
                $tipo='A'
              }else{
                $hex=([BitConverter]::ToString($ip.GetAddressBytes())).Replace('-','').ToLowerInvariant().ToCharArray()
                [array]::Reverse($hex); $ptr=($hex -join '.')+'.ip6.arpa.'; $tipo='AAAA'
              }
              $nomes=@();$enderecos=@();$estado='Sem PTR confirmado'
              try{
                $nomes=@(Resolve-DnsName -Name $ptr -Server $env:NGS_DNS -Type PTR -DnsOnly -NoHostsFile -QuickTimeout -ErrorAction Stop |
                  Where-Object {$_.Type -eq 'PTR'} | Select-Object -First 4 -ExpandProperty NameHost)
                foreach($n in $nomes){
                  if($n -match '\A[a-zA-Z0-9._-]{1,253}\z'){
                    try{$enderecos+=@(Resolve-DnsName -Name $n -Server $env:NGS_DNS -Type $tipo -DnsOnly -NoHostsFile -QuickTimeout -ErrorAction Stop |
                      Where-Object {$_.Type -eq $tipo} | Select-Object -First 16 -ExpandProperty IPAddress)}catch{}
                  }
                }
                if($nomes.Count -gt 0){$estado='PTR obtido; retorno direto não confirmado'}
                foreach($a in $enderecos){if(([ipaddress]$a).Equals($ip)){$estado='PTR e retorno direto coincidem';break}}
              }catch{}
              [pscustomobject]@{ip=$texto; nomes=@($nomes); enderecos=@($enderecos); estado=$estado}
            })
            ConvertTo-Json -InputObject $respostas -Compress -Depth 4
            """;
        using var doc=await ExecutarWindowsAsync(script,new Dictionary<string,string>{{"NGS_DNS",dns.ToString()},{"NGS_IPS",string.Join(",",ips.Select(x=>x.ToString()))}},ct);
        if(doc.RootElement.ValueKind!=JsonValueKind.Array)throw new InvalidDataException();
        string[] Lista(JsonElement e,string p)=>e.TryGetProperty(p,out var v)&&v.ValueKind==JsonValueKind.Array?v.EnumerateArray().Where(x=>x.ValueKind==JsonValueKind.String).Select(x=>Limpar(x.GetString())).Take(64).ToArray():[];
        return new {servidor=servidor.Name,instante=DateTimeOffset.UtcNow,resultados=doc.RootElement.EnumerateArray().Take(16)
            .Select(e=>new {ip=Texto(e,"ip"),nomes=Lista(e,"nomes"),enderecos=Lista(e,"enderecos"),estado=Texto(e,"estado")}).ToArray()};
    }

    private static async Task<JsonDocument> ExecutarWindowsAsync(string script,Dictionary<string,string> variaveis,CancellationToken ct)
    {
        if(!OperatingSystem.IsWindows())throw new InvalidDataException("Este conector exige o NOC no Windows.");
        var inicio=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe"))
        {UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
        foreach(var k in inicio.Environment.Keys.Where(k=>k.StartsWith("NGS_",StringComparison.OrdinalIgnoreCase)).ToArray())inicio.Environment.Remove(k);
        foreach(var x in variaveis)inicio.Environment[x.Key]=x.Value;
        foreach(var a in new[]{"-NoProfile","-NonInteractive","-EncodedCommand",Convert.ToBase64String(Encoding.Unicode.GetBytes(script))})inicio.ArgumentList.Add(a);
        using var processo=Process.Start(inicio)??throw new IOException();
        try
        {
            var erro=processo.StandardError.BaseStream.CopyToAsync(Stream.Null,ct);
            var doc=await LerJsonAsync(processo.StandardOutput.BaseStream,ct);
            try{await processo.WaitForExitAsync(ct);await erro;if(processo.ExitCode!=0)throw new InvalidDataException("Consulta do servidor não concluída.");return doc;}
            catch{doc.Dispose();throw;}
        }
        finally{if(!processo.HasExited)processo.Kill(true);}
    }
    private static async Task<JsonDocument> LerJsonAsync(Stream fluxo,CancellationToken ct)
    {
        using var memoria=new MemoryStream();
        const int limite=4_194_304;byte[] b=new byte[8192];int n;
        while((n=await fluxo.ReadAsync(b.AsMemory(),ct))>0){if(memoria.Length+n>limite)throw new InvalidDataException("Limite de resposta atingido.");memoria.Write(b,0,n);}
        memoria.Position=0;
        return await JsonDocument.ParseAsync(memoria,new JsonDocumentOptions{MaxDepth=24},ct);
    }
}
