using System.Globalization;
using System.Net;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Sonda;

internal sealed class ColetorSlaCisco
{
    private readonly ClienteSnmp snmp=new();
    private const string Base="1.3.6.1.4.1.9.9.42.1.";
    private const string Uptime="1.3.6.1.2.1.1.3.0";

    internal static double EmMs(double valor,uint precisao)=>precisao switch
    {
        1=>valor,2=>valor/1000d,_=>throw new InvalidDataException("Precisão IP SLA desconhecida.")
    };

    internal static double Idade(uint uptime,uint marca)
    {
        if(marca==0)throw new InvalidDataException("Operação ainda sem marca temporal.");
        return unchecked(uptime-marca)/100d;
    }
    internal static double Media(uint superior,uint inferior,uint amostras)
    {
        if(amostras==0)throw new InvalidDataException("Sem RTT medido.");
        return (((ulong)superior<<32)|inferior)/(double)amostras;
    }

    internal static double InterpretarMos(uint valor)=>valor switch
    {
        1=>1,
        >=100 and <=500=>valor/100d,
        _=>throw new InvalidDataException("MOS não calculado ou incompatível.")
    };

    internal async Task<(double Valor,string Unidade)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaSlaCisco.Validar(m))throw new InvalidDataException("Configuração IP SLA inválida.");
        string[] p=m.Campo.Split('|');
        string indice=int.Parse(p[1],CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        string Col(string tabela,int coluna)=>Base+tabela+"."+coluna.ToString(CultureInfo.InvariantCulture)+"."+indice;
        string Adm(int c)=>Col("2.1.1",c);
        string Oper(int c)=>Col("2.9.1",c);
        string Ult(int c)=>Col("2.10.1",c);
        string Jit(int c)=>Col("5.2.1",c);
        string precisao=Col("2.2.1",37);
        bool oper=m.Tipo=="ipsla.operacao",idade=m.Tipo=="ipsla.idade",frescor=m.Tipo=="ipsla.frescor";
        bool direta=m.Tipo=="ipsla.rtt",media=m.Tipo=="ipsla.rtt.media";
        bool ow=m.Tipo.StartsWith("ipsla.ow.",StringComparison.Ordinal);
        int coluna=m.Tipo switch
        {
            "ipsla.rtt.min"=>4,"ipsla.rtt.max"=>5,"ipsla.rtt.amostras"=>1,
            "ipsla.jitter"=>46,"ipsla.jitter.sd"=>47,"ipsla.jitter.ds"=>48,
            "ipsla.perda.sd"=>26,"ipsla.perda.ds"=>27,"ipsla.perda.indefinida"=>29,
            "ipsla.foraordem"=>28,"ipsla.atrasados"=>30,"ipsla.mos"=>42,"ipsla.icpif"=>43,"ipsla.ntp"=>51,
            "ipsla.ow.sd"=>49,"ipsla.ow.sd.min"=>35,"ipsla.ow.sd.max"=>36,
            "ipsla.ow.ds"=>50,"ipsla.ow.ds.min"=>39,"ipsla.ow.ds.max"=>40,_=>0
        };
        bool jitter=m.Tipo is "ipsla.jitter" or "ipsla.jitter.sd" or "ipsla.jitter.ds";
        bool rtt=m.Tipo is "ipsla.rtt.min" or "ipsla.rtt.max" or "ipsla.rtt.media";
        bool temporal=direta||rtt||jitter||ow;
        List<string> oids=[Adm(4),Oper(10)];
        if(!oper)
        {
            oids.AddRange([Uptime,Ult(5),Adm(6),Adm(7)]);
            if(!idade&&!frescor)oids.Add(Jit(31));
            if(temporal)oids.Add(precisao);
            if(rtt||jitter||direta)oids.Add(Jit(1));
            if(m.Tipo=="ipsla.icpif")oids.Add(Jit(42));
            if(direta)oids.AddRange([Ult(1),Ult(2)]);
            if(media)oids.AddRange([Jit(2),Jit(53)]);
            if(ow)oids.AddRange([Jit(41),Jit(51)]);
            if(coluna!=0)oids.Add(Jit(coluna));
        }
        var resposta=await snmp.ConsultarAsync(new IPEndPoint(IPAddress.Parse(m.Alvo),m.Porta??161),
            SensoresPadronizados.Dispositivo(m,p[0]),oids.Distinct(StringComparer.Ordinal),ct,timeoutMs:3000);
        var valores=resposta.ToDictionary(x=>x.Oid,x=>x.Value,StringComparer.Ordinal);
        uint Numero(string oid)
        {
            if(!valores.TryGetValue(oid,out var v))throw new InvalidDataException("OID IP SLA ausente.");
            return v.Kind switch
            {
                TipoSnmp.Integer when v.Signed is >=0 and <=uint.MaxValue=>(uint)v.Signed,
                TipoSnmp.Gauge or TipoSnmp.Counter32 or TipoSnmp.TimeTicks when v.Unsigned<=uint.MaxValue=>(uint)v.Unsigned,
                _=>throw new InvalidDataException("Valor IP SLA ausente ou incompatível.")
            };
        }

        if(Numero(Adm(4))!=9)throw new InvalidDataException("Índice não é uma operação UDP jitter.");
        uint estado=Numero(Oper(10));
        if(estado is <1 or >7)throw new InvalidDataException("Estado operacional desconhecido.");
        if(oper)return (estado,"estado");
        uint marca=Numero(Ult(5));
        uint ligado=Numero(Uptime);
        uint frequencia=Numero(Adm(6)),timeout=Numero(Adm(7));
        if(frequencia==0||timeout==0)throw new InvalidDataException("Frequência ou timeout inválido.");
        bool recente=marca!=0 && estado==6 && Idade(ligado,marca)<=Math.Min(86400d,2d*frequencia+timeout/1000d);
        if(frescor)return (recente?1:0,"estado");
        if(idade)return (Idade(ligado,marca),"s");
        if(!recente)throw new InvalidDataException("IP SLA inativo ou resultado antigo.");
        uint sentido=Numero(Jit(31));
        if(m.Tipo=="ipsla.estado")return (sentido,"estado");
        if(sentido is not (1 or 3))throw new InvalidDataException("Última operação IP SLA sem conclusão válida.");
        if(m.Tipo=="ipsla.rtt.amostras")return (Numero(Jit(1)),"amostras");
        if(rtt||jitter||direta)
        {
            uint n=Numero(Jit(1));
            if(n<(jitter?2U:1U))throw new InvalidDataException("Quantidade insuficiente de amostras.");
        }
        if(ow&&(Numero(Jit(51))!=1||Numero(Jit(41))==0))
            throw new InvalidDataException("Latência unidirecional exige NTP sincronizado e amostras válidas.");
        if(m.Tipo=="ipsla.ntp")return (Numero(Jit(51)),"estado");
        if(direta)
        {
            if(Numero(Ult(2)) is not (1 or 3))throw new InvalidDataException("RTT sem conclusão válida.");
            return (EmMs(Numero(Ult(1)),Numero(precisao)),"ms");
        }
        if(media)return (EmMs(Media(Numero(Jit(53)),Numero(Jit(2)),Numero(Jit(1))),Numero(precisao)),"ms");
        if(coluna==0)throw new InvalidDataException("Canal IP SLA desconhecido.");
        uint valor=Numero(Jit(coluna));
        if(m.Tipo=="ipsla.mos")return (InterpretarMos(valor),"MOS");
        if(m.Tipo=="ipsla.icpif")
        {
            _=InterpretarMos(Numero(Jit(42)));
            if(valor>int.MaxValue)throw new InvalidDataException("ICPIF fora da faixa da MIB.");
            return (valor,"ICPIF");
        }
        return temporal?(EmMs(valor,Numero(precisao)),"ms"):(valor,"pacotes");
    }
}
