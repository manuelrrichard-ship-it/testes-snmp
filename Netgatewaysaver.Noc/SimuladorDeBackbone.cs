namespace Netgatewaysaver.Noc;

internal sealed record PedidoDeSimulacaoBackbone(string Rede,string Prefixo,double DemandaMbps,string Tipo,int Ordem);
internal sealed record CenarioDePrefixo(int Ordem,string[] Falhas,string Resultado,int RotasComCaminho,int RotasComCapacidade,string? Peer,string? NextHop,double? LivreMbps,Guid[] Caminho);
internal static class SimuladorDeBackbone
{
    internal static object Calcular(Cadastro mapa,LeituraDePrefixo leitura,PedidoDeSimulacaoBackbone pedido,IReadOnlyDictionary<Guid,EstadoDeEnlace> estados,CancellationToken ct)
    {
        if(pedido.Ordem is not (1 or 2)||pedido.Tipo is not ("enlace" or "risco" or "equipamento" or "pop")||
            string.IsNullOrWhiteSpace(pedido.Rede)||pedido.Rede.Length>96||!double.IsFinite(pedido.DemandaMbps)||pedido.DemandaMbps is <=0 or >100000000)
            throw new InvalidDataException("Cenário MPLS inválido.");
        var enlaces=mapa.Enlaces.Where(x=>x.Engenharia?.Rede==pedido.Rede&&x.Camada=="MPLS").ToArray();
        if(enlaces.Length is <1 or >512)throw new InvalidDataException("Cadastre os enlaces MPLS da rede.");
        var todos=mapa.Enlaces.Where(x=>x.Engenharia!=null).ToDictionary(x=>x.Id);
        Dictionary<Guid,Enlace> recursos=[];
        foreach(var e in enlaces)
        {
            var atual=e;HashSet<Guid> visitados=[];
            while(true)
            {
                if(!visitados.Add(atual.Id)||visitados.Count>16)throw new InvalidDataException("Cadeia física inválida.");
                recursos.TryAdd(atual.Id,atual);
                if(atual.Engenharia!.Suporte is not Guid pai)break;
                if(!todos.TryGetValue(pai,out var superior))throw new InvalidDataException("Suporte ausente.");
                atual=superior;
            }
        }
        if(recursos.Count>512||recursos.Keys.Any(x=>!estados.ContainsKey(x)))throw new InvalidDataException("Estados de suporte incompletos.");
        string Rotulo(Guid id)=>mapa.Pontos.FirstOrDefault(x=>x.Id==id)?.Nome??id.ToString();
        var pontos=recursos.Values.SelectMany(e=>new[]{e.A,e.B}).Distinct().ToArray();
        var gruposPop=mapa.Pontos.Where(x=>pontos.Contains(x.Id)&&!string.IsNullOrWhiteSpace(x.Pop)).GroupBy(x=>x.Pop.Trim(),StringComparer.OrdinalIgnoreCase);
        var unidades=pedido.Tipo switch
        {
            "enlace"=>recursos.Values.Select(e=>new UnidadeDeFalha((string.IsNullOrWhiteSpace(e.Circuito)?e.Id.ToString():e.Circuito)+" · "+Rotulo(e.A)+" / "+Rotulo(e.B),[e.Id])).ToArray(),
            "risco"=>recursos.Values.SelectMany(e=>RiscosDeEnlace.Listar(e).Select(g=>new{Grupo=g,e.Id})).GroupBy(e=>e.Grupo,StringComparer.OrdinalIgnoreCase)
                .Select(g=>new UnidadeDeFalha(g.Key,g.Select(x=>x.Id).Distinct().ToArray())).ToArray(),
            "equipamento"=>pontos.Select(id=>new UnidadeDeFalha(Rotulo(id),recursos.Values.Where(e=>e.A==id||e.B==id).Select(e=>e.Id).ToArray())).ToArray(),
            _=>gruposPop.Select(g=>new UnidadeDeFalha(g.Key,recursos.Values.Where(e=>g.Any(p=>p.Id==e.A||p.Id==e.B)).Select(e=>e.Id).ToArray())).ToArray()
        };
        if(unidades.Length==0||unidades.Length>(pedido.Ordem==1?48:12)||pedido.Ordem==2&&unidades.Length<2)
            throw new InvalidDataException("Limite: N-1 até 48 unidades; N-2 de 2 a 12. Divida a rede ou escolha outro tipo.");
        var basePedido=new PedidoDeContingenciaBackbone(pedido.Rede,pedido.Prefixo,pedido.DemandaMbps,null,null);
        CenarioDePrefixo Avaliar(UnidadeDeFalha? a,UnidadeDeFalha? b)
        {
            ct.ThrowIfCancellationRequested();
            var copia=new Dictionary<Guid,EstadoDeEnlace>(estados);
            foreach(Guid id in (a?.Enlaces??[]).Concat(b?.Enlaces??[]).Distinct())
                copia[id]=copia[id] with {Evidencia="Falha hipotética"};
            var plano=ContingenciaDePrefixo.Calcular(mapa,leitura,basePedido,copia,ct);
            var viaveis=plano.Planos.Where(x=>x.Capacidade!=null).ToArray();
            var candidato=viaveis.FirstOrDefault(x=>x.Situacao=="Candidato com capacidade calculada")??viaveis.FirstOrDefault()??plano.Planos.FirstOrDefault(x=>x.Restante!=null);
            string resultado=viaveis.Any(x=>x.Situacao=="Candidato com capacidade calculada")?"Candidato com capacidade calculada":
                viaveis.Length>0?"Capacidade calculada; suporte incompleto":plano.Planos.Any(x=>x.Restante!=null)?"Capacidade não demonstrada":"Sem caminho demonstrado";
            return new(b!=null?2:a!=null?1:0,b!=null?[a!.Nome,b.Nome]:a!=null?[a.Nome]:[],resultado,
                plano.Planos.Count(x=>x.Restante!=null),viaveis.Length,candidato?.Rota.Peer,candidato?.Rota.NextHop,
                candidato?.CapacidadeLivreConservadora,(candidato?.Capacidade??candidato?.Restante)?.Pontos??[]);
        }
        var referencia=Avaliar(null,null);
        List<CenarioDePrefixo> cenarios=[];
        for(int i=0;i<unidades.Length;i++)
        {
            cenarios.Add(Avaliar(unidades[i],null));
            if(pedido.Ordem==2)for(int j=i+1;j<unidades.Length;j++)cenarios.Add(Avaliar(unidades[i],unidades[j]));
        }
        return new{pedido,leitura.Instante,leitura.Equipamento,leitura.Avisos,referencia,unidades=unidades.Length,
            semPop=pontos.Count(id=>!mapa.Pontos.Any(x=>x.Id==id&&!string.IsNullOrWhiteSpace(x.Pop))),
            semGrupo=recursos.Values.Count(e=>RiscosDeEnlace.Listar(e).Length==0),
            cenarios=cenarios.OrderBy(x=>x.RotasComCapacidade).ThenBy(x=>x.RotasComCaminho).ThenBy(x=>x.LivreMbps).ToArray()};
    }
}
