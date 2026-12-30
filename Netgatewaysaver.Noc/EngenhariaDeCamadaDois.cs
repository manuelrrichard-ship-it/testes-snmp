using System.Globalization;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed record PortaStp(int Porta, long? Interface, long? Prioridade, string Estado, long? Custo, string? Raiz, string? PonteDesignada, string? PortaDesignada, long? Transicoes, string Papel);
internal sealed record MembroLag(int Interface, long? Agregador, string? Parceiro, bool? Sincronizado, bool? Coletando, bool? Distribuindo, bool? Expirado);

internal sealed class EngenhariaDeCamadaDois
{
    internal const string Stp = "1.3.6.1.2.1.17.2.15.1";
    internal const string Ponte = "1.3.6.1.2.1.17.1.4.1";
    internal const string Lag = "1.2.840.10006.300.43.1.2.1.1";
    internal const string Fdb = "1.3.6.1.2.1.17.4.3.1";
    private const string BaseStp = "1.3.6.1.2.1.17.2.";
    private readonly object trava = new();
    private readonly Dictionary<Guid,(DateTimeOffset Instante,long? Uptime,long? Mudancas,Dictionary<string,int> Macs)> anteriores = [];

    internal static PortaStp[] InterpretarStp(IReadOnlyList<VariavelSnmp> stp, IReadOnlyList<VariavelSnmp> ponte, long? raizPorta, string? macLocal)
    {
        var portas=LeitorDeEngenhariaSnmp.Linhas(ponte,Ponte);
        return LeitorDeEngenhariaSnmp.Linhas(stp,Stp).OrderBy(x=>x.Key).Select(x =>
        {
            long? N(int c)=>LeitorDeEngenhariaSnmp.Numero(x.Value.GetValueOrDefault(c));
            string? H(int c)=>LeitorDeEngenhariaSnmp.Hex(x.Value.GetValueOrDefault(c));
            var estado=N(3) switch {1=>"Desativada",2=>"Blocking",3=>"Listening",4=>"Learning",5=>"Forwarding",6=>"Inoperante",_=>"Sem dados"};
            string? designada=H(8);
            string papel=raizPorta==x.Key?"Root":designada is {Length:16} && macLocal is {Length:12} &&
                designada.EndsWith(macLocal,StringComparison.Ordinal)?"Designada (MAC local)":"Não determinado";
            return new PortaStp(x.Key,LeitorDeEngenhariaSnmp.Numero(portas.GetValueOrDefault(x.Key)?.GetValueOrDefault(2)),
                N(2),estado,N(11) is >0 ? N(11):N(5),H(6),designada,H(9),N(10),papel);
        }).ToArray();
    }

    internal static MembroLag[] InterpretarLag(IReadOnlyList<VariavelSnmp> lag) =>
        LeitorDeEngenhariaSnmp.Linhas(lag,Lag).OrderBy(x=>x.Key).Select(x=>
        {
            byte[]? bits=x.Value.GetValueOrDefault(21)?.Bytes;
            bool? Ativo(int mascara)=>bits is {Length:1} ? (bits[0]&mascara)!=0:null;
            return new MembroLag(x.Key,LeitorDeEngenhariaSnmp.Numero(x.Value.GetValueOrDefault(13)),
                LeitorDeEngenhariaSnmp.Hex(x.Value.GetValueOrDefault(9)),Ativo(0x10),Ativo(0x08),Ativo(0x04),Ativo(0x01));
        }).ToArray();

    internal static Dictionary<string,int> InterpretarMacs(IReadOnlyList<VariavelSnmp> macs)
    {
        Dictionary<string,int> portas=[];
        HashSet<string> aprendidos=[];
        foreach(var v in macs)
        {
            if(!v.Oid.StartsWith(Fdb+".",StringComparison.Ordinal))continue;
            var p=v.Oid[(Fdb.Length+1)..].Split('.');
            if(p.Length!=7)continue;
            byte[] bytes=new byte[6];
            bool valido=true;
            for(int i=0;i<6;i++)
                if(!byte.TryParse(p[i+1],NumberStyles.None,CultureInfo.InvariantCulture,out bytes[i])){valido=false;break;}
            if(!valido || (bytes[0]&1)!=0 || bytes.All(x=>x==0))continue;
            var mac=Convert.ToHexString(bytes);
            long? numero=LeitorDeEngenhariaSnmp.Numero(v.Value);
            if(p[0]=="2"&&numero is >0 and <=int.MaxValue)portas[mac]=(int)numero.Value;
            else if(p[0]=="3"&&numero==3)aprendidos.Add(mac);
        }
        return portas.Where(x=>aprendidos.Contains(x.Key)).ToDictionary(x=>x.Key,x=>x.Value);
    }

    internal async Task<object> ConsultarAsync(DispositivoInventariado ativo,EstadoDoDispositivo? snapshot,CancellationToken ct)
    {
        var leitor=new LeitorDeEngenhariaSnmp(ativo);
        string[] oids=[BaseStp+"1.0",BaseStp+"2.0",BaseStp+"3.0",BaseStp+"4.0",BaseStp+"5.0",BaseStp+"6.0",BaseStp+"7.0",
            "1.3.6.1.2.1.17.1.1.0","1.3.6.1.2.1.1.3.0"];
        var geral=await leitor.ConsultarAsync(oids,"BRIDGE-MIB · bridge padrão",ct);
        var ponte=await leitor.LerAsync(Ponte,"Porta bridge / ifIndex",ct);
        var stp=await leitor.LerAsync(Stp,"Portas STP",ct);
        var lag=await leitor.LerAsync(Lag,"IEEE8023-LAG-MIB",ct,8192);
        var fdb=await leitor.LerAsync(Fdb,"Tabela MAC do bridge padrão",ct,4096);
        var valores=geral.Dados.ToDictionary(x=>x.Oid,x=>x.Value,StringComparer.Ordinal);
        long? N(int c)=>LeitorDeEngenhariaSnmp.Numero(valores.GetValueOrDefault(BaseStp+c.ToString(CultureInfo.InvariantCulture)+".0"));
        string? macLocal=LeitorDeEngenhariaSnmp.Hex(valores.GetValueOrDefault("1.3.6.1.2.1.17.1.1.0"));
        string? raiz=LeitorDeEngenhariaSnmp.Hex(valores.GetValueOrDefault(BaseStp+"5.0"));
        var portas=InterpretarStp(stp,ponte,N(7),macLocal);
        var membros=InterpretarLag(lag);
        var ifaces=snapshot?.Interfaces.ToDictionary(x=>x.Index)??[];
        var agregadores=membros.Where(x=>x.Agregador is >0 and <=int.MaxValue).GroupBy(x=>(int)x.Agregador!.Value).Select(g=>
        {
            var integrantes=g.ToArray();
            var ativos=integrantes.Where(x=>x.Sincronizado==true&&x.Coletando==true&&x.Distribuindo==true&&ifaces.GetValueOrDefault(x.Interface)?.OperUp==true).ToArray();
            bool completo=integrantes.All(x=>x.Sincronizado.HasValue && x.Coletando.HasValue && x.Distribuindo.HasValue &&
                ifaces.TryGetValue(x.Interface,out var i) && i.SpeedBps>0 && double.IsFinite(i.SpeedBps));
            return new { indice=g.Key,nome=ifaces.GetValueOrDefault(g.Key)?.Name,total=integrantes.Length,ativos=ativos.Length,
                capacidadeAtivaBps=completo ? (double?)ativos.Sum(x=>ifaces[x.Interface].SpeedBps):null,
                capacidadeNominalBps=completo ? (double?)integrantes.Sum(x=>ifaces[x.Interface].SpeedBps):null,
                membros=integrantes.Select(x=>new { dados=x,nome=ifaces.GetValueOrDefault(x.Interface)?.Name,
                    velocidade=ifaces.GetValueOrDefault(x.Interface)?.SpeedText,estado=ifaces.GetValueOrDefault(x.Interface)?.StatusText,
                    uso=ifaces.GetValueOrDefault(x.Interface)?.UtilText }) };
        }).ToArray();
        var macs=InterpretarMacs(fdb);
        var agora=DateTimeOffset.UtcNow;
        var uptime=LeitorDeEngenhariaSnmp.Numero(valores.GetValueOrDefault("1.3.6.1.2.1.1.3.0"));
        long? delta=null;
        int? totalMovimentos=null;
        List<object> movimentos=[];
        lock(trava)
        {
            foreach(var k in anteriores.Where(x=>agora-x.Value.Instante>TimeSpan.FromMinutes(15)).Select(x=>x.Key).ToArray())anteriores.Remove(k);
            if(anteriores.TryGetValue(ativo.Id,out var anterior) && uptime is long u && anterior.Uptime is long v && u>=v)
            {
                if(N(4) is long n && anterior.Mudancas is long ant && n>=ant)delta=n-ant;
                if(macs.Count>0&&anterior.Macs.Count>0)
                {
                    var mudaram=macs.Where(x=>anterior.Macs.TryGetValue(x.Key,out int p)&&p!=x.Value).ToArray();
                    totalMovimentos=mudaram.Length;
                    movimentos.AddRange(mudaram.Take(100).Select(x=>new{mac=x.Key,anterior=anterior.Macs[x.Key],atual=x.Value}));
                }
            }
            if(anteriores.Count<256 || anteriores.ContainsKey(ativo.Id))anteriores[ativo.Id]=(agora,uptime,N(4),macs);
        }
        var indicios=new List<string>();
        if(delta>0)indicios.Add("Houve alterações de topologia no intervalo entre consultas.");
        if(totalMovimentos>0)indicios.Add("MACs aprendidos mudaram de porta entre consultas; pode ser mobilidade, reconvergência ou loop. Confirme por VLAN e eventos.");
        if(portas.Any(x=>x.Estado=="Inoperante"))indicios.Add("Bridge reportou porta STP inoperante.");
        var transferencias=portas.Select(p=>new {dados=p,nome=p.Interface is >0 and <=int.MaxValue?ifaces.GetValueOrDefault((int)p.Interface.Value)?.Name:null});
        return new { ativo.Id,instante=agora,contexto="Bridge padrão exposto pelo agente SNMP; não representa todas as VLANs/MSTI.",
            macLocal,raiz,ehRaiz=raiz is {Length:16}&&macLocal is {Length:12} ? (bool?)raiz.EndsWith(macLocal,StringComparison.Ordinal):null,
            prioridade=N(2),custoRaiz=N(6),portaRaiz=N(7),mudancas=N(4),deltaMudancas=delta,
            segundosDesdeMudanca=N(3)/100d,portas=transferencias,agregadores,
            naoAgregados=membros.Where(x=>x.Agregador is not >0),
            macsAprendidos=macs.Count,totalMovimentos,movimentos,indicios,avisos=leitor.Avisos,instanteInterfaces=snapshot?.At };
    }
}
