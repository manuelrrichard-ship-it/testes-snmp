using System.Text.Json;
using System.Text.Json.Serialization;

namespace Netgatewaysaver.Noc;

internal sealed record RedeAgendada(string Rede,int? Porta=null,int IntervaloMinutos=60);
internal sealed record RegistroDeDescoberta(string Rede,int? Porta,DateTimeOffset? Instante,
    int Consultados,HostDescoberto[] Respondem,string[] Novos,string[] Ausentes,string? Erro=null);
internal sealed record InventarioDescoberto(int Versao,RegistroDeDescoberta[] Redes);

internal sealed class DescobertaAgendada
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web)
    {
        MaxDepth=12,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    private readonly RedeAgendada[] redes;
    private readonly string arquivo;
    private readonly Dictionary<RedeAgendada,DateTimeOffset> agenda=[];
    private readonly Dictionary<RedeAgendada,RegistroDeDescoberta> resultados=[];
    private volatile InventarioDescoberto atual=new(1,[]);

    private DescobertaAgendada(string pasta,RedeAgendada[] redes)
    {
        this.redes=redes;
        arquivo=Path.Combine(pasta,"descoberta-rede.json");
        if(File.Exists(arquivo))
        {
            try
            {
                using var f=File.OpenRead(arquivo);
                if(f.Length<=2097152 && JsonSerializer.Deserialize<InventarioDescoberto>(f,Json) is {Versao:1,Redes:{Length:<=16}} salvo)
                    foreach(var rede in redes)
                    {
                        var achado=salvo.Redes.FirstOrDefault(x=>x!=null && x.Rede==rede.Rede && x.Porta==rede.Porta);
                        if(achado is {Respondem:{Length:<=256},Novos:{Length:<=256},Ausentes:{Length:<=256}} &&
                            achado.Respondem.All(x=>x!=null && System.Net.IPAddress.TryParse(x.Ip,out _)))
                            resultados[rede]=achado;
                    }
            }
            catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException)
            { Console.Error.WriteLine("Histórico de descoberta indisponível · "+e.GetType().Name); }
        }
        atual=new(1,redes.Where(resultados.ContainsKey).Select(x=>resultados[x]).ToArray());
        foreach(var rede in redes)
        {
            var agora=DateTimeOffset.UtcNow;
            var proxima=resultados.GetValueOrDefault(rede)?.Instante?.AddMinutes(rede.IntervaloMinutos)??agora;
            agenda[rede]=proxima>agora.AddMinutes(rede.IntervaloMinutos)?agora:proxima;
        }
    }

    internal static DescobertaAgendada? Abrir(string pasta)
    {
        var caminho=Environment.GetEnvironmentVariable("NGS_DESCOBERTA_REDES");
        if(string.IsNullOrWhiteSpace(caminho)) return null;
        using var f=File.OpenRead(caminho);
        if(f.Length>32768) throw new InvalidDataException("Arquivo de descoberta excede 32 KiB.");
        var redes=JsonSerializer.Deserialize<RedeAgendada[]>(f,Json);
        if(redes is not {Length:>=1 and <=16} || redes.Any(x=>x==null || x.IntervaloMinutos is <15 or >10080))
            throw new InvalidDataException("Cadastre 1 a 16 redes e intervalos de 15 minutos a 7 dias.");
        var chaves=new HashSet<(uint,int,int,int?)>();
        foreach(var rede in redes)
        {
            var (ip,primeiro,ultimo)=DescobertaDeRede.Validar(new(rede.Rede,rede.Porta));
            if(!chaves.Add((ip,primeiro,ultimo,rede.Porta))) throw new InvalidDataException("Rede e porta duplicadas.");
        }
        Directory.CreateDirectory(pasta);
        return new(pasta,redes);
    }

    internal InventarioDescoberto Consultar()=>atual;

    internal async Task ExecutarAsync(CancellationToken ct)
    {
        while(!ct.IsCancellationRequested)
        {
            var agora=DateTimeOffset.UtcNow;
            foreach(var rede in redes.Where(x=>agenda[x]<=agora))
            {
                ct.ThrowIfCancellationRequested();
                var anterior=resultados.GetValueOrDefault(rede);
                try
                {
                    using var limite=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    limite.CancelAfter(TimeSpan.FromSeconds(90));
                    var leitura=await DescobertaDeRede.ConsultarAsync(new(rede.Rede,rede.Porta),limite.Token);
                    var antes=(anterior?.Respondem??[]).Select(x=>x.Ip).ToHashSet(StringComparer.Ordinal);
                    var depois=leitura.Respondem.Select(x=>x.Ip).ToHashSet(StringComparer.Ordinal);
                    resultados[rede]=new(rede.Rede,rede.Porta,DateTimeOffset.UtcNow,leitura.Consultados,leitura.Respondem,
                        depois.Except(antes).Order(StringComparer.Ordinal).ToArray(),antes.Except(depois).Order(StringComparer.Ordinal).ToArray());
                }
                catch(Exception e) when(!ct.IsCancellationRequested && e is not OutOfMemoryException)
                {
                    resultados[rede]=(anterior??new RegistroDeDescoberta(rede.Rede,rede.Porta,null,0,[],[],[]))
                        with {Erro="Descoberta pendente · "+e.GetType().Name};
                }
                agenda[rede]=DateTimeOffset.UtcNow.AddMinutes(rede.IntervaloMinutos);
                atual=new(1,redes.Where(resultados.ContainsKey).Select(x=>resultados[x]).ToArray());
                string temporario=arquivo+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    await File.WriteAllTextAsync(temporario,JsonSerializer.Serialize(atual,Json),ct);
                    File.Move(temporario,arquivo,true);
                }
                catch(Exception e) when(!ct.IsCancellationRequested && e is IOException or UnauthorizedAccessException)
                { Console.Error.WriteLine("Inventário de descoberta pendente · "+e.GetType().Name); }
                finally
                {
                    try {File.Delete(temporario);}
                    catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(30),ct);
        }
    }
}
