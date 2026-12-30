using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

public sealed record MontagemDeRack(Guid Equipamento,int InicioU,int AlturaU,string Alimentacao);
public sealed record RackNoc(Guid Id,long Revisao,string Nome,string Pop,string Local,int AlturaU,
    double? LimiteAW,double? LimiteBW,Guid? SensorA,Guid? SensorB,MontagemDeRack[] Montagens);
internal sealed record PedidoDeMontagem(long Revisao,MontagemDeRack Montagem,bool Excluir);
internal sealed record RevisaoRack(long Revisao);

public sealed partial class CadastroNoc
{
    internal static bool SensorDePotencia(Sonda s) => s.Tipo == "snmp.numeric" && string.Equals(s.UnidadeCanal.Trim(),"W",StringComparison.OrdinalIgnoreCase);
    internal static void ValidarRacks(Cadastro c,IReadOnlyList<DispositivoInventariado>? dispositivos=null)
    {
        var racks=c.Racks??[];
        if(racks.Length>500||racks.Any(x=>x is null)||racks.DistinctBy(x=>x.Id).Count()!=racks.Length)
            throw new InvalidDataException("Cadastro de racks inválido.");
        HashSet<Guid> equipamentos=[];
        HashSet<Guid> medidores=[];
        var ativos=dispositivos?.Select(x=>x.Id).ToHashSet();
        var sensores=c.Sondas.ToDictionary(x=>x.Id);
        foreach(var rack in racks)
        {
            Texto(rack.Nome);Texto(rack.Pop);Texto(rack.Local,true);
            if(rack.Id==Guid.Empty||rack.Revisao<1||rack.AlturaU is <1 or >60||rack.Montagens is null||rack.Montagens.Length>60||
                rack.Montagens.Any(x=>x is null)||!Potencia(rack.LimiteAW)||!Potencia(rack.LimiteBW))
                throw new InvalidDataException("Confira altura, limites e montagens do rack.");
            HashSet<int> unidades=[];
            foreach(var m in rack.Montagens)
            {
                if(m.Equipamento==Guid.Empty||ativos is not null&&!ativos.Contains(m.Equipamento)||!equipamentos.Add(m.Equipamento)||
                    m.InicioU<1||m.InicioU>rack.AlturaU||m.AlturaU<1||m.AlturaU>rack.AlturaU-m.InicioU+1||
                    m.Alimentacao is not ("A" or "B" or "A+B" or "Não informada"))
                    throw new InvalidDataException("Equipamento duplicado, posição ou alimentação inválida.");
                for(int u=m.InicioU;u<m.InicioU+m.AlturaU;u++)
                    if(!unidades.Add(u))throw new InvalidDataException("Posições U sobrepostas.");
            }
            foreach(Guid? id in new[]{rack.SensorA,rack.SensorB})
                if(id.HasValue&&(!medidores.Add(id.Value)||!sensores.TryGetValue(id.Value,out var s)||
                    !SensorDePotencia(s)||!rack.Montagens.Any(x=>x.Equipamento==s.Alvo)))
                    throw new InvalidDataException("Vincule um sensor em watts, de equipamento montado neste rack e exclusivo de uma alimentação.");
        }
        static bool Potencia(double? w)=>w is null||double.IsFinite(w.Value)&&w.Value>0&&w.Value<=1_000_000;
    }

    internal Task SalvarRackAsync(RackNoc rack,CancellationToken ct)=>AlterarAsync(ct,c=>
    {
        var anterior=(c.Racks??[]).SingleOrDefault(x=>x.Id==rack.Id);
        if(rack.Id==Guid.Empty)rack=rack with {Id=Guid.NewGuid(),Revisao=1,Montagens=[],SensorA=null,SensorB=null};
        else
        {
            if(anterior is null||rack.Revisao!=anterior.Revisao)throw new Netgatewaysaver.PostgreSql.ConflitoDeCadastroException();
            rack=rack with {Revisao=checked(anterior.Revisao+1),Montagens=anterior.Montagens};
        }
        return c with {Racks=[..(c.Racks??[]).Where(x=>x.Id!=rack.Id),rack]};
    });

    internal Task MontarEquipamentoAsync(Guid id,PedidoDeMontagem pedido,CancellationToken ct)=>AlterarAsync(ct,c=>
    {
        var rack=(c.Racks??[]).SingleOrDefault(x=>x.Id==id)??throw new InvalidDataException("Rack inexistente.");
        if(rack.Revisao!=pedido.Revisao)throw new Netgatewaysaver.PostgreSql.ConflitoDeCadastroException();
        if(pedido.Montagem is null)throw new InvalidDataException();
        var montagens=rack.Montagens.Where(x=>x.Equipamento!=pedido.Montagem.Equipamento).ToArray();
        if(!pedido.Excluir)montagens=[..montagens,pedido.Montagem];
        return c with {Racks=(c.Racks??[]).Select(x=>x.Id==id?rack with {Montagens=montagens,Revisao=checked(rack.Revisao+1)}:x).ToArray()};
    });

    internal Task ExcluirRackAsync(Guid id,long revisao,CancellationToken ct)=>AlterarAsync(ct,c=>
    {
        var rack=(c.Racks??[]).SingleOrDefault(x=>x.Id==id)??throw new InvalidDataException("Rack inexistente.");
        if(rack.Revisao!=revisao)throw new Netgatewaysaver.PostgreSql.ConflitoDeCadastroException();
        if(rack.Montagens.Length!=0)throw new InvalidDataException("Desmonte os equipamentos primeiro.");
        return c with {Racks=(c.Racks??[]).Where(x=>x.Id!=id).ToArray()};
    });
}

internal static class PainelDeRacks
{
    internal static object Consultar(CadastroNoc cadastro,IReadOnlyList<DispositivoInventariado> dispositivos,
        IReadOnlyList<EstadoAtualDeSensor> medidas,DateTimeOffset agora)
    {
        var c=cadastro.Atual;
        var ativos=dispositivos.ToDictionary(x=>x.Id);
        var leituras=medidas.Where(x=>!x.DadosSimulados).DistinctBy(x=>x.SensorId).ToDictionary(x=>x.SensorId);
        var regras=cadastro.Resolver(c,leituras);
        var sensores=c.Sondas.ToDictionary(x=>x.Id);
        (double? Valor,string Estado,DateTimeOffset? Instante) Leitura(Sonda s)
        {
            var atual=leituras.GetValueOrDefault(s.Id);
            var regra=regras[s.Id];
            bool recente=!regra.Pausado&&!regra.Dependente&&atual?.UltimaColetaUtc is DateTimeOffset quando&&quando<=agora&&
                quando>=agora.AddSeconds(-Math.Max(30,2*regra.Intervalo))&&
                atual.Estado is EstadoDeSensor.Saudavel or EstadoDeSensor.Aviso or EstadoDeSensor.Critico&&
                atual.ValorAtual is double valor&&double.IsFinite(valor);
            return (recente?atual!.ValorAtual:null,regra.Pausado?"Pausado":regra.Dependente?"Dependente":recente?atual!.Estado.ToString():"Sem dados",atual?.UltimaColetaUtc);
        }
        object Alimentacao(Guid? id,double? limite)
        {
            if(id is Guid sid&&sensores.TryGetValue(sid,out var s))
            {
                var dado=Leitura(s);
                double? w=dado.Valor is >=0?dado.Valor:null;
                double? percentual=w is double consumo&&limite is double cap&&cap>0?consumo/cap*100:null;
                return new {sensor=id,rotulo=s.Rotulo,watts=w,limiteW=limite,percentual,estado=dado.Estado,instante=dado.Instante};
            }
            return new {sensor=id,rotulo="",watts=(double?)null,limiteW=limite,percentual=(double?)null,estado="Não vinculado",instante=(DateTimeOffset?)null};
        }
        return (c.Racks??[]).OrderBy(x=>x.Pop).ThenBy(x=>x.Nome).Select(rack=>
        {
            var montados=rack.Montagens.Select(m=>m.Equipamento).ToHashSet();
            return new {rack,livres=rack.AlturaU-rack.Montagens.Sum(x=>x.AlturaU),
                a=Alimentacao(rack.SensorA,rack.LimiteAW),b=Alimentacao(rack.SensorB,rack.LimiteBW),
                montagens=rack.Montagens.Select(m=>new {m.Equipamento,m.InicioU,m.AlturaU,m.Alimentacao,
                    nome=ativos.GetValueOrDefault(m.Equipamento)?.Name??"Equipamento indisponível",tipo=ativos.GetValueOrDefault(m.Equipamento)?.Type}),
                medicoes=c.Sondas.Where(s=>montados.Contains(s.Alvo)&&(s.Tipo.StartsWith("power.",StringComparison.Ordinal)||
                    s.Tipo.StartsWith("ambient.",StringComparison.Ordinal)||s.Tipo is "snmp.temperature" or "fan.status"||CadastroNoc.SensorDePotencia(s)))
                    .Select(s=>{var l=Leitura(s);return new {s.Id,s.Alvo,s.Rotulo,s.Tipo,s.UnidadeCanal,
                        unidade=CatalogoDeSensores.Obter(s.Tipo)?.Unidade.ToString(),valor=l.Valor,estado=l.Estado,instante=l.Instante};}),
                alimentacaoDesconhecida=rack.Montagens.Count(x=>x.Alimentacao=="Não informada"),
                alimentacaoUnica=rack.Montagens.Count(x=>x.Alimentacao is "A" or "B")};
        }).ToArray();
    }
}
