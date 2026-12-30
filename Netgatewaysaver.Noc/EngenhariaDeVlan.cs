using System.Globalization;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoDeVlan(int Vlan,string Contexto);
internal static class EngenhariaDeVlan
{
    private const string VlanAtual="1.3.6.1.2.1.17.7.1.4.2.1";
    private const string Mst="1.3.111.2.802.1.1.6.1.2.1";
    private const string MstPorta="1.3.111.2.802.1.1.6.1.4.1";
    private static int[]? Portas(ValorSnmp? v)
    {
        if(v?.Kind!=TipoSnmp.OctetString||v.Bytes is not {Length:<=8192} bytes)return null;
        return Enumerable.Range(0,bytes.Length*8).Where(i=>(bytes[i/8]&(128>>(i%8)))!=0).Select(i=>i+1).ToArray();
    }

    internal static async Task<object> ConsultarAsync(DispositivoInventariado d,PedidoDeVlan p,CancellationToken ct)
    {
        if(p.Vlan is <1 or >4094||p.Contexto is null||p.Contexto.Length>32||p.Contexto.Any(c=>c is <' ' or >'~')||
            p.Contexto.Length>0&&d.SnmpVersion!=3)throw new InvalidDataException("VLAN ou contexto inválido; contexto exige SNMPv3.");
        var leitor=new LeitorDeEngenhariaSnmp(d);
        string vid=p.Vlan.ToString(CultureInfo.InvariantCulture);
        string raiz=VlanAtual+".";
        string sufixo=".0."+vid;
        string nomeOid="1.3.6.1.2.1.17.7.1.4.3.1.1."+vid;
        var vlan=(await leitor.ConsultarAsync([raiz+"3"+sufixo,raiz+"4"+sufixo,raiz+"5"+sufixo,raiz+"6"+sufixo,nomeOid],
            "Q-BRIDGE-MIB",ct)).Dados.ToDictionary(x=>x.Oid,x=>x.Value);
        var egress=Portas(vlan.GetValueOrDefault(raiz+"4"+sufixo));
        var untagged=Portas(vlan.GetValueOrDefault(raiz+"5"+sufixo));
        var ponte=LeitorDeEngenhariaSnmp.Linhas(await leitor.LerAsync(EngenhariaDeCamadaDois.Ponte,"portas bridge",ct),EngenhariaDeCamadaDois.Ponte);
        var pvid=LeitorDeEngenhariaSnmp.Linhas(await leitor.LerAsync("1.3.6.1.2.1.17.7.1.4.5.1","PVID",ct), "1.3.6.1.2.1.17.7.1.4.5.1");
        var portas=(egress??[]).Take(8192).Select(i=>new {porta=i,ifIndex=LeitorDeEngenhariaSnmp.Numero(ponte.GetValueOrDefault(i)?.GetValueOrDefault(2)),
            pvid=LeitorDeEngenhariaSnmp.Numero(pvid.GetValueOrDefault(i)?.GetValueOrDefault(1)),
            modo=untagged is null?"Sem informação":untagged.Contains(i)?"Untagged":"Tagged"}).ToArray();
        string mapaOid=Mst+"."+(11+p.Vlan/1024).ToString(CultureInfo.InvariantCulture);
        var mapa=await leitor.LerAsync(mapaOid,"VLAN para MSTI",ct,512);
        List<object> instancias=[];
        foreach(var item in mapa)
        {
            var indices=item.Oid[(mapaOid.Length+1)..].Split('.');
            if(indices.Length!=2||!int.TryParse(indices[0],NumberStyles.None,CultureInfo.InvariantCulture,out int componente)||componente<1||
                !int.TryParse(indices[1],NumberStyles.None,CultureInfo.InvariantCulture,out int msti)||msti is <0 or >4094||
                item.Value.Kind!=TipoSnmp.OctetString||item.Value.Bytes is not {Length:128} bitmap)continue;
            int pos=p.Vlan%1024;
            if((bitmap[pos/8]&(128>>(pos%8)))==0)continue;
            if(instancias.Count>=4)break;
            string idx="."+componente.ToString(CultureInfo.InvariantCulture)+"."+msti.ToString(CultureInfo.InvariantCulture);
            string O(int col)=>Mst+"."+col.ToString(CultureInfo.InvariantCulture)+idx;
            var info=(await leitor.ConsultarAsync([O(3),O(5),O(7),O(8),O(9)],"MSTI",ct)).Dados.ToDictionary(x=>x.Oid,x=>x.Value);
            var estados=await leitor.LerAsync(MstPorta+".5"+idx,"estado de porta MSTI",ct,2048);
            var papeis=await leitor.LerAsync(MstPorta+".12"+idx,"papel de porta MSTI",ct,2048);
            var papeisPorPorta=papeis.ToDictionary(x=>x.Oid[(MstPorta+".12"+idx+".").Length..],x=>x.Value);
            var resultados=estados.Select(x=>
            {
                string porta=x.Oid[(MstPorta+".5"+idx+".").Length..];
                return new {porta,estado=LeitorDeEngenhariaSnmp.Numero(x.Value) switch {1=>"Disabled",2=>"Listening",3=>"Learning",4=>"Forwarding",5=>"Blocking",_=>"Sem dados"},
                    papel=LeitorDeEngenhariaSnmp.Numero(papeisPorPorta.GetValueOrDefault(porta)) switch {1=>"Root",2=>"Alternate",3=>"Designated",4=>"Backup",5=>"Master",_=>"Sem dados"}};
            }).ToArray();
            instancias.Add(new {componente,msti,bridge=LeitorDeEngenhariaSnmp.Hex(info.GetValueOrDefault(O(3))),
                raiz=LeitorDeEngenhariaSnmp.Hex(info.GetValueOrDefault(O(7))),custo=LeitorDeEngenhariaSnmp.Numero(info.GetValueOrDefault(O(8))),
                portaRaiz=LeitorDeEngenhariaSnmp.Numero(info.GetValueOrDefault(O(9))),mudancas=LeitorDeEngenhariaSnmp.Numero(info.GetValueOrDefault(O(5))),portas=resultados});
        }
        object? contexto=null;
        if(p.Contexto.Length>0)
        {
            var l=new LeitorDeEngenhariaSnmp(d,p.Contexto);
            const string baseStp="1.3.6.1.2.1.17.2.";
            var geral=(await l.ConsultarAsync([baseStp+"5.0",baseStp+"6.0",baseStp+"7.0","1.3.6.1.2.1.17.1.1.0"],"STP do contexto solicitado",ct)).Dados.ToDictionary(x=>x.Oid,x=>x.Value);
            var mapping=await l.LerAsync(EngenhariaDeCamadaDois.Ponte,"bridge no contexto",ct,2048);
            var stp=await l.LerAsync(EngenhariaDeCamadaDois.Stp,"STP no contexto",ct,2048);
            var root=LeitorDeEngenhariaSnmp.Numero(geral.GetValueOrDefault(baseStp+"7.0"));
            contexto=new {nome=p.Contexto,raiz=LeitorDeEngenhariaSnmp.Hex(geral.GetValueOrDefault(baseStp+"5.0")),custo=LeitorDeEngenhariaSnmp.Numero(geral.GetValueOrDefault(baseStp+"6.0")),
                portaRaiz=root,portas=EngenhariaDeCamadaDois.InterpretarStp(stp,mapping,root,LeitorDeEngenhariaSnmp.Hex(geral.GetValueOrDefault("1.3.6.1.2.1.17.1.1.0"))),
                avisos=l.Avisos};
        }
        return new {p.Vlan,instante=DateTimeOffset.UtcNow,nome=LeitorDeEngenhariaSnmp.Texto(vlan.GetValueOrDefault(nomeOid)),
            fdb=LeitorDeEngenhariaSnmp.Numero(vlan.GetValueOrDefault(raiz+"3"+sufixo)),
            status=LeitorDeEngenhariaSnmp.Numero(vlan.GetValueOrDefault(raiz+"6"+sufixo)),
            portas,quantidade=egress?.Length,instancias,contexto,avisos=leitor.Avisos};
    }
}
