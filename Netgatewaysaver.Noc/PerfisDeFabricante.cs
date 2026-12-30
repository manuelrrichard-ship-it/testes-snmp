using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Snmp;
using Netgatewaysaver.Sonda;

namespace Netgatewaysaver.Noc;

internal sealed record PerfilIdentificado(string SysObjectId,string Fabricante,string Descricao,CanalDaBiblioteca[] Canais,bool Parcial,string? Modelo=null);

internal static class PerfisDeFabricante
{
    private static readonly SemaphoreSlim limite=new(2);
    private static string Fabricante(string oid)
    {
        const string prefixo="1.3.6.1.4.1.";
        if(!oid.StartsWith(prefixo,StringComparison.Ordinal)) return "Não identificado";
        var pen=oid[prefixo.Length..].Split('.')[0];
        return pen switch
        {
            "9"=>"Cisco", "2011"=>"Huawei", "2636"=>"Juniper", "318"=>"APC / Gutor",
            "14988"=>"MikroTik", "41112"=>"Ubiquiti", "26138"=>"Intelbras", "674"=>"Dell", "11"=>"HP", "232"=>"HPE / Compaq", "534"=>"Eaton", "8072"=>"Net-SNMP", "6574"=>"Synology", "24681"=>"QNAP","12356"=>"Fortinet","25461"=>"Palo Alto","41263"=>"Nutanix",
            _=>CatalogoDeFabricantesSnmp.Identificar(oid)?.Nome??"PEN "+pen
        };
    }

    internal static async Task<PerfilIdentificado> ConsultarAsync(DispositivoInventariado d,CancellationToken ct,ModeloSnmp[]? modelos=null,bool automatico=false)
    {
        if(!d.SnmpEnabled) throw new InvalidDataException("SNMP não habilitado.");
        if(!await limite.WaitAsync(0,ct)) throw new InvalidDataException("Aguarde a identificação em andamento.");
        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(12));
        var token=prazo.Token;
        try
        {
            var ip=IPAddress.TryParse(d.Address,out var literal)?literal:
                (await Dns.GetHostAddressesAsync(d.Address,AddressFamily.InterNetwork,token)).First();
            var ep=new IPEndPoint(ip,d.SnmpPort);
            var cliente=new ClienteSnmp();
            const string oidModelo="1.3.6.1.2.1.1.2.0",oidDescr="1.3.6.1.2.1.1.1.0";
            var identidade=await cliente.ConsultarAsync(ep,d,[oidModelo,oidDescr],token);
            string objeto=identidade.FirstOrDefault(x=>x.Oid==oidModelo&&x.Value.Kind==TipoSnmp.ObjectId)?.Value.Oid??"";
            if(objeto.Length>256||!SensoresPadronizados.Oid(objeto)) objeto="";
            string descr=new string((identidade.FirstOrDefault(x=>x.Oid==oidDescr)?.Value.ComoTexto()??"")
                .Where(c=>!char.IsControl(c)).Take(240).ToArray());
            string fabricante=Fabricante(objeto);
            var modelo=ModelosSnmp.Selecionar(modelos??[],objeto,automatico);
            if(modelo!=null)
            {
                var confirmados=new List<CanalDaBiblioteca>();
                var oids=new HashSet<string>(StringComparer.Ordinal);
                var nomes=new HashSet<string>(StringComparer.Ordinal);
                bool incompleto=false;
                foreach(var canal in modelo.Canais)
                {
                    if(token.IsCancellationRequested){ct.ThrowIfCancellationRequested();incompleto=true;break;}
                    try
                    {
                        IEnumerable<VariavelSnmp> vars=canal.Indexado?
                            await cliente.PercorrerAsync(ep,d,canal.Oid,token,maxItems:canal.MaxInstancias):
                            await cliente.ConsultarAsync(ep,d,[canal.Oid],token,timeoutMs:1200);
                        int total=0;
                        foreach(var v in vars)
                        {
                            var confirmado=ModelosSnmp.Confirmar(canal,v);
                            if(confirmado==null)continue;
                            if(total>=canal.MaxInstancias||confirmados.Count>=32){incompleto=true;break;}
                            if(oids.Contains(confirmado.Oid)||nomes.Contains(confirmado.Nome))continue;
                            oids.Add(confirmado.Oid);nomes.Add(confirmado.Nome);confirmados.Add(confirmado);
                            total++;
                        }
                        if(total==0 || canal.Indexado&&total>=canal.MaxInstancias)incompleto=true;
                    }
                    catch(Exception e) when(!ct.IsCancellationRequested && e is ExcecaoSnmp or SocketException or IOException or OperationCanceledException)
                    {incompleto=true;}
                    if(confirmados.Count>=32){incompleto=true;break;}
                }
                ct.ThrowIfCancellationRequested();
                return new(objeto,fabricante,descr,confirmados.ToArray(),incompleto,modelo.Nome);
            }
            var tipos=new List<string>{"ups.bateria.estado","ups.autonomia","ups.bateria.carga","ups.saida.fonte","ups.alarmes","host.cpu.snmp"};
            switch(fabricante)
            {
                case "Dell": tipos.InsertRange(0,["dell.idrac.saude","dell.idrac.chassis","dell.idrac.fonte","dell.idrac.termico",
                    "dell.idrac.ventilador","dell.idrac.memoria","dell.idrac.cpu","dell.idrac.disco.componente","dell.idrac.disco.smart",
                    "dell.omsa.global","dell.omsa.fonte","dell.omsa.termico","dell.omsa.ventilador","dell.omsa.memoria"]);break;
                case "HP":
                case "HPE / Compaq": tipos.InsertRange(0,["hpe.saude","hpe.termico","hpe.ventilador.sistema","hpe.ventilador.cpu",
                    "hpe.potencia","hpe.fonte.estado","hpe.temperatura","hpe.controladora.estado","hpe.disco.condicao","hpe.disco.smart"]);break;
                case "QNAP": tipos.InsertRange(0,["qnap.cpu.uso","qnap.memoria.total","qnap.memoria.livre","qnap.temperatura",
                    "qnap.cpu.temperatura","qnap.ventilador.estado","qnap.fonte.estado","qnap.disco.smart","qnap.pool.estado",
                    "qnap.volume.total","qnap.volume.livre","qnap.ventilador.rpm","qnap.disco.temperatura"]);break;
                case "Synology": tipos.InsertRange(0,["synology.sistema.estado","synology.energia.estado","synology.temperatura",
                    "synology.ventilador.sistema","synology.ventilador.cpu","synology.disco.saude","synology.disco.estado",
                    "synology.raid.estado","synology.raid.resumo","synology.raid.livre","synology.raid.total","synology.disco.temperatura"]);break;
                case "Nutanix": tipos.InsertRange(0,["nutanix.cluster.capacidade","nutanix.cluster.usado","nutanix.cluster.iops","nutanix.cluster.banda"]);break;
                case "Fortinet": tipos.InsertRange(0,["fortigate.cpu.uso","fortigate.memoria.uso","fortigate.sessoes.ativas","fortigate.sessoes.taxa1m","fortigate.lowmem.uso"]);break;
                case "Palo Alto": tipos.InsertRange(0,["paloalto.sessoes.uso","paloalto.sessoes.ativas","paloalto.sessoes.maximo","paloalto.sessoes.tcp","paloalto.sessoes.udp"]);break;
                case "Cisco": tipos.Insert(0,"cisco.cpu.5min");break;
                case "Huawei": tipos.InsertRange(0,["huawei.cpu","huawei.memoria"]);break;
                case "Juniper": tipos.InsertRange(0,["juniper.cpu","juniper.temperatura","juniper.buffer"]);break;
                case "MikroTik": tipos.InsertRange(0,["mikrotik.tensao","mikrotik.temperatura","mikrotik.cpu.temperatura","mikrotik.placa.temperatura","mikrotik.fan1","mikrotik.fan2"]);break;
                case "Eaton": tipos.InsertRange(0,["eaton.bateria.carga","eaton.bateria.tensao","eaton.bateria.corrente","eaton.saida.carga","eaton.entrada.frequencia"]);break;
                case "APC / Gutor":
                    if(descr.Contains("Gutor",StringComparison.OrdinalIgnoreCase))
                        tipos.InsertRange(0,["gutor.retificador.estado","gutor.retificador.corrente","gutor.bateria.tensao",
                            "gutor.bateria.corrente","gutor.bateria.carga","gutor.entrada.tensao"]);
                    else if(descr.Contains("UPS",StringComparison.OrdinalIgnoreCase))
                        tipos.InsertRange(0,["apc.bateria.carga","apc.bateria.temperatura","apc.bateria.substituicao","apc.entrada.tensao","apc.saida.carga"]);
                    break;
            }
            var canais=new List<CanalDaBiblioteca>();
            bool parcial=false;
            foreach(string tipo in tipos)
            {
                if(token.IsCancellationRequested){ct.ThrowIfCancellationRequested();parcial=true;break;}
                var t=SensoresPadronizados.Tipos[tipo];
                if(d.SnmpVersion==0&&(tipo.StartsWith("synology.",StringComparison.Ordinal)||tipo.StartsWith("qnap.",StringComparison.Ordinal)||tipo.StartsWith("dell.",StringComparison.Ordinal)||tipo.StartsWith("hpe.",StringComparison.Ordinal)||tipo.StartsWith("fortigate.",StringComparison.Ordinal)||tipo.StartsWith("paloalto.",StringComparison.Ordinal)||tipo.StartsWith("nutanix.",StringComparison.Ordinal)))continue;
                try
                {
                    IEnumerable<VariavelSnmp> vars=t.Indexado?
                        await cliente.PercorrerAsync(ep,d,t.Oid,token,maxItems:6):
                        await cliente.ConsultarAsync(ep,d,[t.Oid],token,timeoutMs:1200);
                    foreach(var v in vars)
                    {
                        if(v.Value.Kind is not (TipoSnmp.Integer or TipoSnmp.Gauge or TipoSnmp.Counter32 or TipoSnmp.Counter64 or TipoSnmp.TimeTicks) ||
                            (t.TipoEsperado is TipoSnmp previsto && v.Value.Kind!=previsto) || !SensoresPadronizados.Oid(v.Oid) ||
                            (t.Indexado?!v.Oid.StartsWith(t.Oid+".",StringComparison.Ordinal):v.Oid!=t.Oid)) continue;
                        double bruto=v.Value.Kind==TipoSnmp.Integer?v.Value.Signed:(double)v.Value.Unsigned;
                        if(!t.Aceita(bruto))continue;
                        string indice=t.Indexado?v.Oid[(t.Oid.Length+1)..]:"";
                        if(t.Indexado && !(t.PartesIndice>0?SensoresPadronizados.IndicePara(tipo,t,indice):SensoresPadronizados.IndiceComposto(indice))) continue;
                        string nome=tipo+(t.Indexado?" "+indice:"");
                        if(nome.Length>72) nome=nome[..72];
                        canais.Add(new(nome,v.Oid,t.Unidade,t.Fator,t.NormalBruto,t.NormalBruto));
                        if(canais.Count>=32){parcial=true;break;}
                    }
                }
                catch(Exception ex) when(!ct.IsCancellationRequested && ex is ExcecaoSnmp or SocketException or IOException or OperationCanceledException)
                {parcial=true;}
                if(canais.Count>=32)break;
            }
            return new(objeto,fabricante,descr,canais.ToArray(),parcial);
        }
        finally{limite.Release();}
    }

    internal static async Task<Sonda[]> SugerirAsync(Cadastro c,IReadOnlyList<DispositivoInventariado> inventario,
        IEnumerable<RegraDeDescoberta> regras,CancellationToken ct)
    {
        var habilitados=regras.Where(r=>r.Perfil).OrderBy(r=>r.Alvo).Take(4).ToArray();
        if(habilitados.Length==0)return [];
        using var teto=CancellationTokenSource.CreateLinkedTokenSource(ct);
        teto.CancelAfter(TimeSpan.FromSeconds(14));
        var novos=new List<Sonda>();
        var existentes=c.Sondas.Where(s=>CadastroNoc.EhSnmp(s.Tipo)).Select(s=>(s.Alvo,s.Oid)).ToHashSet();
        var nomesExistentes=c.Sondas.Where(s=>s.Tipo=="snmp.numeric").Select(s=>(s.Alvo,s.Rotulo)).ToHashSet();
        int restante=Math.Max(0,2048-c.Sondas.Length);
        int inicio=(int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds()/900%habilitados.Length);
        foreach(var r in habilitados.Skip(inicio).Concat(habilitados.Take(inicio)))
        {
            if(teto.IsCancellationRequested || novos.Count>=restante)break;
            var d=inventario.SingleOrDefault(x=>x.Id==r.Alvo&&x.SnmpEnabled);
            if(d==null)continue;
            PerfilIdentificado perfil;
            try{perfil=await ConsultarAsync(d,teto.Token,c.ModelosSnmp,true);}
            catch(Exception e) when(!ct.IsCancellationRequested && e is InvalidDataException or ExcecaoSnmp or SocketException or IOException or OperationCanceledException)
            {continue;}
            foreach(var canal in perfil.Canais)
            {
                if(novos.Count>=restante)break;
                string grupo=perfil.Modelo??"Perfil automático";
                string rotulo=perfil.Modelo==null?canal.Nome:grupo+" / "+canal.Nome;
                if(existentes.Contains((r.Alvo,canal.Oid))||nomesExistentes.Contains((r.Alvo,rotulo)))continue;
                existentes.Add((r.Alvo,canal.Oid));nomesExistentes.Add((r.Alvo,rotulo));
                var s=new Sonda(Guid.NewGuid(),r.Alvo,"snmp.numeric",rotulo,r.Intervalo,null,canal.Oid,canal.Fator,
                    null,null,null,canal.Minimo,canal.Maximo,null,grupo,canal.Unidade);
                CadastroNoc.Validar(s);
                novos.Add(s);
            }
        }
        ct.ThrowIfCancellationRequested();
        return novos.ToArray();
    }
}
