using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Sonda;

internal sealed record OidPadronizado(string Oid,string Unidade,double Fator,bool Indexado=false,double? MinimoBruto=null,double? MaximoBruto=null,TipoSnmp? TipoEsperado=null,double? NormalBruto=null,int PartesIndice=0,bool ZeroNoIndice=false)
{
    internal bool Aceita(double bruto)=>double.IsFinite(bruto) && !(bruto<MinimoBruto || bruto>MaximoBruto);
}

internal static class SensoresPadronizados
{
    internal static readonly IReadOnlyDictionary<string,OidPadronizado> Tipos=new Dictionary<string,OidPadronizado>(StringComparer.Ordinal)
    {
        ["nutanix.cluster.capacidade"]=new("1.3.6.1.4.1.41263.504.0","bytes",1,false,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["nutanix.cluster.usado"]=new("1.3.6.1.4.1.41263.505.0","bytes",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["nutanix.cluster.iops"]=new("1.3.6.1.4.1.41263.506.0","IOPS",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["nutanix.cluster.banda"]=new("1.3.6.1.4.1.41263.508.0","kB/s",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["nutanix.pool.capacidade"]=new("1.3.6.1.4.1.41263.7.1.4","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.pool.usado"]=new("1.3.6.1.4.1.41263.7.1.5","bytes",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.pool.iops"]=new("1.3.6.1.4.1.41263.7.1.6","IOPS",1,true,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.pool.latencia"]=new("1.3.6.1.4.1.41263.7.1.7","ms",0.001,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.pool.banda"]=new("1.3.6.1.4.1.41263.7.1.8","kB/s",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.container.capacidade"]=new("1.3.6.1.4.1.41263.8.1.4","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.container.usado"]=new("1.3.6.1.4.1.41263.8.1.5","bytes",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.container.iops"]=new("1.3.6.1.4.1.41263.8.1.6","IOPS",1,true,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.container.latencia"]=new("1.3.6.1.4.1.41263.8.1.7","ms",0.001,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64,PartesIndice:1,ZeroNoIndice:true),
        ["nutanix.container.banda"]=new("1.3.6.1.4.1.41263.8.1.8","kB/s",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64,PartesIndice:1,ZeroNoIndice:true),
        ["fortigate.cpu.uso"]=new("1.3.6.1.4.1.12356.101.4.1.3.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.memoria.uso"]=new("1.3.6.1.4.1.12356.101.4.1.4.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.memoria.capacidade"]=new("1.3.6.1.4.1.12356.101.4.1.5.0","kB",1,false,MinimoBruto:1,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.disco.usado"]=new("1.3.6.1.4.1.12356.101.4.1.6.0","MB",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.disco.capacidade"]=new("1.3.6.1.4.1.12356.101.4.1.7.0","MB",1,false,MinimoBruto:1,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.sessoes.ativas"]=new("1.3.6.1.4.1.12356.101.4.1.8.0","sessões",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.lowmem.uso"]=new("1.3.6.1.4.1.12356.101.4.1.9.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.lowmem.capacidade"]=new("1.3.6.1.4.1.12356.101.4.1.10.0","kB",1,false,MinimoBruto:1,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.sessoes.taxa1m"]=new("1.3.6.1.4.1.12356.101.4.1.11.0","sessões/s",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.sessoes.taxa10m"]=new("1.3.6.1.4.1.12356.101.4.1.12.0","sessões/s",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.sessoes.taxa30m"]=new("1.3.6.1.4.1.12356.101.4.1.13.0","sessões/s",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.sessoes.taxa60m"]=new("1.3.6.1.4.1.12356.101.4.1.14.0","sessões/s",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.ipv6.sessoes"]=new("1.3.6.1.4.1.12356.101.4.1.15.0","sessões",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.ipv6.taxa1m"]=new("1.3.6.1.4.1.12356.101.4.1.16.0","sessões/s",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.ipv6.taxa10m"]=new("1.3.6.1.4.1.12356.101.4.1.17.0","sessões/s",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["fortigate.ipv6.taxa30m"]=new("1.3.6.1.4.1.12356.101.4.1.18.0","sessões/s",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Gauge),
        ["paloalto.sessoes.uso"]=new("1.3.6.1.4.1.25461.2.1.2.3.1.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Integer),
        ["paloalto.sessoes.maximo"]=new("1.3.6.1.4.1.25461.2.1.2.3.2.0","sessões",1,false,MinimoBruto:1,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["paloalto.sessoes.ativas"]=new("1.3.6.1.4.1.25461.2.1.2.3.3.0","sessões",1,false,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["paloalto.sessoes.tcp"]=new("1.3.6.1.4.1.25461.2.1.2.3.4.0","sessões",1,false,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["paloalto.sessoes.udp"]=new("1.3.6.1.4.1.25461.2.1.2.3.5.0","sessões",1,false,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["paloalto.sessoes.icmp"]=new("1.3.6.1.4.1.25461.2.1.2.3.6.0","sessões",1,false,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["paloalto.sslproxy.sessoes"]=new("1.3.6.1.4.1.25461.2.1.2.3.7.0","sessões",1,false,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["paloalto.sslproxy.uso"]=new("1.3.6.1.4.1.25461.2.1.2.3.8.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Integer),
        ["dell.idrac.global"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.2","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.chassis"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.4","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.fonte"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.9","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.tensao"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.12","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.corrente"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.15","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.ventilador"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.21","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.termico"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.24","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.memoria"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.27","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.intrusao"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.30","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.energia"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.42","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.refrigeracao"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.44","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.cpu"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.50","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.bateria"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.52","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.sd"]=new("1.3.6.1.4.1.674.10892.5.4.200.10.1.54","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.global"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.2","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.chassis"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.4","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.fonte"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.9","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.tensao"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.12","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.corrente"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.15","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.ventilador"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.21","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.termico"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.24","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.memoria"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.27","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.intrusao"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.30","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.energia"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.42","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.refrigeracao"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.44","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.cpu"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.50","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.bateria"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.52","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.omsa.sd"]=new("1.3.6.1.4.1.674.10892.1.200.10.1.54","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.saude"]=new("1.3.6.1.4.1.674.10892.5.2.1.0","estado",1,false,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3),
        ["dell.idrac.fonte.estado"]=new("1.3.6.1.4.1.674.10892.5.4.600.12.1.5","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:2,ZeroNoIndice:false),
        ["dell.idrac.tensao.estado"]=new("1.3.6.1.4.1.674.10892.5.4.600.20.1.5","estado",1,true,MinimoBruto:3,MaximoBruto:9,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:2,ZeroNoIndice:false),
        ["dell.idrac.corrente.estado"]=new("1.3.6.1.4.1.674.10892.5.4.600.30.1.5","estado",1,true,MinimoBruto:3,MaximoBruto:9,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:2,ZeroNoIndice:false),
        ["dell.idrac.ventilador.estado"]=new("1.3.6.1.4.1.674.10892.5.4.700.12.1.5","estado",1,true,MinimoBruto:3,MaximoBruto:9,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:2,ZeroNoIndice:false),
        ["dell.idrac.temperatura.estado"]=new("1.3.6.1.4.1.674.10892.5.4.700.20.1.5","estado",1,true,MinimoBruto:3,MaximoBruto:9,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:2,ZeroNoIndice:false),
        ["dell.idrac.temperatura"]=new("1.3.6.1.4.1.674.10892.5.4.700.20.1.6","°C",0.1,true,MinimoBruto:-400,MaximoBruto:1500,TipoEsperado:TipoSnmp.Integer,PartesIndice:2,ZeroNoIndice:false),
        ["dell.idrac.fonte.capacidade"]=new("1.3.6.1.4.1.674.10892.5.4.600.12.1.6","W",0.1,true,MinimoBruto:1,MaximoBruto:1000000,TipoEsperado:TipoSnmp.Integer,PartesIndice:2,ZeroNoIndice:false),
        ["dell.idrac.disco.estado"]=new("1.3.6.1.4.1.674.10892.5.5.1.20.130.4.1.4","estado",1,true,MinimoBruto:2,MaximoBruto:10,TipoEsperado:TipoSnmp.Integer,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.disco.componente"]=new("1.3.6.1.4.1.674.10892.5.5.1.20.130.4.1.24","estado",1,true,MinimoBruto:3,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:3,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.disco.smart"]=new("1.3.6.1.4.1.674.10892.5.5.1.20.130.4.1.31","estado",1,true,MinimoBruto:0,MaximoBruto:1,TipoEsperado:TipoSnmp.Integer,NormalBruto:0,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.disco.capacidade"]=new("1.3.6.1.4.1.674.10892.5.5.1.20.130.4.1.11","MB",1,true,MinimoBruto:1,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer,PartesIndice:1,ZeroNoIndice:false),
        ["dell.idrac.disco.spare"]=new("1.3.6.1.4.1.674.10892.5.5.1.20.130.4.1.22","estado",1,true,MinimoBruto:1,MaximoBruto:3,TipoEsperado:TipoSnmp.Integer,PartesIndice:1,ZeroNoIndice:false),
        ["hpe.saude"]=new("1.3.6.1.4.1.232.6.1.3.0","estado",1,false,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2),
        ["hpe.termico"]=new("1.3.6.1.4.1.232.6.2.6.1.0","estado",1,false,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2),
        ["hpe.temperatura.estado"]=new("1.3.6.1.4.1.232.6.2.6.3.0","estado",1,false,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2),
        ["hpe.ventilador.sistema"]=new("1.3.6.1.4.1.232.6.2.6.4.0","estado",1,false,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2),
        ["hpe.ventilador.cpu"]=new("1.3.6.1.4.1.232.6.2.6.5.0","estado",1,false,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2),
        ["hpe.ventilador.estado"]=new("1.3.6.1.4.1.232.6.2.6.7.1.9","estado",1,true,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.temperatura.componente.estado"]=new("1.3.6.1.4.1.232.6.2.6.8.1.6","estado",1,true,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.fonte.estado"]=new("1.3.6.1.4.1.232.6.2.9.3.1.4","estado",1,true,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.controladora.estado"]=new("1.3.6.1.4.1.232.3.2.2.1.1.6","estado",1,true,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2,PartesIndice:1,ZeroNoIndice:true),
        ["hpe.disco.condicao"]=new("1.3.6.1.4.1.232.3.2.5.1.1.37","estado",1,true,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.disco.smart"]=new("1.3.6.1.4.1.232.3.2.5.1.1.57","estado",1,true,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.volume.condicao"]=new("1.3.6.1.4.1.232.3.2.3.1.1.11","estado",1,true,MinimoBruto:2,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:2,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.disco.estado"]=new("1.3.6.1.4.1.232.3.2.5.1.1.6","estado",1,true,MinimoBruto:2,MaximoBruto:9,TipoEsperado:TipoSnmp.Integer,NormalBruto:2,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.temperatura"]=new("1.3.6.1.4.1.232.6.2.6.8.1.4","°C",1,true,MinimoBruto:-40,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.potencia"]=new("1.3.6.1.4.1.232.6.2.15.3.0","W",1,false,MinimoBruto:0,MaximoBruto:100000,TipoEsperado:TipoSnmp.Integer),
        ["hpe.fonte.tensao"]=new("1.3.6.1.4.1.232.6.2.9.3.1.6","V",1,true,MinimoBruto:1,MaximoBruto:1000,TipoEsperado:TipoSnmp.Integer,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.fonte.potencia"]=new("1.3.6.1.4.1.232.6.2.9.3.1.7","W",1,true,MinimoBruto:0,MaximoBruto:100000,TipoEsperado:TipoSnmp.Integer,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.fonte.capacidade"]=new("1.3.6.1.4.1.232.6.2.9.3.1.8","W",1,true,MinimoBruto:1,MaximoBruto:100000,TipoEsperado:TipoSnmp.Integer,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.fonte.redundancia"]=new("1.3.6.1.4.1.232.6.2.9.3.1.9","estado",1,true,MinimoBruto:2,MaximoBruto:3,TipoEsperado:TipoSnmp.Integer,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.disco.capacidade"]=new("1.3.6.1.4.1.232.3.2.5.1.1.45","bytes",1048576,true,MinimoBruto:1,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer,PartesIndice:2,ZeroNoIndice:true),
        ["hpe.volume.rebuild"]=new("1.3.6.1.4.1.232.3.2.3.1.1.12","%",1,true,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Gauge,PartesIndice:2,ZeroNoIndice:true),
        ["qnap.cpu.uso"]=new("1.3.6.1.4.1.24681.1.3.1.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Integer),
        ["qnap.memoria.total"]=new("1.3.6.1.4.1.24681.1.3.2.0","bytes",1,false,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.memoria.livre"]=new("1.3.6.1.4.1.24681.1.3.3.0","bytes",1,false,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.uptime"]=new("1.3.6.1.4.1.24681.1.3.4.0","s",0.01,false,MinimoBruto:0,TipoEsperado:TipoSnmp.TimeTicks),
        ["qnap.cpu.temperatura"]=new("1.3.6.1.4.1.24681.1.3.5.0","°C",1,false,MinimoBruto:1,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer),
        ["qnap.temperatura"]=new("1.3.6.1.4.1.24681.1.3.6.0","°C",1,false,MinimoBruto:1,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer),
        ["qnap.cpu.nucleo"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.4.3.1.3","%",1,true,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Integer),
        ["qnap.ventilador.rpm"]=new("1.3.6.1.4.1.24681.1.3.15.1.3","rpm",1,true,MinimoBruto:0,MaximoBruto:100000,TipoEsperado:TipoSnmp.Integer),
        ["qnap.ventilador.estado"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.2.2.1.4","estado",1,true,MinimoBruto:-1,MaximoBruto:0,TipoEsperado:TipoSnmp.Integer,NormalBruto:0),
        ["qnap.ventilador.modular.rpm"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.2.2.1.5","rpm",1,true,MinimoBruto:0,MaximoBruto:100000,TipoEsperado:TipoSnmp.Integer),
        ["qnap.fonte.estado"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.3.2.1.4","estado",1,true,MinimoBruto:-1,MaximoBruto:0,TipoEsperado:TipoSnmp.Integer,NormalBruto:0),
        ["qnap.fonte.rpm"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.3.2.1.5","rpm",1,true,MinimoBruto:0,MaximoBruto:100000,TipoEsperado:TipoSnmp.Integer),
        ["qnap.fonte.temperatura"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.3.2.1.6","°C",1,true,MinimoBruto:1,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer),
        ["qnap.disco.estado"]=new("1.3.6.1.4.1.24681.1.3.11.1.4","estado",1,true,MinimoBruto:-9,MaximoBruto:0,TipoEsperado:TipoSnmp.Integer,NormalBruto:0),
        ["qnap.disco.temperatura"]=new("1.3.6.1.4.1.24681.1.3.11.1.3","°C",1,true,MinimoBruto:1,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer),
        ["qnap.disco.capacidade"]=new("1.3.6.1.4.1.24681.1.3.11.1.6","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.disco.smart"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.5.2.1.5","estado",1,true,MinimoBruto:-1,MaximoBruto:2,TipoEsperado:TipoSnmp.Integer,NormalBruto:0),
        ["qnap.disco.modular.temperatura"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.5.2.1.6","°C",1,true,MinimoBruto:1,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer),
        ["qnap.disco.spare"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.5.2.1.7","estado",1,true,MinimoBruto:0,MaximoBruto:1,TipoEsperado:TipoSnmp.Integer),
        ["qnap.disco.modular.capacidade"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.5.2.1.9","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.msata.smart"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.6.2.1.5","estado",1,true,MinimoBruto:-1,MaximoBruto:2,TipoEsperado:TipoSnmp.Integer,NormalBruto:0),
        ["qnap.msata.temperatura"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.6.2.1.6","°C",1,true,MinimoBruto:1,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer),
        ["qnap.msata.capacidade"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.1.6.2.1.9","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.pool.estado"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.2.2.1.5","estado",1,true,MinimoBruto:-3,MaximoBruto:0,TipoEsperado:TipoSnmp.Integer,NormalBruto:0),
        ["qnap.volume.total"]=new("1.3.6.1.4.1.24681.1.3.17.1.4","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.volume.livre"]=new("1.3.6.1.4.1.24681.1.3.17.1.5","bytes",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.volume.modular.total"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.3.2.1.3","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.volume.modular.livre"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.3.2.1.4","bytes",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.raid.total"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.1.2.1.3","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.raid.livre"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.1.2.1.4","bytes",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.pool.total"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.2.2.1.3","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.pool.livre"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.2.2.1.4","bytes",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["qnap.volume.cache"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.3.2.1.6","estado",1,true,MinimoBruto:0,MaximoBruto:1,TipoEsperado:TipoSnmp.Integer),
        ["qnap.volume.thin"]=new("1.3.6.1.4.1.24681.1.4.1.1.1.2.3.2.1.7","estado",1,true,MinimoBruto:0,MaximoBruto:1,TipoEsperado:TipoSnmp.Integer),
        ["synology.sistema.estado"]=new("1.3.6.1.4.1.6574.1.1.0","estado",1,false,MinimoBruto:1,MaximoBruto:2,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.temperatura"]=new("1.3.6.1.4.1.6574.1.2.0","°C",1,false,MinimoBruto:1,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer),
        ["synology.energia.estado"]=new("1.3.6.1.4.1.6574.1.3.0","estado",1,false,MinimoBruto:1,MaximoBruto:2,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.ventilador.sistema"]=new("1.3.6.1.4.1.6574.1.4.1.0","estado",1,false,MinimoBruto:1,MaximoBruto:2,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.ventilador.cpu"]=new("1.3.6.1.4.1.6574.1.4.2.0","estado",1,false,MinimoBruto:1,MaximoBruto:2,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.atualizacao"]=new("1.3.6.1.4.1.6574.1.5.4.0","estado",1,false,MinimoBruto:1,MaximoBruto:5,TipoEsperado:TipoSnmp.Integer),
        ["synology.disco.estado"]=new("1.3.6.1.4.1.6574.2.1.1.5","estado",1,true,MinimoBruto:1,MaximoBruto:6,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.disco.temperatura"]=new("1.3.6.1.4.1.6574.2.1.1.6","°C",1,true,MinimoBruto:1,MaximoBruto:150,TipoEsperado:TipoSnmp.Integer),
        ["synology.disco.retry"]=new("1.3.6.1.4.1.6574.2.1.1.8","tentativas",1,true,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["synology.disco.setores"]=new("1.3.6.1.4.1.6574.2.1.1.9","setores",1,true,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["synology.disco.reidentificacao"]=new("1.3.6.1.4.1.6574.2.1.1.10","tentativas",1,true,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["synology.disco.saude"]=new("1.3.6.1.4.1.6574.2.1.1.13","estado",1,true,MinimoBruto:1,MaximoBruto:4,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.raid.estado"]=new("1.3.6.1.4.1.6574.3.1.1.3","estado",1,true,MinimoBruto:1,MaximoBruto:21,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.raid.resumo"]=new("1.3.6.1.4.1.6574.3.1.1.7","estado",1,true,MinimoBruto:1,MaximoBruto:5,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.raid.livre"]=new("1.3.6.1.4.1.6574.3.1.1.4","bytes",1,true,MinimoBruto:0,TipoEsperado:TipoSnmp.Counter64),
        ["synology.raid.total"]=new("1.3.6.1.4.1.6574.3.1.1.5","bytes",1,true,MinimoBruto:1,TipoEsperado:TipoSnmp.Counter64),
        ["synology.raid.hotspare"]=new("1.3.6.1.4.1.6574.3.1.1.6","discos",1,true,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["synology.sha.failover"]=new("1.3.6.1.4.1.6574.106.3.0","estado",1,false,MinimoBruto:1,MaximoBruto:2,TipoEsperado:TipoSnmp.Integer,NormalBruto:1),
        ["synology.sha.estado"]=new("1.3.6.1.4.1.6574.106.5.0","estado",1,false,MinimoBruto:0,MaximoBruto:2,TipoEsperado:TipoSnmp.Integer,NormalBruto:0),
        ["synology.sha.heartbeat"]=new("1.3.6.1.4.1.6574.106.6.0","estado",1,false,MinimoBruto:0,MaximoBruto:3,TipoEsperado:TipoSnmp.Integer,NormalBruto:0),
        ["synology.cpu.usuario"]=new("1.3.6.1.4.1.2021.11.9.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Integer),
        ["synology.cpu.sistema"]=new("1.3.6.1.4.1.2021.11.10.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Integer),
        ["synology.cpu.inativo"]=new("1.3.6.1.4.1.2021.11.11.0","%",1,false,MinimoBruto:0,MaximoBruto:100,TipoEsperado:TipoSnmp.Integer),
        ["synology.memoria.total"]=new("1.3.6.1.4.1.2021.4.5.0","bytes",1024,false,MinimoBruto:1,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
        ["synology.memoria.livre"]=new("1.3.6.1.4.1.2021.4.6.0","bytes",1024,false,MinimoBruto:0,MaximoBruto:2147483647,TipoEsperado:TipoSnmp.Integer),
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
    internal static bool IndiceZero(string s)=>int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out int i) && i>=0;
    internal static bool IndiceComposto(string s)=>Regex.IsMatch(s,@"\A(?:0|[1-9][0-9]{0,9})(?:\.(?:0|[1-9][0-9]{0,9})){0,16}\z") &&
        s.Split('.').All(x=>uint.TryParse(x,out _));
    internal static bool Oid(string s)=>Regex.IsMatch(s,@"\A1\.3(?:\.(?:0|[1-9][0-9]{0,9})){2,126}\z") &&
        s.Split('.').All(x=>uint.TryParse(x,out _));
    internal static bool IndicePara(string tipo,OidPadronizado t,string s)
    {
        if(t.PartesIndice>0)return IndiceComposto(s)&&s.Split('.').Length==t.PartesIndice&&
            (t.ZeroNoIndice||s.Split('.').All(p=>p!="0"));
        if(tipo.StartsWith("juniper.",StringComparison.Ordinal))return IndiceComposto(s);
        return tipo.StartsWith("synology.",StringComparison.Ordinal)?IndiceZero(s):Indice(s);
    }

    internal static bool Validar(Medicao m)
    {
        if(!IPAddress.TryParse(m.Alvo,out _) || string.IsNullOrEmpty(m.Segredo)) return false;
        var p=m.Campo.Split('|',4);
        if(p.Length==0 || !Versao(p[0]))return false;
        if(Tipos.TryGetValue(m.Tipo,out var t))
        {
            bool synology=m.Tipo.StartsWith("synology.",StringComparison.Ordinal);
            if((synology || m.Tipo.StartsWith("qnap.",StringComparison.Ordinal)||m.Tipo.StartsWith("dell.",StringComparison.Ordinal)||m.Tipo.StartsWith("hpe.",StringComparison.Ordinal)||m.Tipo.StartsWith("fortigate.",StringComparison.Ordinal)||m.Tipo.StartsWith("paloalto.",StringComparison.Ordinal)||m.Tipo.StartsWith("nutanix.",StringComparison.Ordinal)) && p[0] is not ("v2c" or "v3") || t.NormalBruto!=null && m.Fator!=1)return false;
            return t.Indexado?p.Length==2 && IndicePara(m.Tipo,t,p[1]):p.Length==1;
        }
        if(m.Tipo is "entity.sensor" or "cisco.entity.sensor" or "mikrotik.gauge" or "host.storage.percentual" or "host.storage.bytes") return p.Length==2 && Indice(p[1]);
        return m.Tipo=="snmp.texto" && p.Length==4 && Oid(p[1]) && p[2] is ("igual" or "contem" or "prefixo") &&
            p[3].Length>0;
    }

    internal static DispositivoInventariado Dispositivo(Medicao m,string v)=>v=="v3"?
        new(){SnmpVersion=3,SnmpV3UserName=m.Credencial("_USUARIO"),SnmpV3AuthenticationPassword=m.Credencial("_AUTH"),SnmpV3PrivacyPassword=m.Credencial("_PRIV")}:
        new(){SnmpVersion=v=="v1"?0:1,Community=m.Credencial()};
}
