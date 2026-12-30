using System.Globalization;
using System.Net;
using System.Text;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Sonda;

internal sealed class ColetorQnap
{
    private readonly ClienteSnmp snmp=new();

    internal static double CompararEstado(ValorSnmp v,string esperado)
    {
        if(v.Kind!=TipoSnmp.OctetString||v.Bytes is not {Length:>0 and <=255} texto||
            texto.Any(x=>x is <32 or >126)||string.IsNullOrWhiteSpace(Encoding.ASCII.GetString(texto)))
            throw new InvalidDataException("Estado textual QNAP indisponível.");
        return Encoding.ASCII.GetString(texto).Trim().Equals(esperado,StringComparison.OrdinalIgnoreCase)?1:0;
    }

    internal async Task<(double Valor,string Unidade)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaQnap.Validar(m))throw new InvalidDataException("Consulta QNAP inválida.");
        string[] p=m.Campo.Split('|');
        string indice=p.Length>1?"."+int.Parse(p[1],CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture):"";
        var ep=new IPEndPoint(IPAddress.Parse(m.Alvo),m.Porta??161);
        var d=SensoresPadronizados.Dispositivo(m,p[0]);
        if(ConsultaQnap.Estado(m.Tipo))
        {
            string oid=m.Tipo switch
            {
                "qnap.volume.estado"=>"1.3.6.1.4.1.24681.1.3.17.1.6"+indice,
                "qnap.volume.modular.estado"=>"1.3.6.1.4.1.24681.1.4.1.1.1.2.3.2.1.5"+indice,
                "qnap.raid.estado"=>"1.3.6.1.4.1.24681.1.4.1.1.1.2.1.2.1.5"+indice,
                _=>throw new InvalidDataException()
            };
            var v=await snmp.ConsultarAsync(ep,d,[oid],ct,timeoutMs:3000);
            var estado=v.SingleOrDefault(x=>x.Oid==oid)?.Value??throw new InvalidDataException("Estado QNAP ausente.");
            return (CompararEstado(estado,p[2]),"estado");
        }
        string tipo=m.Tipo[..m.Tipo.LastIndexOf('.')];
        var total=SensoresPadronizados.Tipos[tipo+".total"].Oid+indice;
        var livre=SensoresPadronizados.Tipos[tipo+".livre"].Oid+indice;
        var vars=await snmp.ConsultarAsync(ep,d,[total,livre],ct,timeoutMs:3000);
        ulong Ler(string oid)
        {
            var v=vars.SingleOrDefault(x=>x.Oid==oid)?.Value;
            return v is {Kind:TipoSnmp.Counter64}?v.Unsigned:throw new InvalidDataException("Capacidade QNAP indisponível.");
        }
        ulong t=Ler(total),f=Ler(livre);
        return m.Tipo.EndsWith(".usado",StringComparison.Ordinal)?(ColetorSynology.Usado(t,f),"bytes"):
            (ColetorSynology.Ocupacao(t,f),"%");
    }
}
