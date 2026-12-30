using System.Globalization;
using System.Net;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Sonda;

internal sealed class ColetorSynology
{
    private readonly ClienteSnmp snmp=new();
    internal static ulong Usado(ulong total,ulong livre)
    {
        if(total==0||livre>total)throw new InvalidDataException("Capacidade inconsistente.");
        return total-livre;
    }
    internal static double Ocupacao(ulong total,ulong livre)=>100d*(Usado(total,livre)/(double)total);
    internal async Task<(double Valor,string Unidade)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaSynology.Validar(m))throw new InvalidDataException("Configuração Synology inválida.");
        var p=m.Campo.Split('|');
        string indice=p.Length==2?int.Parse(p[1],CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture):"";
        const string prefixo="1.3.6.1.4.1.";
        string[] oids=m.Tipo switch
        {
            "synology.raid.ocupacao" or "synology.raid.usado"=>[prefixo+"6574.3.1.1.5."+indice,prefixo+"6574.3.1.1.4."+indice],
            "synology.memoria.ocupacao"=>[prefixo+"2021.4.5.0",prefixo+"2021.4.6.0"],
            "synology.cpu.uso"=>[prefixo+"2021.11.11.0"],
            "synology.sha.latencia"=>[prefixo+"6574.106.6.0",prefixo+"6574.106.8.0"],
            "synology.sha.trafego"=>[prefixo+"6574.106.6.0",prefixo+"6574.106.7.0"],
            _=>throw new InvalidDataException()
        };
        var vars=await snmp.ConsultarAsync(new IPEndPoint(IPAddress.Parse(m.Alvo),m.Porta??161),
            SensoresPadronizados.Dispositivo(m,p[0]),oids,ct,timeoutMs:3000);
        ValorSnmp Ler(int i)=>vars.SingleOrDefault(v=>v.Oid==oids[i])?.Value??throw new InvalidDataException("OID Synology ausente.");
        ulong Capacidade(int i)
        {
            var v=Ler(i);
            return v.Kind==TipoSnmp.Counter64?v.Unsigned:throw new InvalidDataException("Capacidade Counter64 não disponível.");
        }
        ulong Inteiro(int i)
        {
            var v=Ler(i);
            return v.Kind==TipoSnmp.Integer&&v.Signed is >=0 and <=int.MaxValue?(ulong)v.Signed:
                throw new InvalidDataException("Valor inteiro inválido.");
        }
        if(m.Tipo=="synology.raid.usado")return (Usado(Capacidade(0),Capacidade(1)),"bytes");
        if(m.Tipo=="synology.raid.ocupacao")return (Ocupacao(Capacidade(0),Capacidade(1)),"%");
        if(m.Tipo=="synology.memoria.ocupacao")return (Ocupacao(Inteiro(0),Inteiro(1)),"%");
        if(m.Tipo=="synology.cpu.uso")
        {
            ulong ociosa=Inteiro(0);
            if(ociosa>100)throw new InvalidDataException("CPU fora da faixa.");
            return (100-ociosa,"%");
        }
        if(Inteiro(0)!=0)throw new InvalidDataException("Heartbeat não está saudável.");
        return m.Tipo=="synology.sha.latencia"?(Inteiro(1)/1000d,"ms"):(Inteiro(1),"kB/s");
    }
}
