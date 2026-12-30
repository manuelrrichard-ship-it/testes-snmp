namespace Netgatewaysaver.Noc;

internal sealed record PedidoRedundancia(string Rede,Guid Origem,Guid Destino,double DemandaMbps,int Ordem,string Tipo);
internal sealed record UnidadeDeFalha(string Nome,Guid[] Enlaces);
internal sealed record CenarioDeRedundancia(int Ordem,string[] Falhas,string Resultado,double? LivreMbps,Guid[] Caminho,int Impactados);

internal static class AuditoriaDeRedundancia
{
    internal static object Calcular(Cadastro mapa,PedidoRedundancia pedido,IReadOnlyDictionary<Guid,EstadoDeEnlace> estados,CancellationToken ct)
    {
        if(pedido.Ordem is not (1 or 2)||pedido.Tipo is not ("enlace" or "equipamento" or "risco")||
            pedido.Origem==pedido.Destino||!double.IsFinite(pedido.DemandaMbps)||pedido.DemandaMbps is <=0 or >100000000||
            string.IsNullOrWhiteSpace(pedido.Rede)||pedido.Rede.Length>96)
            throw new InvalidDataException("Cenário inválido.");
        var trechos=mapa.Enlaces.Where(e=>e.Engenharia?.Rede==pedido.Rede).ToArray();
        var todos=mapa.Enlaces.Where(e=>e.Engenharia!=null).ToDictionary(e=>e.Id);
        if(trechos.Length==0||trechos.Length>512)throw new InvalidDataException("Escolha rede de engenharia de até 512 enlaces.");
        Dictionary<Guid,Enlace> recursos=[];
        foreach(var e in trechos)
        {
            var atual=e;
            HashSet<Guid> cadeia=[];
            while(true)
            {
                if(!cadeia.Add(atual.Id)||cadeia.Count>16)throw new InvalidDataException("Cadeia física inválida.");
                recursos.TryAdd(atual.Id,atual);
                if(atual.Engenharia!.Suporte is not Guid pai)break;
                if(!todos.TryGetValue(pai,out var superior))throw new InvalidDataException("Suporte ausente.");
                atual=superior;
            }
        }
        if(recursos.Count>512)throw new InvalidDataException("Escolha rede com até 512 recursos de suporte.");
        string NomeEnlace(Enlace e)=>string.IsNullOrWhiteSpace(e.Circuito)?e.Id.ToString():e.Circuito+" · "+e.PortaA+" / "+e.PortaB;
        string NomeNo(Guid id)=>mapa.Pontos.FirstOrDefault(p=>p.Id==id)?.Nome??id.ToString();
        var gruposRisco=recursos.Values.SelectMany(e=>RiscosDeEnlace.Listar(e).Select(g=>new {Grupo=g,Enlace=e.Id}))
            .GroupBy(x=>x.Grupo,StringComparer.OrdinalIgnoreCase)
            .Select(x=>new UnidadeDeFalha(x.Key,x.Select(y=>y.Enlace).Distinct().ToArray())).OrderBy(x=>x.Nome,StringComparer.OrdinalIgnoreCase).ToArray();
        UnidadeDeFalha[] unidades=pedido.Tipo switch
        {
            "enlace"=>recursos.Values.Select(e=>new UnidadeDeFalha(NomeEnlace(e),[e.Id])).ToArray(),
            "risco"=>gruposRisco,
            _=>recursos.Values.SelectMany(e=>new[]{e.A,e.B}).Distinct().Where(n=>n!=pedido.Origem&&n!=pedido.Destino)
                .Select(n=>new UnidadeDeFalha(NomeNo(n),recursos.Values.Where(e=>e.A==n||e.B==n).Select(e=>e.Id).ToArray())).ToArray()
        };
        int limite=pedido.Ordem==1?96:40;
        if(unidades.Length==0||unidades.Length>limite||pedido.Ordem==2&&unidades.Length<2)
            throw new InvalidDataException("Quantidade de unidades incompatível com o nível solicitado. Divida a rede ou selecione outro tipo.");
        if(recursos.Keys.Any(id=>!estados.ContainsKey(id)))throw new InvalidDataException("Estados da topologia indisponíveis.");
        var baseAtual=AnaliseDeTransporte.Avaliar(mapa,pedido.Rede,pedido.Origem,pedido.Destino,null,pedido.DemandaMbps,estados);
        List<CenarioDeRedundancia> resultados=[];
        void Simular(UnidadeDeFalha a,UnidadeDeFalha? b)
        {
            ct.ThrowIfCancellationRequested();
            Dictionary<Guid,EstadoDeEnlace> provisoriamente=new(estados);
            foreach(var id in a.Enlaces.Concat(b?.Enlaces??[]).Distinct())
            {
                var estado=provisoriamente[id];
                provisoriamente[id]=estado with {Evidencia=estado.Evidencia??"Falha hipotética"};
            }
            var r=AnaliseDeTransporte.Avaliar(mapa,pedido.Rede,pedido.Origem,pedido.Destino,null,pedido.DemandaMbps,provisoriamente);
            string situacao=r.Restante is null?"Sem caminho no cadastro":r.Recomendado is null?"Capacidade não demonstrada":"Demanda atendida no cálculo";
            var caminho=r.Recomendado??r.Restante;
            resultados.Add(new(b is null?1:2,b is null?[a.Nome]:[a.Nome,b.Nome],situacao,caminho?.LivreMbps,caminho?.Pontos??[],r.Impactados.Length));
        }
        for(int i=0;i<unidades.Length;i++)
        {
            Simular(unidades[i],null);
            if(pedido.Ordem==2)for(int j=i+1;j<unidades.Length;j++)Simular(unidades[i],unidades[j]);
        }
        bool DependeDe(Enlace e,Guid[] ids)
        {
            var atual=e;
            for(int i=0;i<16;i++)
            {
                if(ids.Contains(atual.Id))return true;
                if(atual.Engenharia!.Suporte is not Guid pai||!todos.TryGetValue(pai,out var superior))return false;
                atual=superior;
            }
            return false;
        }
        return new
        {
            pedido,instante=DateTimeOffset.UtcNow,unidades=unidades.Length,recursos=recursos.Count,
            semGrupoDeRisco=recursos.Values.Count(x=>RiscosDeEnlace.Listar(x).Length==0),
            gruposDeRisco=gruposRisco.Select(x=>new {x.Nome,recursos=x.Enlaces.Select(id=>NomeEnlace(recursos[id])).ToArray(),
                enlacesDependentes=trechos.Count(e=>DependeDe(e,x.Enlaces))}).ToArray(),
            baseAtual=baseAtual.Recomendado is not null?"Demanda atendida no cálculo":baseAtual.Restante is null?"Sem caminho no cadastro":"Capacidade não demonstrada",
            resumo=resultados.GroupBy(x=>x.Ordem).Select(g=>new {ordem=g.Key,total=g.Count(),
                semCaminho=g.Count(x=>x.Resultado=="Sem caminho no cadastro"),semCapacidade=g.Count(x=>x.Resultado=="Capacidade não demonstrada"),
                favoraveis=g.Count(x=>x.Resultado=="Demanda atendida no cálculo")}),
            cenarios=resultados.OrderBy(x=>x.Resultado=="Sem caminho no cadastro"?0:x.Resultado=="Capacidade não demonstrada"?1:2)
                .ThenByDescending(x=>x.Impactados).ThenBy(x=>x.LivreMbps).ToArray()
        };
    }
}
