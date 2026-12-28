using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Sonda;

namespace Netgatewaysaver.Noc;

internal sealed record PerfilIdentificado(string SysObjectId,string Fabricante,string Descricao,CanalDaBiblioteca[] Canais,bool Parcial);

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
            "14988"=>"MikroTik", "41112"=>"Ubiquiti", "26138"=>"Intelbras", "674"=>"Dell", "11"=>"HP", "534"=>"Eaton", "8072"=>"Net-SNMP",
            _=>"PEN "+pen
        };
    }

    internal static async Task<PerfilIdentificado> ConsultarAsync(DispositivoInventariado d,CancellationToken ct)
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
            string objeto=identidade.FirstOrDefault(x=>x.Oid==oidModelo)?.Value.Oid??"";
            if(!SensoresPadronizados.Oid(objeto)) objeto="";
            string descr=new string((identidade.FirstOrDefault(x=>x.Oid==oidDescr)?.Value.ComoTexto()??"")
                .Where(c=>!char.IsControl(c)).Take(240).ToArray());
            string fabricante=Fabricante(objeto);
            var tipos=new List<string>{"ups.bateria.estado","ups.autonomia","ups.bateria.carga","ups.saida.fonte","ups.alarmes","host.cpu.snmp"};
            switch(fabricante)
            {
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
                try
                {
                    IEnumerable<VariavelSnmp> vars=t.Indexado?
                        await cliente.PercorrerAsync(ep,d,t.Oid,token,maxItems:6):
                        await cliente.ConsultarAsync(ep,d,[t.Oid],token,timeoutMs:1200);
                    foreach(var v in vars)
                    {
                        if(v.Value.Kind is not (TipoSnmp.Integer or TipoSnmp.Gauge or TipoSnmp.Counter32 or TipoSnmp.Counter64 or TipoSnmp.TimeTicks) ||
                            !SensoresPadronizados.Oid(v.Oid) ||
                            (t.Indexado?!v.Oid.StartsWith(t.Oid+".",StringComparison.Ordinal):v.Oid!=t.Oid)) continue;
                        double bruto=v.Value.Kind==TipoSnmp.Integer?v.Value.Signed:(double)v.Value.Unsigned;
                        if(!t.Aceita(bruto))continue;
                        string indice=t.Indexado?v.Oid[(t.Oid.Length+1)..]:"";
                        if(t.Indexado && !SensoresPadronizados.IndiceComposto(indice)) continue;
                        string nome=tipo+(t.Indexado?" "+indice:"");
                        if(nome.Length>72) nome=nome[..72];
                        canais.Add(new(nome,v.Oid,t.Unidade,t.Fator,null,null));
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
        int restante=Math.Max(0,2048-c.Sondas.Length);
        int inicio=(int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds()/900%habilitados.Length);
        foreach(var r in habilitados.Skip(inicio).Concat(habilitados.Take(inicio)))
        {
            if(teto.IsCancellationRequested || novos.Count>=restante)break;
            var d=inventario.SingleOrDefault(x=>x.Id==r.Alvo&&x.SnmpEnabled);
            if(d==null)continue;
            PerfilIdentificado perfil;
            try{perfil=await ConsultarAsync(d,teto.Token);}
            catch(Exception e) when(!ct.IsCancellationRequested && e is InvalidDataException or ExcecaoSnmp or SocketException or IOException or OperationCanceledException)
            {continue;}
            foreach(var canal in perfil.Canais)
            {
                if(novos.Count>=restante)break;
                if(!existentes.Add((r.Alvo,canal.Oid)))continue;
                var s=new Sonda(Guid.NewGuid(),r.Alvo,"snmp.numeric",canal.Nome,r.Intervalo,null,canal.Oid,canal.Fator,
                    null,null,null,null,null,null,"Perfil automático",canal.Unidade);
                CadastroNoc.Validar(s);
                novos.Add(s);
            }
        }
        ct.ThrowIfCancellationRequested();
        return novos.ToArray();
    }
}
