using System.Globalization;
using System.Net;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Sonda;

internal static class ColetorPadronizado
{
    internal static async Task<(double,string)> MedirAsync(AgrupadorSnmp snmp,Medicao m,CancellationToken ct)
    {
        if(!SensoresPadronizados.Validar(m)) throw new InvalidDataException();
        var p=m.Campo.Split('|',4);
        var d=SensoresPadronizados.Dispositivo(m,p[0]);
        var alvo=new IPEndPoint(IPAddress.Parse(m.Alvo),m.Porta??161);
        async Task<ValorSnmp> Ler(string oid)=>await snmp.ConsultarAsync(alvo,d,oid,ct)??throw new InvalidDataException();
        async Task<double> Numero(string oid)
        {
            var v=await Ler(oid);
            return Converter(v);
        }
        static double Converter(ValorSnmp v)
        {
            return v.Kind switch
            {
                TipoSnmp.Integer=>v.Signed,
                TipoSnmp.Gauge or TipoSnmp.Counter32 or TipoSnmp.Counter64 or TipoSnmp.TimeTicks=>v.Unsigned,
                _=>throw new InvalidDataException("Valor SNMP não numérico.")
            };
        }
        if(SensoresPadronizados.Tipos.TryGetValue(m.Tipo,out var t))
        {
            string oid=t.Oid+(t.Indexado?"."+(t.PartesIndice>0||m.Tipo.StartsWith("juniper.",StringComparison.Ordinal)?p[1]:int.Parse(p[1],CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)):"");
            var valor=await Ler(oid);
            if(t.TipoEsperado is TipoSnmp previsto && valor.Kind!=previsto)
                throw new InvalidDataException("Tipo SNMP não corresponde à MIB.");
            double bruto=Converter(valor);
            if(!t.Aceita(bruto))throw new InvalidDataException("Valor fora da faixa de leitura admitida.");
            return (bruto*t.Fator,t.Unidade);
        }
        if(m.Tipo=="snmp.texto")
        {
            var v=await Ler(p[1]);
            if(v.Kind is not (TipoSnmp.OctetString or TipoSnmp.ObjectId or TipoSnmp.IpAddress)) throw new InvalidDataException();
            var texto=v.ComoTexto();
            if(texto.Length>8192) throw new InvalidDataException();
            bool corresponde=p[2] switch
            {
                "igual"=>texto.Equals(p[3],StringComparison.Ordinal),
                "contem"=>texto.Contains(p[3],StringComparison.Ordinal),
                "prefixo"=>texto.StartsWith(p[3],StringComparison.Ordinal),
                _=>false
            };
            return (corresponde?1:0,"estado");
        }
        string idx=int.Parse(p[1],CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        if(m.Tipo.StartsWith("host.storage.",StringComparison.Ordinal))
        {
            string Base(int coluna)=>$"1.3.6.1.2.1.25.2.3.1.{coluna}.{idx}";
            var dados=await Task.WhenAll(Numero(Base(4)),Numero(Base(5)),Numero(Base(6)));
            if(dados[0]<=0 || dados[1]<=0 || dados[2]<0) throw new InvalidDataException();
            return m.Tipo=="host.storage.percentual"?(dados[2]/dados[1]*100,"%"):(dados[2]*dados[0],"bytes");
        }
        if(m.Tipo=="mikrotik.gauge")
        {
            string Gauge(int coluna)=>$"1.3.6.1.4.1.14988.1.1.3.100.1.{coluna}.{idx}";
            var g=await Task.WhenAll(Numero(Gauge(3)),Numero(Gauge(4)));
            if(g[0]!=Math.Truncate(g[0]) || g[1]!=Math.Truncate(g[1]))throw new InvalidDataException();
            return g[1] switch
            {
                1 when g[0] is >=-100 and <=200 =>(g[0],"°C"),
                2 when g[0] is >=0 and <=100000 =>(g[0],"rpm"),
                3 when g[0] is >=0 and <=10000 =>(g[0]/10,"V"),
                4 when Math.Abs(g[0])<=1000000 =>(g[0]/10,"A"),
                5 when g[0] is >=0 and <=10000000 =>(g[0]/10,"W"),
                6 when g[0] is 0 or 1 =>(g[0],"estado"),
                _=>throw new InvalidDataException("Unidade ou valor Gauge não suportado.")
            };
        }
        bool cisco=m.Tipo=="cisco.entity.sensor";
        string Ent(int coluna)=>(cisco?"1.3.6.1.4.1.9.9.91.1.1.1.1.":"1.3.6.1.2.1.99.1.1.1.")+coluna+"."+idx;
        var e=await Task.WhenAll(Enumerable.Range(1,5).Select(i=>Numero(Ent(i))));
        return InterpretarSensorFisico(e,cisco);
    }

    internal static (double Valor,string Unidade) InterpretarSensorFisico(double[] e,bool cisco)
    {
        if(e.Length!=5 || e.Any(x=>!double.IsFinite(x)||x!=Math.Truncate(x)) || e[4]!=1 ||
            e[1] is <1 or >17 || e[2] is <-8 or >9 || Math.Abs(e[3])>=1000000000 ||
            !(e[0] is >=3 and <=12 || cisco && e[0] is (14 or 15)))throw new InvalidDataException("Sensor físico indisponível ou tipo não suportado.");
        var unidade=(int)e[0] switch
        {
            3=>"V CA",4=>"V CC",5=>"A",6=>"W",7=>"Hz",8=>"°C",9=>"% UR",10=>"rpm",11=>"m³/min",12=>"estado",
            14=>"dBm",15=>"dB",_=>throw new InvalidDataException()
        };
        if(e[0]==12)
        {
            if(e[3] is not (1 or 2))throw new InvalidDataException();
            return (e[3]==1?1:0,unidade);
        }
        if(e[0] is 14 or 15 && e[1]!=9)throw new InvalidDataException("Escala logarítmica não suportada.");
        double valor=e[3]*Math.Pow(10,(e[1]-9)*3-Math.Max(0,e[2]));
        if(!double.IsFinite(valor) || e[0]==9 && (valor<0||valor>100))throw new InvalidDataException();
        return (valor,unidade);
    }
}
