using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

internal sealed record ResumoMplsBackbone(Guid Equipamento,DateTimeOffset Instante,int Entradas,int Saidas,int Xc,int Tuneis,int TuneisOperantes,int TuneisInoperantes,int TuneisSemEstado,string[] Avisos);
internal sealed record ResumoBgpBackbone(Guid Equipamento,DateTimeOffset Instante,string Prefixo,int Rotas,int Best,int Established,int NextHopsUnicos,string[] Avisos);
internal sealed class RegistroDeLeiturasBackbone
{
    private readonly object trava=new();
    private readonly Dictionary<Guid,ResumoMplsBackbone> mpls=[];
    private readonly Dictionary<Guid,ResumoBgpBackbone> bgp=[];
    internal async Task<LeituraMpls> MplsAsync(DispositivoInventariado d,CancellationToken ct)
    {
        var r=await InventarioMpls.ConsultarAsync(d,ct);
        lock(trava)
        {
            if(mpls.Count>=256&&!mpls.ContainsKey(d.Id))mpls.Remove(mpls.MinBy(x=>x.Value.Instante).Key);
            mpls[d.Id]=new(d.Id,r.Instante,r.Entradas.Length,r.Saidas.Length,r.Comutacoes.Length,r.Tuneis.Length,r.Tuneis.Count(x=>x.Operacional==1),
                r.Tuneis.Count(x=>x.Operacional is 2 or 3 or 5 or 6 or 7),r.Tuneis.Count(x=>x.Operacional is null or 4),r.Avisos.Take(12).ToArray());
        }
        return r;
    }
    internal async Task<LeituraDePrefixo> BgpAsync(DispositivoInventariado d,PedidoDePrefixoBackbone pedido,IReadOnlyList<DispositivoInventariado> ativos,CancellationToken ct)
    {
        var r=await CorrelacaoBgpMpls.ConsultarAsync(d,pedido,ativos,ct);
        lock(trava)
        {
            if(bgp.Count>=256&&!bgp.ContainsKey(d.Id))bgp.Remove(bgp.MinBy(x=>x.Value.Instante).Key);
            bgp[d.Id]=new(d.Id,r.Instante,r.Prefixo,r.Rotas.Length,r.Rotas.Count(x=>x.Melhor==true),r.Rotas.Count(x=>x.EstadoPeer==6),
                r.Rotas.Count(x=>x.DestinosCandidatos.Length==1),r.Avisos.Take(12).ToArray());
        }
        return r;
    }
    internal (ResumoMplsBackbone[] Mpls,ResumoBgpBackbone[] Bgp) Resumos()
    {
        lock(trava)return(mpls.Values.ToArray(),bgp.Values.ToArray());
    }
}
internal sealed record PedidoPainelBackbone(string Rede);
internal sealed record LinhaDeBackbone(Guid Id,Guid A,Guid B,string PortaA,string PortaB,string Circuito,int Custo,double NominalMbps,double? LivreMbps,string Estado,string[] Motivos,
    Guid[] Suportes,string[] Grupos,bool SuporteCompleto,Guid[] Canais);
internal static class PainelDeBackbone
{
    internal static object Consultar(Cadastro c,PedidoPainelBackbone pedido,IReadOnlyDictionary<Guid,EstadoDeEnlace> estados,IReadOnlyList<DispositivoInventariado> inventario,
        RegistroDeLeiturasBackbone registro,DateTimeOffset agora)
    {
        if(string.IsNullOrWhiteSpace(pedido.Rede)||pedido.Rede.Length>96)throw new InvalidDataException("Escolha rede MPLS.");
        var enlaces=c.Enlaces.Where(e=>e.Camada=="MPLS"&&e.Engenharia?.Rede==pedido.Rede).ToArray();
        if(enlaces.Length is <1 or >512)throw new InvalidDataException("A rede deve ter de 1 a 512 enlaces MPLS cadastrados.");
        var todos=c.Enlaces.Where(e=>e.Engenharia!=null).ToDictionary(e=>e.Id);
        var canais=c.CanaisOpticos??[];
        List<LinhaDeBackbone> linhas=[];
        Dictionary<Guid,Enlace> recursos=[];
        foreach(var e in enlaces)
        {
            List<Enlace> cadeia=[e];
            while(cadeia[^1].Engenharia!.Suporte is Guid id)
            {
                if(cadeia.Count>=16||cadeia.Any(x=>x.Id==id)||!todos.TryGetValue(id,out var pai))throw new InvalidDataException("Cadeia inválida.");
                cadeia.Add(pai);
            }
            foreach(var item in cadeia)recursos.TryAdd(item.Id,item);
            var leituras=cadeia.Select(x=>estados.GetValueOrDefault(x.Id)).ToArray();
            double? livre=leituras.All(x=>x?.LivreMbps is double l&&double.IsFinite(l)&&l>=0)?leituras.Min(x=>x!.LivreMbps):null;
            var motivos=leituras.Where(x=>x?.Evidencia!=null).Select(x=>x!.Evidencia!).Distinct().ToArray();
            var grupos=cadeia.SelectMany(RiscosDeEnlace.Listar).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            bool completo=cadeia.Count>1&&cadeia.All(x=>RiscosDeEnlace.Listar(x).Length>0)&&cadeia[^1].Camada is "L1" or "DWDM" or "GPON";
            var relacionados=canais.Where(x=>!string.IsNullOrWhiteSpace(x.Circuito)&&cadeia.Any(item=>item.Camada is "L1" or "DWDM"&&
                (item.A==x.Alvo||item.B==x.Alvo)&&string.Equals(item.Circuito.Trim(),x.Circuito.Trim(),StringComparison.OrdinalIgnoreCase))).Select(x=>x.Id).ToArray();
            linhas.Add(new(e.Id,e.A,e.B,e.PortaA,e.PortaB,e.Circuito,e.Engenharia!.Custo,e.Engenharia.CapacidadeMbps,livre,
                motivos.Length>0?"Indisponível ou crítico":livre==null?"Sem capacidade demonstrada":livre<=0?"Sem margem livre":"Margem medida",
                motivos,cadeia.Skip(1).Select(x=>x.Id).ToArray(),grupos,completo,relacionados));
        }
        if(recursos.Count>1024)throw new InvalidDataException("Limite de recursos do painel.");
        var riscosAtuais=recursos.Values.Where(x=>estados.GetValueOrDefault(x.Id)?.Evidencia!=null).SelectMany(RiscosDeEnlace.Listar).ToHashSet(StringComparer.OrdinalIgnoreCase);
        linhas=linhas.Select(x=>x.Motivos.Length==0&&x.Grupos.Any(riscosAtuais.Contains)?x with{Estado="Risco compartilhado"}:x).ToList();
        var nos=linhas.SelectMany(x=>new[]{x.A,x.B}).Distinct().ToHashSet();
        var pontos=c.Pontos.ToDictionary(x=>x.Id);
        var ativos=inventario.ToDictionary(x=>x.Id);
        var (mpls,bgp)=registro.Resumos();
        var m=mpls.ToDictionary(x=>x.Equipamento);var b=bgp.ToDictionary(x=>x.Equipamento);
        bool Recente(DateTimeOffset instante)=>instante<=agora&&instante>=agora.AddMinutes(-5);
        var equipamentos=nos.Select(id=>
        {
            var lm=m.GetValueOrDefault(id);var lb=b.GetValueOrDefault(id);
            return new{id,nome=pontos.GetValueOrDefault(id)?.Nome??ativos.GetValueOrDefault(id)?.Name??id.ToString(),
                pop=pontos.GetValueOrDefault(id)?.Pop??ativos.GetValueOrDefault(id)?.Location,
                endereco=ativos.GetValueOrDefault(id)?.Address,mpls=lm,bgp=lb,mplsRecente=lm!=null&&Recente(lm.Instante),bgpRecente=lb!=null&&Recente(lb.Instante)};
        }).OrderBy(x=>x.nome).ToArray();
        var riscos=linhas.SelectMany(x=>x.Grupos.Select(g=>new{Grupo=g,x.Id})).GroupBy(x=>x.Grupo,StringComparer.OrdinalIgnoreCase)
            .Select(g=>new{grupo=g.Key,enlaces=g.Select(x=>x.Id).Distinct().ToArray(),emRisco=riscosAtuais.Contains(g.Key)}).OrderByDescending(x=>x.emRisco).ThenByDescending(x=>x.enlaces.Length).ToArray();
        var idsCanais=linhas.SelectMany(x=>x.Canais).ToHashSet();
        return new{pedido.Rede,instante=agora,equipamentos,linhas,riscos,recursos=recursos.Count,
            canais=canais.Where(x=>idsCanais.Contains(x.Id)).Select(x=>new{x.Id,x.Alvo,x.Nome,x.Circuito,x.FrequenciaMHz}),
            totais=new{enlaces=linhas.Count,criticos=linhas.Count(x=>x.Estado=="Indisponível ou crítico"),risco=linhas.Count(x=>x.Estado=="Risco compartilhado"),
                semMargem=linhas.Count(x=>x.Estado=="Sem margem livre"),semCapacidade=linhas.Count(x=>x.Estado=="Sem capacidade demonstrada"),
                suporteIncompleto=linhas.Count(x=>!x.SuporteCompleto),mplsRecentes=equipamentos.Count(x=>x.mplsRecente),bgpRecentes=equipamentos.Count(x=>x.bgpRecente)}};
    }
}
