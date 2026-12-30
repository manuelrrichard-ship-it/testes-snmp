using System.Net;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Sonda;

internal sealed class ColetorHpe
{
    private const string Presenca="1.3.6.1.4.1.232.6.2.6.7.1.4",Condicao="1.3.6.1.4.1.232.6.2.6.7.1.9";
    private readonly ClienteSnmp snmp=new();

    internal static (int Presentes,int Ok,int Degradados,int Falhas) Contar(
        IReadOnlyDictionary<string,int> presenca,IReadOnlyDictionary<string,int> condicao)
    {
        if(presenca.Count is <1 or >=128||presenca.Count!=condicao.Count||!presenca.Keys.All(condicao.ContainsKey))
            throw new InvalidDataException("Tabela de ventiladores incompleta.");
        int presentes=0,ok=0,degradados=0,falhas=0;
        foreach(var p in presenca)
        {
            if(p.Value==2)continue;
            if(p.Value!=3)throw new InvalidDataException("Presença do ventilador desconhecida.");
            presentes++;
            switch(condicao[p.Key])
            {
                case 2:ok++;break;
                case 3:degradados++;break;
                case 4:falhas++;break;
                default:throw new InvalidDataException("Condição do ventilador desconhecida.");
            }
        }
        return (presentes,ok,degradados,falhas);
    }

    internal async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaHpe.Validar(m))throw new InvalidDataException("Sensor HPE inválido.");
        var d=SensoresPadronizados.Dispositivo(m,m.Campo);
        var ep=new IPEndPoint(IPAddress.Parse(m.Alvo),m.Porta??161);
        async Task<Dictionary<string,int>> Ler(string oid)
        {
            var vars=await snmp.PercorrerAsync(ep,d,oid,ct,maxItems:128);
            if(vars.Count is <1 or >=128)throw new InvalidDataException("Tabela HPE ausente ou excedeu o limite.");
            var r=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var v in vars)
            {
                if(!v.Oid.StartsWith(oid+".",StringComparison.Ordinal)||v.Value.Kind!=TipoSnmp.Integer||
                    v.Value.Signed is <1 or >4)throw new InvalidDataException("Leitura HPE inválida.");
                string i=v.Oid[(oid.Length+1)..];
                if(!SensoresPadronizados.IndiceComposto(i)||i.Split('.').Length!=2||!r.TryAdd(i,(int)v.Value.Signed))
                    throw new InvalidDataException("Índice HPE inválido.");
            }
            return r;
        }
        var presenca=await Ler(Presenca);
        var condicao=await Ler(Condicao);
        var r=Contar(presenca,condicao);
        return (m.Tipo switch
        {
            "hpe.ventiladores.presentes"=>r.Presentes,
            "hpe.ventiladores.ok"=>r.Ok,
            "hpe.ventiladores.degradados"=>r.Degradados,
            "hpe.ventiladores.falhas"=>r.Falhas,
            _=>throw new InvalidDataException()
        },"ventiladores");
    }
}
