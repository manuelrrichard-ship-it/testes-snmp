using System.Net;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

internal sealed record NoIntegrado(Guid Id,string Nome,string Tipo,string Pop,string? Endereco,bool Passivo);
internal sealed record EvidenciaVizinho(Guid Local,string Protocolo,string PortaLocal,string Remoto,string PortaRemota,string? Endereco,Guid[] Candidatos,DateTime Instante);
internal sealed record EnlaceIntegrado(Enlace Enlace,Guid[] Suportes,Guid[] CanaisOpticos,string Evidencia);

internal static class TopologiaIntegrada
{
    internal static object Consultar(Cadastro c,IReadOnlyList<DispositivoInventariado> equipamentos,
        IReadOnlyDictionary<Guid,EstadoDoDispositivo> leituras,Guid centro,DateTime agora)
    {
        var pontos=c.Pontos.ToDictionary(p=>p.Id);
        var nos=equipamentos.Select(d=>new NoIntegrado(d.Id,pontos.GetValueOrDefault(d.Id)?.Nome??d.Name,
            pontos.GetValueOrDefault(d.Id)?.Tipo??d.Type,pontos.GetValueOrDefault(d.Id)?.Pop??d.Location,d.Address,false))
            .Concat(c.Pontos.Where(p=>p.Passivo).Select(p=>new NoIntegrado(p.Id,p.Nome,p.Tipo,p.Pop,null,true)))
            .ToDictionary(n=>n.Id);
        if(!nos.ContainsKey(centro))throw new InvalidDataException("Escolha um ponto da topologia.");
        HashSet<Guid> incluidos=[centro];
        bool limitado=false;
        for(int nivel=0;nivel<2;nivel++)
        {
            var fronteira=c.Enlaces.Where(e=>incluidos.Contains(e.A)||incluidos.Contains(e.B))
                .SelectMany(e=>new[]{e.A,e.B}).Where(nos.ContainsKey).Distinct().Order().ToArray();
            foreach(var id in fronteira)
                if(incluidos.Count<60)incluidos.Add(id);else if(!incluidos.Contains(id))limitado=true;
        }
        var porId=c.Enlaces.ToDictionary(x=>x.Id);
        var exibidos=c.Enlaces.Where(e=>incluidos.Contains(e.A)&&incluidos.Contains(e.B)).OrderBy(e=>e.Id).Take(250).ToArray();
        if(exibidos.Length==250)limitado=true;
        var canais=(c.CanaisOpticos??[]).ToArray();
        var links=exibidos.Select(e=>
        {
            List<Guid> cadeia=[];
            Guid? suporte=e.Engenharia?.Suporte;
            while(suporte is Guid id&&cadeia.Count<16&&id!=e.Id&&!cadeia.Contains(id)&&porId.TryGetValue(id,out var pai))
            {
                cadeia.Add(id);suporte=pai.Engenharia?.Suporte;
            }
            var vinculados=canais.Where(x=>(x.Alvo==e.A||x.Alvo==e.B)&&!string.IsNullOrWhiteSpace(e.Circuito)&&
                string.Equals(e.Circuito,x.Circuito,StringComparison.OrdinalIgnoreCase)).Select(x=>x.Id).ToArray();
            return new EnlaceIntegrado(e,cadeia.ToArray(),vinculados,"Enlace cadastrado; suporte e circuito são vínculos administrativos.");
        }).ToArray();
        List<EvidenciaVizinho> vizinhos=[];
        foreach(var d in equipamentos.Where(x=>incluidos.Contains(x.Id)))
        {
            if(!d.SnmpEnabled||!leituras.TryGetValue(d.Id,out var s)||!s.Reachable||agora-s.At>TimeSpan.FromSeconds(Math.Max(90,d.PollSeconds*3)))continue;
            foreach(var v in (s.Neighbors??[]).Take(64))
            {
                IPAddress? ipRemoto=IPAddress.TryParse(v.RemoteIp,out var ip)?ip:null;
                var candidatos=nos.Values.Where(n=>n.Id!=d.Id&&!n.Passivo&&
                    (ipRemoto!=null&&IPAddress.TryParse(n.Endereco,out var nIp)&&nIp.Equals(ipRemoto)||
                    !string.IsNullOrWhiteSpace(v.RemoteName)&&string.Equals(v.RemoteName,n.Nome,StringComparison.OrdinalIgnoreCase)))
                    .Select(n=>n.Id).Take(16).ToArray();
                vizinhos.Add(new(d.Id,v.Protocol,v.LocalPort,v.RemoteName,v.RemotePort,v.RemoteIp,candidatos,s.At));
            }
            if(vizinhos.Count>=512){limitado=true;break;}
        }
        var suportes=links.SelectMany(x=>x.Suportes).Distinct().Where(porId.ContainsKey).Select(x=>porId[x]).ToArray();
        var relevantes=links.SelectMany(x=>x.CanaisOpticos).ToHashSet();
        var idsSuporte=suportes.SelectMany(x=>new[]{x.A,x.B}).ToHashSet();
        return new { centro,limite=limitado,nos=nos.Values.Where(n=>incluidos.Contains(n.Id)),
            nosSuporte=nos.Values.Where(n=>idsSuporte.Contains(n.Id)),enlaces=links,suportes,
            canais=canais.Where(x=>relevantes.Contains(x.Id)).Select(x=>new{x.Id,x.Alvo,x.Nome,x.PortaLinha,x.FrequenciaMHz,x.Circuito}),
            vizinhos=vizinhos.Take(512),instante=agora };
    }
}
