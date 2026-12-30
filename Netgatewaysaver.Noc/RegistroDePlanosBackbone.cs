using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoPreparacaoBackbone(PedidoDeContingenciaBackbone Pedido,string Peer,string Justificativa);
public sealed record PlanoMudancaBackbone(Guid Id,Guid Alvo,string Endereco,Guid Operador,DateTimeOffset CriadoUtc,DateTimeOffset ExpiraUtc,
    string Rede,string Prefixo,string Peer,string NextHop,double DemandaMbps,double LivreMbps,Guid[] Pontos,Guid[] Enlaces,Guid? Falha,Guid? Queda,string Justificativa)
{
    public override string ToString()=>Prefixo+" · "+Peer+" → "+NextHop+" · "+ExpiraUtc.ToLocalTime().ToString("HH:mm",System.Globalization.CultureInfo.InvariantCulture);
}
public static class RegistroDePlanosBackbone
{
    private static readonly object Trava=new();
    private static readonly Dictionary<Guid,PlanoMudancaBackbone> Planos=[];
    private static void Limpar()
    {
        var agora=DateTimeOffset.UtcNow;
        foreach(var id in Planos.Where(x=>x.Value.ExpiraUtc<=agora).Select(x=>x.Key).ToArray())Planos.Remove(id);
    }
    private static Guid Autorizar(Guid alvo)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,$"netconf:{alvo}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"netconf:{alvo}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"netconf:{alvo}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.AlterarConfiguracaoDeRede,$"netconf:{alvo}");
        return SessaoAplicacao.UsuarioAtual.Id;
    }
    internal static PlanoMudancaBackbone Preparar(DispositivoInventariado d,ResultadoContingenciaDePrefixo resultado,PedidoPreparacaoBackbone pedido)
    {
        Guid operador=Autorizar(d.Id);
        if(pedido.Justificativa is not {Length:>=12 and <=500} j||j.Any(char.IsControl)||pedido.Peer is not {Length:>=7 and <=15}||
            resultado.Equipamento!=d.Id||resultado.Instante<DateTimeOffset.UtcNow.AddMinutes(-2))
            throw new InvalidDataException("Justificativa, destino ou evidência inválida.");
        var p=resultado.Planos.SingleOrDefault(x=>x.Rota.Peer==pedido.Peer);
        if(p is not {Capacidade:{ } caminho,CapacidadeLivreConservadora:double livre,Situacao:"Candidato com capacidade calculada"}||
            p.Rota.NextHop==null||p.Rota.EstadoPeer!=6||livre<resultado.Pedido.DemandaMbps||p.Observacoes.Any(x=>x.Contains("sem grupo de risco",StringComparison.Ordinal)))
            throw new InvalidDataException("Plano não demonstrou sessão, capacidade e suporte físico com grupos de risco cadastrados.");
        var agora=DateTimeOffset.UtcNow;
        var plano=new PlanoMudancaBackbone(Guid.NewGuid(),d.Id,d.Address,operador,agora,agora.AddMinutes(10),resultado.Pedido.Rede,resultado.Pedido.Prefixo,
            p.Rota.Peer,p.Rota.NextHop,resultado.Pedido.DemandaMbps,livre,caminho.Pontos.ToArray(),caminho.Enlaces.ToArray(),resultado.Pedido.Falha,resultado.Pedido.Queda,j.Trim());
        lock(Trava)
        {
            Limpar();if(Planos.Count>=64)throw new InvalidDataException("Limite de planos temporários.");
            Planos.Add(plano.Id,plano);
        }
        return plano;
    }
    public static PlanoMudancaBackbone[] Consultar(Guid alvo,string endereco)
    {
        Guid operador=Autorizar(alvo);
        lock(Trava){Limpar();return Planos.Values.Where(x=>x.Alvo==alvo&&x.Operador==operador&&x.Endereco==endereco).OrderByDescending(x=>x.CriadoUtc).Select(Copiar).ToArray();}
    }
    private static PlanoMudancaBackbone Copiar(PlanoMudancaBackbone x)=>x with {Pontos=x.Pontos.ToArray(),Enlaces=x.Enlaces.ToArray()};
    public static PlanoMudancaBackbone Verificar(Guid id,Guid alvo,string endereco,bool consumir)
    {
        Guid operador=Autorizar(alvo);
        lock(Trava)
        {
            Limpar();
            if(!Planos.TryGetValue(id,out var p)||p.Alvo!=alvo||p.Operador!=operador||p.Endereco!=endereco)
                throw new UnauthorizedAccessException("Plano expirado ou não pertence ao operador e equipamento.");
            if(consumir)Planos.Remove(id);
            return Copiar(p);
        }
    }
}
