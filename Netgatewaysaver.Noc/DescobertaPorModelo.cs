using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

public sealed record RegraDeDescoberta(Guid Alvo,bool Ping=true,bool Uptime=true,bool EstadoPortas=true,bool Trafego=false,int Intervalo=60,bool Erros=false,bool Perfil=false);
internal sealed record LoteDeDescoberta(Guid[] Alvos,bool Ping,bool Uptime,bool EstadoPortas,bool Trafego,int Intervalo,bool Recorrente,bool Erros=false,bool Perfil=false);
public sealed partial class CadastroNoc
{
    internal static Sonda[] Sugerir(Cadastro cadastro,IReadOnlyList<DispositivoInventariado> inventario,
        IReadOnlyDictionary<Guid,EstadoDoDispositivo> amostras,IEnumerable<RegraDeDescoberta> regras)
    {
        var equipamentos=inventario.ToDictionary(x=>x.Id);
        var conhecidos=cadastro.Sondas.Select(s=>(s.Alvo,s.Tipo,s.Oid??"")).ToHashSet();
        var nomes=cadastro.Sondas.Select(s=>(s.Alvo,s.Tipo,s.Rotulo)).ToHashSet();
        var novos=new List<Sonda>();
        foreach (var r in regras)
        {
            if (!equipamentos.TryGetValue(r.Alvo,out var d)) continue;
            if (r.Intervalo is <15 or >3600) throw new InvalidDataException("Use intervalos de 15 a 3600 segundos.");
            void Incluir(string tipo,string rotulo,string oid="",double fator=1,double? maximo=null)
            {
                if (conhecidos.Contains((r.Alvo,tipo,oid)) || nomes.Contains((r.Alvo,tipo,rotulo))) return;
                if (cadastro.Sondas.Length+novos.Count>=2048)
                    throw new InvalidDataException("O lote excede o limite de 2048 sensores. Reduza os destinos ou tipos.");
                var s=new Sonda(Guid.NewGuid(),r.Alvo,tipo,rotulo,r.Intervalo,null,oid,fator,null,null,null,null,maximo);
                Validar(s);
                novos.Add(s);
                conhecidos.Add((r.Alvo,tipo,oid));
                nomes.Add((r.Alvo,tipo,rotulo));
            }
            if (r.Ping && !cadastro.Sondas.Any(s=>s.Alvo==r.Alvo && s.Tipo=="icmp.ping")) Incluir("icmp.ping","Latência ICMP");
            if (!d.SnmpEnabled || !amostras.TryGetValue(r.Alvo,out var estado) || !estado.Reachable ||
                DateTime.Now-estado.At>TimeSpan.FromSeconds(Math.Max(90,d.PollSeconds*3))) continue;
            if (r.Uptime && estado.Uptime.HasValue) Incluir("snmp.uptime","Tempo do agente em segundos","1.3.6.1.2.1.1.3.0",.01);
            foreach (var porta in estado.Interfaces.Where(x=>x.Index>0 && x.OperUp && (!x.AdminConhecido || x.AdminUp)))
            {
                string nome=porta.Index+" · "+new string((porta.Name??"").Where(c=>!char.IsControl(c)).Take(60).ToArray());
                if (r.EstadoPortas) Incluir("snmp.interface.status","Estado "+nome,"1.3.6.1.2.1.2.2.1.8."+porta.Index,1,1);
                if (r.Erros && porta.ErrosValidos)
                {
                    Incluir("snmp.numeric","Erros RX acumulados "+nome,"1.3.6.1.2.1.2.2.1.14."+porta.Index);
                    Incluir("snmp.numeric","Erros TX acumulados "+nome,"1.3.6.1.2.1.2.2.1.20."+porta.Index);
                }
                if (r.Trafego && d.SnmpVersion!=0 && porta.TaxaValida)
                {
                    Incluir("snmp.interface.rx","Entrada "+nome,"1.3.6.1.2.1.31.1.1.1.6."+porta.Index);
                    Incluir("snmp.interface.tx","Saída "+nome,"1.3.6.1.2.1.31.1.1.1.10."+porta.Index);
                }
            }
        }
        return novos.ToArray();
    }

    internal async Task<int> DescobrirAsync(LoteDeDescoberta? lote,IReadOnlyDictionary<Guid,EstadoDoDispositivo> amostras,CancellationToken ct)
    {
        if(lote!=null && (lote.Alvos is not {Length:>0 and <=256} || lote.Intervalo is <15 or >3600 ||
            lote.Perfil && lote.Alvos.Distinct().Count()>4)) throw new InvalidDataException("Perfis SNMP: até quatro ativos por lote.");
        var anteriores=Atual;
        var regras=lote==null?anteriores.Descobertas??[]:
            lote.Alvos.Distinct().Select(id=>new RegraDeDescoberta(id,lote.Ping,lote.Uptime,lote.EstadoPortas,lote.Trafego,lote.Intervalo,lote.Erros,lote.Perfil)).ToArray();
        if(regras.Length==0)return 0;
        var inventarioInicial=inventario();
        var perfis=await PerfisDeFabricante.SugerirAsync(anteriores,inventarioInicial,regras,ct);
        if(lote==null && perfis.Length==0 && Sugerir(anteriores,inventario(),amostras,regras).Length==0)return 0;
        int total=0;
        await AlterarAsync(ct,c=>{
            if(!ReferenceEquals(c.ModelosSnmp,anteriores.ModelosSnmp))throw new InvalidDataException("Modelos SNMP alterados; repita a descoberta.");
            var lista=c.Descobertas??[];
            var executar=lista;
            if (lote!=null)
            {
                if (lote.Alvos is not {Length:>0 and <=256} || lote.Intervalo is <15 or >3600)
                    throw new InvalidDataException("Selecione de 1 a 256 equipamentos.");
                var ids=lote.Alvos.ToHashSet();
                if (!ids.IsSubsetOf(inventario().Select(d=>d.Id))) throw new InvalidDataException("Equipamento removido.");
                executar=ids.Select(id=>new RegraDeDescoberta(id,lote.Ping,lote.Uptime,lote.EstadoPortas,lote.Trafego,lote.Intervalo,lote.Erros,lote.Perfil)).ToArray();
                lista=lista.Where(r=>!ids.Contains(r.Alvo)).Concat(lote.Recorrente?executar:Array.Empty<RegraDeDescoberta>()).ToArray();
            }
            if(lista.Count(r=>r.Perfil)>4)throw new InvalidDataException("A recorrência por fabricante admite até quatro equipamentos.");
            var novas=Sugerir(c,inventario(),amostras,executar);
            var autorizados=executar.Where(r=>r.Perfil).ToDictionary(r=>r.Alvo,r=>r.Intervalo);
            var origens=inventarioInicial.ToDictionary(x=>x.Id);
            var atuais=inventario().Where(x=>x.SnmpEnabled&&origens.TryGetValue(x.Id,out var origem)&&
                x.Address==origem.Address&&x.SnmpVersion==origem.SnmpVersion&&x.SnmpPort==origem.SnmpPort).Select(x=>x.Id).ToHashSet();
            var oids=c.Sondas.Concat(novas).Select(x=>(x.Alvo,x.Oid)).ToHashSet();
            var rotulos=c.Sondas.Concat(novas).Select(x=>(x.Alvo,x.Tipo,x.Rotulo)).ToHashSet();
            var novosPerfis=perfis.Where(x=>autorizados.ContainsKey(x.Alvo)&&atuais.Contains(x.Alvo)&&oids.Add((x.Alvo,x.Oid))&&rotulos.Add((x.Alvo,x.Tipo,x.Rotulo)))
                .Take(Math.Max(0,2048-c.Sondas.Length-novas.Length)).Select(x=>x with {Intervalo=autorizados[x.Alvo]}).ToArray();
            total=novas.Length+novosPerfis.Length;
            return c with {Sondas=[..c.Sondas,..novas,..novosPerfis],Descobertas=lista};
        });
        return total;
    }
}
