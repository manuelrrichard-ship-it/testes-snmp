using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoDeContingenciaBackbone(string Rede,string Prefixo,double DemandaMbps,Guid? Falha,Guid? Queda);
internal sealed record PlanoDePrefixo(RotaDeBackbone Rota,Guid? Destino,CaminhoDeTransporte? Referencia,CaminhoDeTransporte? Restante,CaminhoDeTransporte? Capacidade,CaminhoDeTransporte? Redundante,
    Guid[] Suportes,string[] Riscos,double? CapacidadeLivreConservadora,string Situacao,string[] Observacoes);
internal sealed record ResultadoContingenciaDePrefixo(PedidoDeContingenciaBackbone Pedido,Guid Equipamento,DateTimeOffset Instante,string[] Avisos,PlanoDePrefixo[] Planos,string Nota);
internal static class ContingenciaDePrefixo
{
    internal static ResultadoContingenciaDePrefixo Calcular(Cadastro mapa,LeituraDePrefixo leitura,PedidoDeContingenciaBackbone pedido,IReadOnlyDictionary<Guid,EstadoDeEnlace> estados,CancellationToken ct)
    {
        if(pedido.Rede is null||pedido.Rede.Length is <1 or >96||!double.IsFinite(pedido.DemandaMbps)||pedido.DemandaMbps is <=0 or >100000000||
            pedido.Falha.HasValue&&pedido.Queda.HasValue)throw new InvalidDataException("Rede, demanda incremental ou falha inválida.");
        var enlaces=mapa.Enlaces.Where(x=>x.Engenharia?.Rede==pedido.Rede&&x.Camada=="MPLS").ToArray();
        if(enlaces.Length is <1 or >512)throw new InvalidDataException("Cadastre de 1 a 512 enlaces MPLS na rede selecionada.");
        var nos=enlaces.SelectMany(x=>new[]{x.A,x.B}).ToHashSet();
        if(!nos.Contains(leitura.Equipamento))throw new InvalidDataException("Roteador não é extremo de enlace MPLS da rede cadastrada.");
        var todos=mapa.Enlaces.Where(x=>x.Engenharia!=null).ToDictionary(x=>x.Id);
        Dictionary<Guid,Enlace[]> cadeia=[];
        foreach(var e in enlaces)
        {
            List<Enlace> partes=[e];
            while(partes[^1].Engenharia!.Suporte is Guid pai)
            {
                if(partes.Count>=16||partes.Any(x=>x.Id==pai)||!todos.TryGetValue(pai,out var item))throw new InvalidDataException("Cadeia física inválida.");
                partes.Add(item);
            }
            cadeia[e.Id]=partes.ToArray();
        }
        var recursos=cadeia.Values.SelectMany(x=>x).DistinctBy(x=>x.Id).ToArray();
        if(recursos.Length>512||recursos.Any(x=>!estados.ContainsKey(x.Id)))throw new InvalidDataException("Recursos de suporte ou estados indisponíveis.");
        if(pedido.Falha is Guid falha&&!recursos.Any(x=>x.Id==falha)||pedido.Queda is Guid queda&&!recursos.Any(x=>x.A==queda||x.B==queda))
            throw new InvalidDataException("Falha não pertence às cadeias da rede MPLS selecionada.");
        var planos=new List<PlanoDePrefixo>();
        foreach(var r in leitura.Rotas)
        {
            ct.ThrowIfCancellationRequested();
            string? bloqueio=null;
            Guid? destino=r.DestinosCandidatos.Length==1?r.DestinosCandidatos[0]:null;
            if(r.EstadoPeer!=6)bloqueio="Sessão BGP não comprovada como Established.";
            else if(r.Melhor is null)bloqueio="O agente não informou se a rota é best ou alternativa.";
            else if(destino is not Guid id||!nos.Contains(id)||id==leitura.Equipamento)bloqueio="Next-hop não identificado unicamente como extremo MPLS no cadastro.";
            if(bloqueio!=null)
            {
                planos.Add(new(r,destino,null,null,null,null,[],[],null,"Não demonstrado",[bloqueio]));continue;
            }
            var calc=AnaliseDeTransporte.Avaliar(mapa,pedido.Rede,leitura.Equipamento,destino!.Value,pedido.Falha,pedido.DemandaMbps,estados,pedido.Queda,"MPLS");
            var caminho=calc.Recomendado??calc.Restante;
            var envolvidos=caminho?.Enlaces.SelectMany(id=>cadeia[id]).ToArray()??[];
            var grupos=envolvidos.GroupBy(x=>x.Id).ToArray();
            double? livre=null;
            if(grupos.Length>0&&grupos.All(g=>estados[g.Key].LivreMbps is double n&&double.IsFinite(n)&&n>=0))
                livre=grupos.Min(g=>estados[g.Key].LivreMbps!.Value/g.Count());
            var riscos=envolvidos.SelectMany(RiscosDeEnlace.Listar).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var notas=new List<string>();
            if(envolvidos.Any(x=>RiscosDeEnlace.Listar(x).Length==0))notas.Add("Há recurso sem grupo de risco cadastrado; independência física não comprovada.");
            if(envolvidos.Any(x=>x.Camada=="MPLS"&&x.Engenharia!.Suporte==null))notas.Add("Há enlace MPLS sem vínculo de suporte físico.");
            if(grupos.Any(g=>g.Count()>1))notas.Add("Capacidade de recursos repetidos no caminho foi dividida pela quantidade de utilizações.");
            bool capacidade=calc.Recomendado!=null&&livre is double l&&l>=pedido.DemandaMbps;
            bool suporte=envolvidos.Length>0&&!envolvidos.Any(x=>x.Camada=="MPLS"&&x.Engenharia!.Suporte==null);
            string situacao=calc.Restante==null?"Sem caminho no cenário":!capacidade?"Capacidade não demonstrada":!suporte?"Capacidade calculada; suporte incompleto":"Candidato com capacidade calculada";
            planos.Add(new(r,destino,calc.Referencia,calc.Restante,capacidade?calc.Recomendado:null,calc.Redundante,
                grupos.Select(g=>g.Key).ToArray(),riscos,livre,situacao,notas.ToArray()));
        }
        return new(pedido,leitura.Equipamento,leitura.Instante,leitura.Avisos,planos.OrderBy(x=>x.Capacidade is null).ThenByDescending(x=>x.Rota.Melhor==true).ThenByDescending(x=>x.Rota.LocalPrefCalculada??x.Rota.LocalPref??-1).ToArray(),
            "Simulação consultiva com prefixo BGP observado, demanda incremental e grafo MPLS cadastrado. Não valida política, LFIB, capacidade reservada ou mudança automática. Ranking é triagem, não algoritmo de decisão BGP.");
    }
}
