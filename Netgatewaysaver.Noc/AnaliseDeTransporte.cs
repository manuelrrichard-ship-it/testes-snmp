using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

public sealed record EngenhariaDeEnlace(string Rede,int Custo,double CapacidadeMbps,double ReservaMbps = 0,
    string Grupo = "",int? InterfaceA = null,Guid? Sensor = null,bool Unidirecional = false,string? Pop = null,string? Medicao = null,Guid? Suporte=null,string[]? GruposDeRisco=null);
internal sealed record EstadoDeEnlace(Guid Id,string? Evidencia,double? LivreMbps,string Grupo,string Camada);
internal sealed record CaminhoDeTransporte(Guid[] Pontos,Guid[] Enlaces,long Custo,double? LivreMbps);
internal sealed record DiagnosticoDeTransporte(EstadoDeEnlace[] Enlaces,Guid[] Indisponiveis,Guid[] RiscoComum,
    Guid[] Impactados,Ponto[] Clientes,CaminhoDeTransporte? Referencia,CaminhoDeTransporte? Restante,
    CaminhoDeTransporte? Recomendado,CaminhoDeTransporte? Redundante,Guid[] SemReferencia,int ContratosAfetados=0,decimal Mensalidades=0);

internal static class RiscosDeEnlace
{
    internal static string[] Listar(Enlace e)=>e.Engenharia is { } p
        ? (p.GruposDeRisco??[]).Append(p.Grupo).Where(x=>!string.IsNullOrWhiteSpace(x)).Select(x=>x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray():[];
}

internal static class AnaliseDeTransporte
{
    internal static DiagnosticoDeTransporte Avaliar(Cadastro cadastro,string rede,Guid origem,Guid destino,
        Guid? falha,double demanda,IReadOnlyDictionary<Guid,EstadoDeEnlace> estados,Guid? queda=null,string? camadaRestrita=null)
    {
        var trechos = cadastro.Enlaces.Where(e => e.Engenharia?.Rede == rede && (camadaRestrita==null||e.Camada==camadaRestrita)).OrderBy(e => e.Id).ToArray();
        var todos=cadastro.Enlaces.Where(e=>e.Engenharia!=null).ToDictionary(e=>e.Id);
        var cadeias=new Dictionary<Guid,Enlace[]>();
        foreach (var e in trechos)
        {
            List<Enlace> itens=[e];
            while (itens[^1].Engenharia!.Suporte is Guid pai)
            {
                if (itens.Count>=16 || !todos.TryGetValue(pai,out var superior) || itens.Any(x=>x.Id==pai))
                    throw new InvalidDataException("Dependência física inválida.");
                itens.Add(superior);
            }
            cadeias[e.Id]=itens.ToArray();
        }
        var recursos=cadeias.Values.SelectMany(x=>x).DistinctBy(x=>x.Id).ToArray();
        if (trechos.Length == 0 || string.IsNullOrWhiteSpace(rede) || origem == destino || !double.IsFinite(demanda)
            || demanda is < 0 or > 100000000 || falha != null && !recursos.Any(e => e.Id == falha) || queda!=null && !recursos.Any(e=>e.A==queda || e.B==queda))
            throw new InvalidDataException("Escolha rede, origem, destino e um cenário válido.");
        var vizinhos = new Dictionary<Guid,List<(Guid Proximo,Enlace Trecho)>>();
        foreach (var e in trechos)
        {
            if (!vizinhos.ContainsKey(e.A)) vizinhos[e.A] = [];
            if (!vizinhos.ContainsKey(e.B)) vizinhos[e.B] = [];
            vizinhos[e.A].Add((e.B,e));
            if (!e.Engenharia!.Unidirecional) vizinhos[e.B].Add((e.A,e));
        }
        if (!vizinhos.ContainsKey(origem) || !vizinhos.ContainsKey(destino)) throw new InvalidDataException("Escolha extremos da rede selecionada.");
        var resolvidos=new Dictionary<Guid,EstadoDeEnlace>();
        bool Falhou(Enlace e) => e.Id==falha || e.A==queda || e.B==queda || estados[e.Id].Evidencia!=null;
        var grupos=recursos.Where(Falhou).SelectMany(RiscosDeEnlace.Listar).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var e in trechos)
        {
            var linha=estados[e.Id];
            double? livre=linha.LivreMbps;
            string? motivo=linha.Evidencia;
            foreach (var item in cadeias[e.Id])
            {
                if (Falhou(item)) motivo??=item.Id==e.Id ? "Retirado no cenário" :
                    "Falha de suporte · "+(item.Circuito.Length>0?item.Circuito:item.Id.ToString());
                livre=livre is double a && estados[item.Id].LivreMbps is double b ? Math.Min(a,b) : null;
            }
            resolvidos[e.Id]=linha with {Evidencia=motivo,LivreMbps=livre};
        }
        var estadosRecursos=estados;
        estados=resolvidos;
        var falhas=trechos.Where(e=>estados[e.Id].Evidencia!=null).ToArray();
        var removidos=falhas.Select(e=>e.Id).ToHashSet();
        var correlatos=trechos.Where(e=>!removidos.Contains(e.Id) && cadeias[e.Id].Any(x=>RiscosDeEnlace.Listar(x).Any(grupos.Contains))).Select(e=>e.Id).ToArray();
        removidos.UnionWith(correlatos);

        (CaminhoDeTransporte? Caminho,HashSet<Guid> Alcance) Buscar(Func<Enlace,bool> permitido)
        {
            var dist = new Dictionary<Guid,long> { [origem] = 0 };
            Dictionary<Guid,(Guid Anterior,Guid Enlace)> anterior = [];
            PriorityQueue<Guid,long> fila = new();
            fila.Enqueue(origem,0);
            while (fila.TryDequeue(out var u,out var custo))
            {
                if (dist[u] != custo) continue;
                foreach (var (v,e) in vizinhos[u])
                {
                    if (!permitido(e)) continue;
                    long total = custo+e.Engenharia!.Custo;
                    if (total >= dist.GetValueOrDefault(v,long.MaxValue)) continue;
                    anterior[v] = (u,e.Id);
                    dist[v] = total;
                    fila.Enqueue(v,total);
                }
            }
            var alcance = dist.Keys.ToHashSet();
            if (!alcance.Contains(destino)) return (null,alcance);
            List<Guid> nos = [destino],links = [];
            double? gargalo = double.MaxValue;
            for (var v = destino; v != origem;)
            {
                var (pai,link) = anterior[v];
                links.Add(link);
                nos.Add(pai);
                gargalo = gargalo is double g && estados[link].LivreMbps is double livre ? Math.Min(g,livre) : null;
                v = pai;
            }
            foreach(var g in links.SelectMany(id=>cadeias[id]).GroupBy(x=>x.Id))
            {
                gargalo=gargalo is double a && estadosRecursos[g.Key].LivreMbps is double b
                    ? Math.Min(a,b/g.Count()):null;
            }
            links.Reverse();
            nos.Reverse();
            return (new(nos.ToArray(),links.ToArray(),dist[destino],gargalo),alcance);
        }

        var antes = Buscar(_ => true);
        var depois = Buscar(e => !removidos.Contains(e.Id));
        var aprovada = Buscar(e => !removidos.Contains(e.Id) && estados[e.Id].LivreMbps >= demanda && estados[e.Id].LivreMbps > 0).Caminho;
        if(aprovada!=null&&!(aprovada.LivreMbps>=demanda))aprovada=null;
        CaminhoDeTransporte? alternativa = null;
        if (depois.Caminho != null)
        {
            var fisicos=depois.Caminho.Enlaces.SelectMany(id=>cadeias[id]).ToArray();
            var ocupados=fisicos.Select(x=>x.Id).ToHashSet();
            var riscos=fisicos.SelectMany(RiscosDeEnlace.Listar).ToHashSet(StringComparer.OrdinalIgnoreCase);
            alternativa=Buscar(e=>!removidos.Contains(e.Id) && cadeias[e.Id].All(x=>!ocupados.Contains(x.Id) && !RiscosDeEnlace.Listar(x).Any(riscos.Contains))).Caminho;
        }
        var perdidos = antes.Alcance.Except(depois.Alcance).ToHashSet();
        if (queda==origem) perdidos.Add(origem);
        var contratos=(cadastro.Contratos??[]).Where(x=>perdidos.Contains(x.Cliente)).ToArray();
        return new(trechos.Select(e => estados[e.Id]).ToArray(),falhas.Select(e => e.Id).ToArray(),correlatos,
            perdidos.ToArray(),cadastro.Pontos.Where(p => p.Tipo == "Cliente" && perdidos.Contains(p.Id)).ToArray(),
            antes.Caminho,depois.Caminho,aprovada,alternativa,vizinhos.Keys.Except(antes.Alcance).ToArray(),contratos.Length,contratos.Sum(x=>x.Mensalidade));
    }

    internal static EstadoDeEnlace Classificar(Enlace e,IReadOnlyDictionary<Guid,Sonda> cadastro,IReadOnlyDictionary<Guid,EstadoAtualDeSensor> sensores,
        EstadoDoDispositivo? dispositivo,CicloDePop? ciclo,DateTimeOffset agora)
    {
        var p = e.Engenharia!;
        string? motivo = null;
        double? uso = null;
        bool desconhecido = false;
        if (p.Sensor is Guid id)
        {
            if (sensores.TryGetValue(id,out var l) && !l.DadosSimulados && cadastro.TryGetValue(id,out var s) &&
                l.UltimaColetaUtc >= agora.AddSeconds(-Math.Max(30,s.Intervalo*2)) && l.Estado is EstadoDeSensor.Critico or EstadoDeSensor.Aviso or EstadoDeSensor.Saudavel)
            {
                if (l.Estado == EstadoDeSensor.Critico) motivo = s.Rotulo+" · limite crítico";
            }
            else desconhecido = true;
        }
        if (p.InterfaceA != null && dispositivo is { Reachable:true } && dispositivo.Interfaces.FirstOrDefault(i => i.Index == p.InterfaceA) is { } porta)
        {
            if (!porta.OperUp) motivo ??= "Interface sem link · "+porta.Name;
            else if (porta.TaxaValida) uso = Math.Max(porta.InBps,porta.OutBps)/1e6;
        }
        if (p.Pop != null && ciclo != null && ciclo.Pop == p.Pop && ciclo.Atual(agora) &&
            ciclo.Leituras.FirstOrDefault(x => x.Id == p.Medicao) is { Valor: >= 0, Unidade:"Mbps", Estado:"OK" or "Crítico" } m) uso = m.Valor;
        double? livre = !desconhecido && uso is >= 0 && double.IsFinite(uso.Value) ? Math.Max(0,p.CapacidadeMbps-p.ReservaMbps-uso.Value) : null;
        return new(e.Id,motivo,livre,string.Join(" · ",RiscosDeEnlace.Listar(e)),e.Camada);
    }
}
