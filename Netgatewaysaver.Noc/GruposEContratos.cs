using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

public sealed record GrupoDeMonitoramento(string Caminho,int? Intervalo,DateTimeOffset? PausaAte,string Equipe="",Guid? Depende=null);
public sealed record ContratoDeCliente(Guid Cliente,string Contrato,decimal Mensalidade,string Plano="");
internal sealed record AplicacaoDeModelo(Guid[] Sensores,Guid[] Alvos);
internal sealed record PoliticaEfetiva(int Intervalo,bool Pausado,string Equipe,bool Dependente);

public sealed partial class CadastroNoc
{
    private static void ValidarGestao(Cadastro c)
    {
        ValidarPaineis(c);
        var grupos=c.Grupos??[];
        var contratos=c.Contratos??[];
        if (grupos.Length>1024 || contratos.Length>8192) throw new InvalidDataException("Limite de grupos ou contratos atingido.");
        var nomes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clientes=c.Pontos.Where(p=>p.Tipo=="Cliente").Select(p=>p.Id).ToHashSet();
        foreach (var g in grupos)
        {
            if (g==null) throw new InvalidDataException();
            Texto(g.Caminho);
            Texto(g.Equipe,true);
            var partes=g.Caminho.Split('/');
            if (g.Intervalo is <5 or >86400 || !nomes.Add(g.Caminho) || partes.Length>12 ||
                partes.Any(x=>x.Length==0 || x!=x.Trim()) || g.Depende!=null && !c.Sondas.Any(x=>x.Id==g.Depende))
                throw new InvalidDataException("Confira o caminho, o intervalo e a dependência do grupo.");
        }
        nomes.Clear();
        foreach (var item in contratos)
        {
            if (item==null) throw new InvalidDataException();
            Texto(item.Contrato);
            Texto(item.Plano,true);
            if (!clientes.Contains(item.Cliente) || !nomes.Add(item.Contrato) || item.Mensalidade is <0 or >100000000 ||
                decimal.Round(item.Mensalidade,2)!=item.Mensalidade)
                throw new InvalidDataException("Confira o cliente, o número único e o valor em reais de cada contrato.");
        }
        if (c.Enlaces.Any(x=>x.Engenharia?.Suporte!=null))
        {
            var enlaces=c.Enlaces.ToDictionary(x=>x.Id);
            foreach (var x in c.Enlaces)
            {
                var e=x;
                HashSet<Guid> vistos=[x.Id];
                while (e.Engenharia?.Suporte is Guid id)
                {
                    if (!vistos.Add(id) || vistos.Count>16 || !enlaces.TryGetValue(id,out var suporte) || suporte.Engenharia==null)
                        throw new InvalidDataException("Suporte ausente, circular ou com mais de 16 níveis.");
                    e=suporte;
                }
            }
        }
    }

    internal Task GrupoAsync(GrupoDeMonitoramento g,CancellationToken ct) => AlterarAsync(ct,c=>
        c with {Grupos=[..(c.Grupos??[]).Where(x=>!string.Equals(x.Caminho,g.Caminho,StringComparison.OrdinalIgnoreCase)),g]});

    internal Task ContratosAsync(ContratoDeCliente[] itens,CancellationToken ct) => AlterarAsync(ct,c=>
    {
        if (itens.Length is 0 or >8192 || itens.Any(x=>x==null)) throw new InvalidDataException("Lote de contratos inválido.");
        var chaves=itens.Select(x=>x.Contrato).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return c with {Contratos=[..(c.Contratos??[]).Where(x=>!chaves.Contains(x.Contrato)),..itens]};
    });

    internal Task ModeloAsync(AplicacaoDeModelo lote,CancellationToken ct) => AlterarAsync(ct,c=>
    {
        if (lote.Sensores is not {Length: >=1 and <=256} || lote.Alvos is not {Length: >=1 and <=256})
            throw new InvalidDataException("Escolha os sensores do modelo e os equipamentos de destino.");
        var ativos=inventario().ToDictionary(d=>d.Id);
        var copias=new List<Sonda>();
        var registrados=c.Sondas.Select(s=>(s.Alvo,s.Tipo,s.Rotulo)).ToHashSet();
        foreach (var id in lote.Sensores.Distinct())
        {
            var s=c.Sondas.SingleOrDefault(x=>x.Id==id) ?? throw new InvalidDataException("Sensor de origem ausente.");
            foreach (var alvo in lote.Alvos.Distinct())
            {
                if (!ativos.TryGetValue(alvo,out var d) || EhSnmp(s.Tipo) && !d.SnmpEnabled)
                    throw new InvalidDataException("Ativo indisponível ou sem SNMP para este modelo.");
                if (registrados.Add((alvo,s.Tipo,s.Rotulo))) copias.Add(s with {Id=Guid.NewGuid(),Alvo=alvo,PontoMedido=null});
                if (copias.Count+c.Sondas.Length>2048) throw new InvalidDataException("O lote excede o limite de sensores.");
            }
        }
        if (copias.Count==0) throw new InvalidDataException("Os destinos já possuem esses sensores.");
        return c with {Sondas=[..c.Sondas,..copias]};
    });

    internal Dictionary<Guid,PoliticaEfetiva> Resolver(Cadastro c,IReadOnlyDictionary<Guid,EstadoAtualDeSensor> estados)
    {
        var locais=inventario().ToDictionary(d=>d.Id,d=>d.Location??"");
        foreach (var p in c.Pontos) locais[p.Id]=p.Pop;
        var agora=DateTimeOffset.UtcNow;
        var regras=(c.Grupos??[]).OrderBy(x=>x.Caminho.Length).ToArray();
        var efetivas=new Dictionary<Guid,PoliticaEfetiva>();
        var pais=new Dictionary<Guid,Guid>();
        foreach (var s in c.Sondas)
        {
            string caminho=locais.GetValueOrDefault(s.Alvo,"")+"/";
            string equipe="";
            int intervalo=s.Intervalo;
            bool pausa=false;
            foreach (var g in regras)
            {
                if (!caminho.StartsWith(g.Caminho+"/",StringComparison.OrdinalIgnoreCase)) continue;
                if (g.Equipe.Length>0) equipe=g.Equipe;
                intervalo=g.Intervalo??intervalo;
                pausa|=g.PausaAte>agora;
                if (g.Depende is Guid dep && dep!=s.Id) pais[s.Id]=dep;
            }
            efetivas[s.Id]=new(intervalo,pausa,equipe,false);
        }
        foreach (var id in pais.Keys)
        {
            var atual=id;
            var vistos=new HashSet<Guid>{id};
            bool bloqueado=false;
            while (pais.TryGetValue(atual,out var pai))
            {
                if (!vistos.Add(pai)) throw new InvalidDataException("Dependência circular entre grupos.");
                var regra=efetivas[pai];
                bloqueado|=regra.Pausado || !estados.TryGetValue(pai,out var e) || e.DadosSimulados ||
                    e.Estado is not (EstadoDeSensor.Saudavel or EstadoDeSensor.Aviso) || e.UltimaColetaUtc==null ||
                    e.UltimaColetaUtc<agora.AddSeconds(-Math.Max(30,2*regra.Intervalo));
                atual=pai;
            }
            efetivas[id]=efetivas[id] with {Dependente=bloqueado};
        }
        return efetivas;
    }
}
