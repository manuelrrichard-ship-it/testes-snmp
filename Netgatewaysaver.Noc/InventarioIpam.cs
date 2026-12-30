using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

public sealed record ReservaIpam(string Endereco,string Finalidade,Guid? Equipamento);
public sealed record RedeIpam(Guid Id,long Revisao,string Nome,string Pop,string Vrf,string Cidr,int? Vlan,string Gateway,ReservaIpam[] Reservas);

internal sealed record FaixaIpam(int Bits,int Prefixo,BigInteger Inicio,BigInteger Fim,BigInteger Primeiro,BigInteger Ultimo)
{
    internal static IPAddress Endereco(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)||texto.Length>64||texto.Contains('%')||!IPAddress.TryParse(texto,out var ip)||ip.IsIPv4MappedToIPv6||
            ip.AddressFamily==AddressFamily.InterNetwork && ip.ToString()!=texto)
            throw new InvalidDataException("Endereço IP inválido ou não canônico.");
        return ip;
    }

    internal static BigInteger Valor(IPAddress ip)=>new(ip.GetAddressBytes(),isUnsigned:true,isBigEndian:true);
    internal static FaixaIpam Analisar(string cidr)
    {
        var p=(cidr??"").Split('/');
        if(p.Length!=2||!int.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out int prefixo))throw new InvalidDataException("CIDR inválido.");
        var ip=Endereco(p[0]);
        int bits=ip.AddressFamily==AddressFamily.InterNetwork?32:128;
        if(prefixo<0||prefixo>bits)throw new InvalidDataException("Prefixo inválido.");
        var inicio=Valor(ip);
        var total=BigInteger.One<<(bits-prefixo);
        if(inicio%total!=0)throw new InvalidDataException("Informe o endereço de rede, não o endereço de host.");
        var fim=inicio+total-1;
        bool excluir=bits==32 && prefixo<=30;
        return new(bits,prefixo,inicio,fim,excluir?inicio+1:inicio,excluir?fim-1:fim);
    }
    internal bool Contem(IPAddress ip,bool utilizavel=false)
    {
        if(ip.GetAddressBytes().Length*8!=Bits)return false;
        var v=Valor(ip);return utilizavel?v>=Primeiro&&v<=Ultimo:v>=Inicio&&v<=Fim;
    }
    internal string Formatar(BigInteger valor)
    {
        byte[] b=valor.ToByteArray(isUnsigned:true,isBigEndian:true), destino=new byte[Bits/8];
        b.CopyTo(destino, destino.Length-b.Length);
        return new IPAddress(destino).ToString();
    }
    internal bool Sobrepoe(FaixaIpam outra)=>Bits==outra.Bits&&Inicio<=outra.Fim&&outra.Inicio<=Fim;
    internal string Cidr=>Formatar(Inicio)+"/"+Prefixo.ToString(CultureInfo.InvariantCulture);
}

public sealed partial class CadastroNoc
{
    internal static void ValidarIpam(Cadastro c,IReadOnlyList<DispositivoInventariado>? inventario=null)
    {
        var redes=c.RedesIpam??[];
        if(redes.Length>1024||redes.Any(x=>x is null)||redes.Select(x=>x.Id).Distinct().Count()!=redes.Length)
            throw new InvalidDataException("Cadastro IPAM inválido.");
        var ativos=inventario?.ToDictionary(d=>d.Id);
        var escopos=new Dictionary<(string,string),List<FaixaIpam>>();
        int reservas=0;
        foreach(var rede in redes)
        {
            Texto(rede.Nome);Texto(rede.Pop);Texto(rede.Vrf);Texto(rede.Cidr);Texto(rede.Gateway,true);
            if(rede.Id==Guid.Empty||rede.Revisao<1||rede.Vlan is <1 or >4094||rede.Reservas is null||rede.Reservas.Any(x=>x is null)||
                (reservas+=rede.Reservas.Length)>8192)throw new InvalidDataException("Rede ou quantidade de reservas inválida.");
            var faixa=FaixaIpam.Analisar(rede.Cidr);
            var chave=(rede.Pop.Trim().ToUpperInvariant(),rede.Vrf.Trim().ToUpperInvariant());
            if(!escopos.TryGetValue(chave,out var outras))escopos[chave]=outras=[];
            if(outras.Any(x=>x.Sobrepoe(faixa)))throw new InvalidDataException("Sub-redes sobrepostas no mesmo POP e VRF.");
            outras.Add(faixa);
            if(rede.Gateway.Length>0&&!faixa.Contem(FaixaIpam.Endereco(rede.Gateway),true))throw new InvalidDataException("Gateway fora da faixa utilizável.");
            HashSet<IPAddress> ips=[];
            foreach(var reserva in rede.Reservas)
            {
                Texto(reserva.Finalidade);Texto(reserva.Endereco);
                var ip=FaixaIpam.Endereco(reserva.Endereco);
                if(!faixa.Contem(ip,true)||!ips.Add(ip)||reserva.Equipamento==Guid.Empty||
                    reserva.Equipamento is Guid id&&ativos is not null&&(!ativos.TryGetValue(id,out var d)||
                    !IPAddress.TryParse(d.Address,out var registrado)||!ip.Equals(registrado)))
                    throw new InvalidDataException("Reserva duplicada, fora da rede ou não corresponde ao IP do equipamento cadastrado.");
            }
        }
    }

    internal Task SalvarRedeIpamAsync(RedeIpam rede,CancellationToken ct)=>AlterarAsync(ct,c=>
    {
        var anterior=(c.RedesIpam??[]).SingleOrDefault(r=>r.Id==rede.Id);
        if(rede.Id!=Guid.Empty&&(anterior is null||anterior.Revisao!=rede.Revisao))throw new Netgatewaysaver.PostgreSql.ConflitoDeCadastroException();
        if(rede.Id==Guid.Empty)rede=rede with {Id=Guid.NewGuid(),Revisao=1,Reservas=[]};
        else rede=rede with {Revisao=checked(anterior!.Revisao+1),Reservas=anterior.Reservas};
        var novo=c with {RedesIpam=[..(c.RedesIpam??[]).Where(x=>x.Id!=rede.Id),rede]};
        ValidarIpam(novo,inventario());
        return novo;
    });

    internal Task ReservarIpamAsync(Guid id,long revisao,ReservaIpam reserva,bool excluir,CancellationToken ct)=>AlterarAsync(ct,c=>
    {
        var rede=(c.RedesIpam??[]).SingleOrDefault(r=>r.Id==id)??throw new InvalidDataException("Rede ausente.");
        if(rede.Revisao!=revisao)throw new Netgatewaysaver.PostgreSql.ConflitoDeCadastroException();
        var ip=FaixaIpam.Endereco(reserva.Endereco);
        var itens=rede.Reservas.Where(r=>!FaixaIpam.Endereco(r.Endereco).Equals(ip)).ToArray();
        if(!excluir)itens=[..itens,reserva with {Endereco=ip.ToString()}];
        var alterada=rede with {Reservas=itens,Revisao=checked(rede.Revisao+1)};
        var novo=c with {RedesIpam=(c.RedesIpam??[]).Select(r=>r.Id==id?alterada:r).ToArray()};
        ValidarIpam(novo,inventario());
        return novo;
    });

    internal Task ExcluirRedeIpamAsync(Guid id,long revisao,CancellationToken ct)=>AlterarAsync(ct,c=>
    {
        var rede=(c.RedesIpam??[]).SingleOrDefault(r=>r.Id==id)??throw new InvalidDataException("Rede ausente.");
        if(rede.Revisao!=revisao)throw new Netgatewaysaver.PostgreSql.ConflitoDeCadastroException();
        if(rede.Reservas.Length>0)throw new InvalidDataException("Remova as reservas primeiro.");
        return c with {RedesIpam=(c.RedesIpam??[]).Where(r=>r.Id!=id).ToArray()};
    });
}

internal static class InventarioIpam
{
    internal static object Consultar(Cadastro c,IReadOnlyList<DispositivoInventariado> ativos)
    {
        var locais=c.Pontos.Where(p=>!p.Passivo).ToDictionary(p=>p.Id,p=>p.Pop);
        return (c.RedesIpam??[]).Select(rede=>
        {
            var faixa=FaixaIpam.Analisar(rede.Cidr);
            var comprometidos=rede.Reservas.Select(r=>FaixaIpam.Endereco(r.Endereco)).ToHashSet();
            if(rede.Gateway.Length>0)comprometidos.Add(FaixaIpam.Endereco(rede.Gateway));
            var candidatos=ativos.Where(a=>string.Equals(locais.GetValueOrDefault(a.Id,a.Location).Trim(),rede.Pop.Trim(),StringComparison.OrdinalIgnoreCase)
                && IPAddress.TryParse(a.Address,out var ip)&&faixa.Contem(ip,true)).Select(a=>new {a.Id,nome=a.Name,ip=IPAddress.Parse(a.Address).ToString()}).ToArray();
            return new {rede,cidr=faixa.Cidr,primeiro=faixa.Formatar(faixa.Primeiro),ultimo=faixa.Formatar(faixa.Ultimo),
                broadcast=faixa.Bits==32&&faixa.Prefixo<=30?faixa.Formatar(faixa.Fim):null,
                total=(faixa.Ultimo-faixa.Primeiro+1).ToString(CultureInfo.InvariantCulture),
                comprometidos=comprometidos.Count,naoReservados=(faixa.Ultimo-faixa.Primeiro+1-comprometidos.Count).ToString(CultureInfo.InvariantCulture),
                candidatos,duplicados=candidatos.GroupBy(x=>x.ip).Where(g=>g.Count()>1).Select(g=>new {ip=g.Key,equipamentos=g.Select(x=>x.Id)})};
        }).ToArray();
    }
}
