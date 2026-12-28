using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Sonda;

internal sealed record OidPadronizado(string Oid,string Unidade,double Fator,bool Indexado=false,double? MinimoBruto=null,double? MaximoBruto=null)
{
    internal bool Aceita(double bruto)=>double.IsFinite(bruto) && !(bruto<MinimoBruto || bruto>MaximoBruto);
}

internal static class SensoresPadronizados
{
    internal static readonly IReadOnlyDictionary<string,OidPadronizado> Tipos=new Dictionary<string,OidPadronizado>(StringComparer.Ordinal)
    {
        ["mikrotik.tensao"]=new("1.3.6.1.4.1.14988.1.1.3.8.0","V",0.1,MinimoBruto:0,MaximoBruto:10000),
        ["mikrotik.temperatura"]=new("1.3.6.1.4.1.14988.1.1.3.10.0","°C",0.1,MinimoBruto:-1000,MaximoBruto:2000),
        ["mikrotik.cpu.temperatura"]=new("1.3.6.1.4.1.14988.1.1.3.6.0","°C",0.1,MinimoBruto:-1000,MaximoBruto:2000),
        ["mikrotik.placa.temperatura"]=new("1.3.6.1.4.1.14988.1.1.3.7.0","°C",0.1,MinimoBruto:-1000,MaximoBruto:2000),
        ["mikrotik.fan1"]=new("1.3.6.1.4.1.14988.1.1.3.17.0","rpm",1,MinimoBruto:0,MaximoBruto:100000),
        ["mikrotik.fan2"]=new("1.3.6.1.4.1.14988.1.1.3.18.0","rpm",1,MinimoBruto:0,MaximoBruto:100000),
        ["apc.bateria.carga"]=new("1.3.6.1.4.1.318.1.1.1.2.2.1.0","%",1,MinimoBruto:0,MaximoBruto:100),
        ["apc.bateria.temperatura"]=new("1.3.6.1.4.1.318.1.1.1.2.2.2.0","°C",1,MinimoBruto:0,MaximoBruto:180),
        ["apc.bateria.autonomia"]=new("1.3.6.1.4.1.318.1.1.1.2.2.3.0","min",1d/6000,MinimoBruto:0,MaximoBruto:4294967294),
        ["apc.bateria.substituicao"]=new("1.3.6.1.4.1.318.1.1.1.2.2.4.0","estado",1,MinimoBruto:1,MaximoBruto:2),
        ["apc.entrada.tensao"]=new("1.3.6.1.4.1.318.1.1.1.3.2.1.0","V CA",1,MinimoBruto:0,MaximoBruto:1000),
        ["apc.saida.carga"]=new("1.3.6.1.4.1.318.1.1.1.4.2.3.0","%",1,MinimoBruto:0,MaximoBruto:300),
        ["eaton.bateria.autonomia"]=new("1.3.6.1.4.1.534.1.2.1.0","s",1,MinimoBruto:0,MaximoBruto:2147483646),
        ["eaton.bateria.tensao"]=new("1.3.6.1.4.1.534.1.2.2.0","V",1,MinimoBruto:0,MaximoBruto:10000),
        ["eaton.bateria.corrente"]=new("1.3.6.1.4.1.534.1.2.3.0","A",1,MinimoBruto:-100000,MaximoBruto:100000),
        ["eaton.bateria.carga"]=new("1.3.6.1.4.1.534.1.2.4.0","%",1,MinimoBruto:0,MaximoBruto:100),
        ["eaton.saida.carga"]=new("1.3.6.1.4.1.534.1.4.1.0","%",1,MinimoBruto:0,MaximoBruto:300),
        ["eaton.entrada.frequencia"]=new("1.3.6.1.4.1.534.1.3.1.0","Hz",0.1,MinimoBruto:0,MaximoBruto:2000),
        ["ups.bateria.estado"]=new("1.3.6.1.2.1.33.1.2.1.0","estado",1),
        ["ups.bateria.segundos"]=new("1.3.6.1.2.1.33.1.2.2.0","s",1),
        ["ups.autonomia"]=new("1.3.6.1.2.1.33.1.2.3.0","min",1),
        ["ups.bateria.carga"]=new("1.3.6.1.2.1.33.1.2.4.0","%",1),
        ["ups.bateria.tensao"]=new("1.3.6.1.2.1.33.1.2.5.0","V",0.1),
        ["ups.bateria.corrente"]=new("1.3.6.1.2.1.33.1.2.6.0","A",0.1),
        ["ups.bateria.temperatura"]=new("1.3.6.1.2.1.33.1.2.7.0","°C",1),
        ["ups.entrada.frequencia"]=new("1.3.6.1.2.1.33.1.3.3.1.2","Hz",0.1,true),
        ["ups.entrada.tensao"]=new("1.3.6.1.2.1.33.1.3.3.1.3","V",1,true),
        ["ups.entrada.corrente"]=new("1.3.6.1.2.1.33.1.3.3.1.4","A",0.1,true),
        ["ups.entrada.potencia"]=new("1.3.6.1.2.1.33.1.3.3.1.5","W",1,true),
        ["ups.saida.fonte"]=new("1.3.6.1.2.1.33.1.4.1.0","estado",1),
        ["ups.saida.frequencia"]=new("1.3.6.1.2.1.33.1.4.2.0","Hz",0.1),
        ["ups.saida.tensao"]=new("1.3.6.1.2.1.33.1.4.4.1.2","V",1,true),
        ["ups.saida.corrente"]=new("1.3.6.1.2.1.33.1.4.4.1.3","A",0.1,true),
        ["ups.saida.potencia"]=new("1.3.6.1.2.1.33.1.4.4.1.4","W",1,true),
        ["ups.saida.carga"]=new("1.3.6.1.2.1.33.1.4.4.1.5","%",1,true),
        ["ups.alarmes"]=new("1.3.6.1.2.1.33.1.6.1.0","alarmes",1),
        ["host.cpu.snmp"]=new("1.3.6.1.2.1.25.3.3.1.2","%",1,true),
        ["cisco.cpu.5min"]=new("1.3.6.1.4.1.9.9.109.1.1.1.1.8","%",1,true),
        ["huawei.cpu"]=new("1.3.6.1.4.1.2011.5.25.31.1.1.1.1.5","%",1,true),
        ["huawei.memoria"]=new("1.3.6.1.4.1.2011.5.25.31.1.1.1.1.7","%",1,true),
        ["juniper.cpu"]=new("1.3.6.1.4.1.2636.3.1.13.1.8","%",1,true),
        ["juniper.temperatura"]=new("1.3.6.1.4.1.2636.3.1.13.1.7","°C",1,true),
        ["juniper.buffer"]=new("1.3.6.1.4.1.2636.3.1.13.1.11","%",1,true),
        ["gutor.bateria.carga"]=new("1.3.6.1.4.1.318.1.1.1.2.2.1.0","%",1),
        ["gutor.bateria.tensao"]=new("1.3.6.1.4.1.318.1.1.1.2.2.8.0","V",1),
        ["gutor.bateria.corrente"]=new("1.3.6.1.4.1.318.1.1.1.2.2.9.0","A",1),
        ["gutor.retificador.estado"]=new("1.3.6.1.4.1.318.1.1.29.3.1.0","estado",1),
        ["gutor.retificador.corrente"]=new("1.3.6.1.4.1.318.1.1.29.3.3.0","A",1),
        ["gutor.entrada.tensao"]=new("1.3.6.1.4.1.318.1.1.29.2.1.1.2","V",1,true)
    };

    internal static bool Versao(string s)=>s is "v1" or "v2c" or "v3";
    internal static bool Indice(string s)=>int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out int i) && i>0;
    internal static bool IndiceComposto(string s)=>Regex.IsMatch(s,@"\A(?:0|[1-9][0-9]{0,9})(?:\.(?:0|[1-9][0-9]{0,9})){0,16}\z") &&
        s.Split('.').All(x=>uint.TryParse(x,out _));
    internal static bool Oid(string s)=>Regex.IsMatch(s,@"\A1\.3(?:\.(?:0|[1-9][0-9]{0,9})){2,126}\z") &&
        s.Split('.').All(x=>uint.TryParse(x,out _));
    internal static bool Validar(Medicao m)
    {
        if(!IPAddress.TryParse(m.Alvo,out _) || string.IsNullOrEmpty(m.Segredo)) return false;
        var p=m.Campo.Split('|',4);
        if(p.Length==0 || !Versao(p[0]))return false;
        if(Tipos.TryGetValue(m.Tipo,out var t)) return t.Indexado?p.Length==2 && (m.Tipo.StartsWith("juniper.",StringComparison.Ordinal)?IndiceComposto(p[1]):Indice(p[1])):p.Length==1;
        if(m.Tipo is "entity.sensor" or "cisco.entity.sensor" or "mikrotik.gauge" or "host.storage.percentual" or "host.storage.bytes") return p.Length==2 && Indice(p[1]);
        return m.Tipo=="snmp.texto" && p.Length==4 && Oid(p[1]) && p[2] is ("igual" or "contem" or "prefixo") &&
            p[3].Length>0;
    }

    internal static DispositivoInventariado Dispositivo(Medicao m,string v)=>v=="v3"?
        new(){SnmpVersion=3,SnmpV3UserName=m.Credencial("_USUARIO"),SnmpV3AuthenticationPassword=m.Credencial("_AUTH"),SnmpV3PrivacyPassword=m.Credencial("_PRIV")}:
        new(){SnmpVersion=v=="v1"?0:1,Community=m.Credencial()};
}
