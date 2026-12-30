using System.IO;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;
using Renci.SshNet;

namespace Netgatewaysaver;

internal sealed record DadoDeEngenharia(string Grupo,string Identidade,string Valor);
internal static class LeitorNetconfDeEngenharia
{
    private static readonly XNamespace Nc="urn:ietf:params:xml:ns:netconf:base:1.0",Rt="urn:ietf:params:xml:ns:yang:ietf-routing",Sr="urn:ietf:params:xml:ns:yang:ietf-segment-routing",Mpls="urn:ietf:params:xml:ns:yang:ietf-segment-routing-mpls",
        Pcep="urn:ietf:params:xml:ns:yang:ietf-pcep",Rede="urn:ietf:params:xml:ns:yang:ietf-network",Top="urn:ietf:params:xml:ns:yang:ietf-network-topology";
    private static readonly SemaphoreSlim limite=new(1,1);
    private static string Limpar(string? s)=>new string((s??"").Where(c=>!char.IsControl(c)).Take(300).ToArray());
    private static string Campo(XElement e,XNamespace ns,string nome)=>Limpar(e.Element(ns+nome)?.Value);
    private static XElement Filtro(string modelo)=>modelo switch
    {
        "SR-MPLS"=>new(Rt+"routing",new XElement(Sr+"segment-routing",new XElement(Mpls+"sr-mpls",new XElement(Mpls+"srgb"),new XElement(Mpls+"srlb"),
            new XElement(Mpls+"bindings",new XElement(Mpls+"connected-prefix-sid-map"),new XElement(Mpls+"local-prefix-sid"))))),
        "PCEP"=>new(Pcep+"pcep",new XElement(Pcep+"entity",new XElement(Pcep+"addr"),new XElement(Pcep+"role"),new XElement(Pcep+"enabled"),
            new XElement(Pcep+"peers",new XElement(Pcep+"peer",new XElement(Pcep+"addr"),new XElement(Pcep+"role"),new XElement(Pcep+"sessions",
                new XElement(Pcep+"session",new XElement(Pcep+"initiator"),new XElement(Pcep+"state"),new XElement(Pcep+"state-last-change"))))))),
        "Topologia IETF"=>new(Rede+"networks",new XElement(Rede+"network",new XElement(Rede+"network-id"),new XElement(Rede+"node",new XElement(Rede+"node-id")),
            new XElement(Top+"link",new XElement(Top+"link-id"),new XElement(Top+"source"),new XElement(Top+"destination")))),
        _=>throw new InvalidDataException("Modelo inválido.")
    };
    private static IEnumerable<DadoDeEngenharia> Decodificar(XElement dados,string modelo)
    {
        if(modelo=="SR-MPLS")
        {
            foreach(var x in dados.Descendants(Mpls+"sr-mpls"))
            {
                foreach(var item in x.Elements().Where(e=>e.Name==Mpls+"srgb"||e.Name==Mpls+"srlb").SelectMany(e=>e.Elements()))
                    yield return new(item.Name.LocalName.ToUpperInvariant(),"Bloco de labels",Campo(item,Mpls,"lower-bound")+" – "+Campo(item,Mpls,"upper-bound"));
                foreach(var item in x.Descendants().Where(e=>e.Name==Mpls+"connected-prefix-sid"||e.Name==Mpls+"local-prefix-sid"&&e.Element(Mpls+"prefix")!=null))
                    yield return new("Prefix-SID",Campo(item,Mpls,"prefix"),"SID "+Campo(item,Mpls,"start-sid")+" "+Campo(item,Mpls,"value")+" · algoritmo "+Campo(item,Mpls,"algorithm"));
            }
        }
        else if(modelo=="PCEP")
        {
            foreach(var e in dados.Descendants(Pcep+"entity"))
                yield return new("Entidade PCEP",string.Join(", ",e.Elements(Pcep+"addr").Select(x=>Limpar(x.Value))),"Papel "+Campo(e,Pcep,"role")+" · enabled "+Campo(e,Pcep,"enabled"));
            foreach(var e in dados.Descendants(Pcep+"peer"))
            {
                var addr=Campo(e,Pcep,"addr");
                yield return new("Peer PCEP",addr,"Papel "+Campo(e,Pcep,"role"));
                foreach(var s in e.Descendants(Pcep+"session"))
                    yield return new("Sessão PCEP",addr+" · "+Campo(s,Pcep,"initiator"),Campo(s,Pcep,"state")+" · última mudança "+Campo(s,Pcep,"state-last-change"));
            }
        }
        else
        {
            foreach(var rede in dados.Descendants(Rede+"network"))
            {
                string id=Campo(rede,Rede,"network-id");
                foreach(var n in rede.Elements(Rede+"node"))yield return new("Nó · "+id,Campo(n,Rede,"node-id"),"Identificador informado");
                foreach(var e in rede.Elements(Top+"link"))
                    yield return new("Enlace · "+id,Campo(e,Top,"link-id"),Campo(e.Element(Top+"source")??new XElement("ausente"),Top,"source-node")+" → "+Campo(e.Element(Top+"destination")??new XElement("ausente"),Top,"dest-node"));
            }
        }
    }
    internal static async Task<DadoDeEngenharia[]> ConsultarAsync(DispositivoInventariado d,int porta,string usuario,string senha,string chave,string modelo,CancellationToken ct)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"te:{d.Id}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,$"te:{d.Id}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"te:{d.Id}");
        Guid id=SessaoAplicacao.UsuarioAtual.Id;
        if(porta is <1 or >65535||usuario.Length is <1 or >128||senha.Length is <1 or >4096||chave.Length is <43 or >60||
            Uri.CheckHostName(d.Address.Trim()) is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))throw new InvalidDataException();
        byte[] esperada=Convert.FromBase64String(chave.Trim().Replace("SHA256:","",StringComparison.Ordinal).TrimEnd('=')+"=");
        if(esperada.Length!=32)throw new InvalidDataException();
        var filtro=Filtro(modelo);
        await limite.WaitAsync(ct);
        try
        {
            var resultado=await Task.Run(async()=>
            {
                using var cliente=new NetConfClient(d.Address.Trim(),porta,usuario,senha);
                cliente.ConnectionInfo.Timeout=TimeSpan.FromSeconds(8);cliente.OperationTimeout=TimeSpan.FromSeconds(18);cliente.AutomaticMessageIdHandling=false;
                cliente.HostKeyReceived+=(_,e)=>e.CanTrust=CryptographicOperations.FixedTimeEquals(SHA256.HashData(e.HostKey),esperada);
                await cliente.ConnectAsync(ct);
                ct.ThrowIfCancellationRequested();
                string rpc=new XElement(Nc+"rpc",new XAttribute("message-id","1"),new XElement(Nc+"get",new XElement(Nc+"filter",new XAttribute("type","subtree"),filtro))).ToString(SaveOptions.DisableFormatting);
                var resposta=cliente.SendReceiveRpc(rpc);
                if(resposta.OuterXml.Length>4_194_304)throw new InvalidDataException("Limite de resposta.");
                using var txt=new StringReader(resposta.OuterXml);
                using var leitor=XmlReader.Create(txt,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4_194_304});
                var r=XDocument.Load(leitor).Root;
                if(r?.Name!=Nc+"rpc-reply"||r.Attribute("message-id")?.Value!="1"||r.Descendants(Nc+"rpc-error").Any()||r.Element(Nc+"data") is not XElement dados)
                    throw new InvalidDataException("Modelo ou resposta indisponível.");
                var linhas=Decodificar(dados,modelo).Take(2001).ToArray();
                if(linhas.Length>2000)throw new InvalidDataException("Limite de registros.");
                return linhas;
            },ct);
            ct.ThrowIfCancellationRequested();
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,$"te:{d.Id}");
            if(SessaoAplicacao.UsuarioAtual.Id!=id)throw new UnauthorizedAccessException();
            return resultado;
        }
        finally{limite.Release();}
    }
}
