using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class CatalogoNuvem
{
    internal sealed record AzureDef(string Namespace,string TipoRecurso,string Filho,string Metrica,string Agregacao,string Unidade,int Minutos,bool Entidade=false,string? Dimensao=null)
    {
        internal string? Filtro=>Entidade?"EntityName":Dimensao;
    }
    internal sealed record GoogleDef(string Recurso,string Metrica,string Unidade,double Fator,bool Reduzir,bool Estado);
    internal static readonly IReadOnlyDictionary<string,AzureDef> Azure=new Dictionary<string,AzureDef>(StringComparer.Ordinal)
    {
        ["azure.appgw.saudaveis"]=new("Microsoft.Network","applicationGateways","","HealthyHostCount","Average","hosts",1,Dimensao:"BackendSettingsPool"),
        ["azure.appgw.falhos"]=new("Microsoft.Network","applicationGateways","","UnhealthyHostCount","Average","hosts",1,Dimensao:"BackendSettingsPool"),
        ["azure.appgw.pedidos"]=new("Microsoft.Network","applicationGateways","","TotalRequests","Total","pedidos/min",1,Dimensao:"BackendSettingsPool"),
        ["azure.appgw.erros"]=new("Microsoft.Network","applicationGateways","","FailedRequests","Total","falhas/min",1,Dimensao:"BackendSettingsPool"),
        ["azure.appgw.throughput"]=new("Microsoft.Network","applicationGateways","","Throughput","Average","bytes/s",1),
        ["azure.appgw.cpu"]=new("Microsoft.Network","applicationGateways","","CpuUtilization","Average","%",1),
        ["azure.appgw.conexoes"]=new("Microsoft.Network","applicationGateways","","NewConnectionsPerSecond","Average","conexões/s",1),
        ["azure.appgw.compute"]=new("Microsoft.Network","applicationGateways","","ComputeUnits","Average","unidades",1),
        ["azure.appgw.http"]=new("Microsoft.Network","applicationGateways","","ResponseStatus","Total","respostas/min",1,Dimensao:"HttpStatusGroup"),
        ["azure.appgw.waf"]=new("Microsoft.Network","applicationGateways","","MatchedCount","Total","eventos/min",1,Dimensao:"RuleId"),
        ["azure.lb.vip"]=new("Microsoft.Network","loadBalancers","","VipAvailability","Average","%",1,Dimensao:"FrontendIPAddress"),
        ["azure.lb.dip"]=new("Microsoft.Network","loadBalancers","","DipAvailability","Average","%",1,Dimensao:"BackendIPAddress"),
        ["azure.lb.bytes"]=new("Microsoft.Network","loadBalancers","","ByteCount","Total","bytes/min",1,Dimensao:"FrontendIPAddress"),
        ["azure.lb.pacotes"]=new("Microsoft.Network","loadBalancers","","PacketCount","Total","pacotes/min",1,Dimensao:"FrontendIPAddress"),
        ["azure.lb.syn"]=new("Microsoft.Network","loadBalancers","","SYNCount","Total","pacotes/min",1,Dimensao:"FrontendIPAddress"),
        ["azure.lb.snat.conexoes"]=new("Microsoft.Network","loadBalancers","","SnatConnectionCount","Total","conexões/min",1,Dimensao:"BackendIPAddress"),
        ["azure.lb.snat.portas"]=new("Microsoft.Network","loadBalancers","","AllocatedSnatPorts","Average","portas",1,Dimensao:"BackendIPAddress"),
        ["azure.lb.snat.uso"]=new("Microsoft.Network","loadBalancers","","UsedSnatPorts","Average","portas",1,Dimensao:"BackendIPAddress"),
        ["azure.servicebus.ativas"]=new("Microsoft.ServiceBus","namespaces","","ActiveMessages","Average","mensagens",1,Entidade:true),
        ["azure.servicebus.deadletter"]=new("Microsoft.ServiceBus","namespaces","","DeadletteredMessages","Average","mensagens",1,Entidade:true),
        ["azure.servicebus.agendadas"]=new("Microsoft.ServiceBus","namespaces","","ScheduledMessages","Average","mensagens",1,Entidade:true),
        ["azure.servicebus.total"]=new("Microsoft.ServiceBus","namespaces","","Messages","Average","mensagens",1,Entidade:true),
        ["azure.servicebus.tamanho"]=new("Microsoft.ServiceBus","namespaces","","Size","Average","bytes",1,Entidade:true),
        ["azure.servicebus.entrada"]=new("Microsoft.ServiceBus","namespaces","","IncomingMessages","Total","mensagens/min",1,Entidade:true),
        ["azure.servicebus.saida"]=new("Microsoft.ServiceBus","namespaces","","OutgoingMessages","Total","mensagens/min",1,Entidade:true),
        ["azure.servicebus.bytes.rx"]=new("Microsoft.ServiceBus","namespaces","","IncomingBytes","Total","bytes/min",1,Entidade:true),
        ["azure.servicebus.bytes.tx"]=new("Microsoft.ServiceBus","namespaces","","OutgoingBytes","Total","bytes/min",1,Entidade:true),
        ["azure.servicebus.pedidos"]=new("Microsoft.ServiceBus","namespaces","","IncomingRequests","Total","pedidos/min",1,Entidade:true),
        ["azure.servicebus.erros.servidor"]=new("Microsoft.ServiceBus","namespaces","","ServerErrors","Total","erros/min",1,Entidade:true),
        ["azure.servicebus.erros.usuario"]=new("Microsoft.ServiceBus","namespaces","","UserErrors","Total","erros/min",1,Entidade:true),
        ["azure.servicebus.throttles"]=new("Microsoft.ServiceBus","namespaces","","ThrottledRequests","Total","pedidos/min",1,Entidade:true),
        ["azure.servicebus.latencia"]=new("Microsoft.ServiceBus","namespaces","","ServerSendLatency","Average","ms",1,Entidade:true),
        ["azure.servicebus.cpu"]=new("Microsoft.ServiceBus","namespaces","","NamespaceCpuUsage","Average","%",1),
        ["azure.servicebus.memoria"]=new("Microsoft.ServiceBus","namespaces","","NamespaceMemoryUsage","Average","%",1),
        ["azure.servicebus.concluidas"]=new("Microsoft.ServiceBus","namespaces","","CompleteMessage","Total","mensagens/min",1,Entidade:true),
        ["azure.servicebus.abandonadas"]=new("Microsoft.ServiceBus","namespaces","","AbandonMessage","Total","mensagens/min",1,Entidade:true),
        ["azure.keyvault.disponibilidade"]=new("Microsoft.KeyVault","vaults","","Availability","Average","%",1),
        ["azure.keyvault.saturacao"]=new("Microsoft.KeyVault","vaults","","SaturationShoebox","Average","%",1),
        ["azure.keyvault.latencia"]=new("Microsoft.KeyVault","vaults","","ServiceApiLatency","Average","ms",1),
        ["azure.keyvault.chamadas"]=new("Microsoft.KeyVault","vaults","","ServiceApiHit","Count","chamadas/min",1),
        ["azure.keyvault.resultados"]=new("Microsoft.KeyVault","vaults","","ServiceApiResult","Count","resultados/min",1),
        ["azure.vm.cpu"]=new("Microsoft.Compute","virtualMachines","","Percentage CPU","Average","%",1),
        ["azure.vm.creditos"]=new("Microsoft.Compute","virtualMachines","","CPU Credits Remaining","Average","créditos",1),
        ["azure.vm.creditos.usados"]=new("Microsoft.Compute","virtualMachines","","CPU Credits Consumed","Average","créditos",1),
        ["azure.vm.memoria"]=new("Microsoft.Compute","virtualMachines","","Available Memory Bytes","Average","bytes",1),
        ["azure.vm.memoria.percentual"]=new("Microsoft.Compute","virtualMachines","","Available Memory Percentage","Average","%",1),
        ["azure.vm.rede.rx"]=new("Microsoft.Compute","virtualMachines","","Network In Total","Total","bytes/min",1),
        ["azure.vm.rede.tx"]=new("Microsoft.Compute","virtualMachines","","Network Out Total","Total","bytes/min",1),
        ["azure.vm.disco.rx"]=new("Microsoft.Compute","virtualMachines","","Disk Read Bytes","Total","bytes/min",1),
        ["azure.vm.disco.tx"]=new("Microsoft.Compute","virtualMachines","","Disk Write Bytes","Total","bytes/min",1),
        ["azure.vm.disco.latencia"]=new("Microsoft.Compute","virtualMachines","","OS Disk Latency","Average","ms",1),
        ["azure.vm.disco.iops.rx"]=new("Microsoft.Compute","virtualMachines","","Disk Read Operations/Sec","Average","IOPS",1),
        ["azure.vm.disco.iops.tx"]=new("Microsoft.Compute","virtualMachines","","Disk Write Operations/Sec","Average","IOPS",1),
        ["azure.storage.disponibilidade"]=new("Microsoft.Storage","storageAccounts","","Availability","Average","%",1),
        ["azure.storage.transacoes"]=new("Microsoft.Storage","storageAccounts","","Transactions","Total","pedidos/min",1),
        ["azure.storage.ingresso"]=new("Microsoft.Storage","storageAccounts","","Ingress","Total","bytes/min",1),
        ["azure.storage.egresso"]=new("Microsoft.Storage","storageAccounts","","Egress","Total","bytes/min",1),
        ["azure.storage.latencia"]=new("Microsoft.Storage","storageAccounts","","SuccessE2ELatency","Average","ms",1),
        ["azure.storage.latencia.servidor"]=new("Microsoft.Storage","storageAccounts","","SuccessServerLatency","Average","ms",1),
        ["azure.storage.capacidade"]=new("Microsoft.Storage","storageAccounts","","UsedCapacity","Average","bytes",60),
        ["azure.sql.cpu"]=new("Microsoft.Sql","servers","databases","cpu_percent","Average","%",1),
        ["azure.sql.data.io"]=new("Microsoft.Sql","servers","databases","physical_data_read_percent","Average","%",1),
        ["azure.sql.log.io"]=new("Microsoft.Sql","servers","databases","log_write_percent","Average","%",1),
        ["azure.sql.storage"]=new("Microsoft.Sql","servers","databases","storage_percent","Average","%",1),
        ["azure.sql.sessoes"]=new("Microsoft.Sql","servers","databases","sessions_percent","Average","%",1),
        ["azure.sql.sessoes.total"]=new("Microsoft.Sql","servers","databases","sessions_count","Average","sessões",1),
        ["azure.sql.workers"]=new("Microsoft.Sql","servers","databases","workers_percent","Average","%",1),
        ["azure.sql.deadlocks"]=new("Microsoft.Sql","servers","databases","deadlock","Total","eventos/min",1),
        ["azure.sql.conexoes.falhas"]=new("Microsoft.Sql","servers","databases","connection_failed","Total","falhas/min",1),
        ["azure.sql.conexoes.ok"]=new("Microsoft.Sql","servers","databases","connection_successful","Total","conexões/min",1),
        ["azure.sql.dtu"]=new("Microsoft.Sql","servers","databases","dtu_consumption_percent","Average","%",1),
        ["azure.sql.pool.cpu"]=new("Microsoft.Sql","servers","elasticPools","cpu_percent","Average","%",1),
        ["azure.sql.pool.data.io"]=new("Microsoft.Sql","servers","elasticPools","physical_data_read_percent","Average","%",1),
        ["azure.sql.pool.log.io"]=new("Microsoft.Sql","servers","elasticPools","log_write_percent","Average","%",1),
        ["azure.sql.pool.storage"]=new("Microsoft.Sql","servers","elasticPools","storage_used","Average","bytes",1),
        ["azure.sql.pool.storage.limite"]=new("Microsoft.Sql","servers","elasticPools","storage_limit","Average","bytes",1),
        ["azure.sql.pool.sessoes"]=new("Microsoft.Sql","servers","elasticPools","sessions_percent","Average","%",1),
        ["azure.sql.pool.sessoes.total"]=new("Microsoft.Sql","servers","elasticPools","sessions_count","Average","sessões",1),
        ["azure.sql.pool.workers"]=new("Microsoft.Sql","servers","elasticPools","workers_percent","Average","%",1),
        ["azure.sql.pool.dtu"]=new("Microsoft.Sql","servers","elasticPools","dtu_consumption_percent","Average","%",1),
        ["azure.web.pedidos"]=new("Microsoft.Web","sites","","Requests","Total","pedidos/min",1),
        ["azure.web.http5xx"]=new("Microsoft.Web","sites","","Http5xx","Total","erros/min",1),
        ["azure.web.cpu"]=new("Microsoft.Web","sites","","CpuTime","Total","s/min",1),
        ["azure.web.memoria"]=new("Microsoft.Web","sites","","AverageMemoryWorkingSet","Average","bytes",1),
        ["azure.web.rede.rx"]=new("Microsoft.Web","sites","","BytesReceived","Total","bytes/min",1),
        ["azure.web.rede.tx"]=new("Microsoft.Web","sites","","BytesSent","Total","bytes/min",1),
        ["azure.web.funcoes"]=new("Microsoft.Web","sites","","FunctionExecutionCount","Total","execuções/min",1),
    };
    internal static readonly IReadOnlyDictionary<string,GoogleDef> Google=new Dictionary<string,GoogleDef>(StringComparer.Ordinal)
    {
        ["gcp.compute.cpu"]=new("gce_instance","compute.googleapis.com/instance/cpu/utilization","%",100,false,false),
        ["gcp.compute.vcpu"]=new("gce_instance","compute.googleapis.com/instance/cpu/reserved_cores","vCPU",1,false,false),
        ["gcp.compute.rede.rx"]=new("gce_instance","compute.googleapis.com/instance/network/received_bytes_count","bytes/min",1,true,false),
        ["gcp.compute.rede.tx"]=new("gce_instance","compute.googleapis.com/instance/network/sent_bytes_count","bytes/min",1,true,false),
        ["gcp.sql.cpu"]=new("cloudsql_database","cloudsql.googleapis.com/database/cpu/utilization","%",100,false,false),
        ["gcp.sql.memoria"]=new("cloudsql_database","cloudsql.googleapis.com/database/memory/utilization","%",100,false,false),
        ["gcp.sql.memoria.bytes"]=new("cloudsql_database","cloudsql.googleapis.com/database/memory/total_usage","bytes",1,false,false),
        ["gcp.sql.disco"]=new("cloudsql_database","cloudsql.googleapis.com/database/disk/utilization","%",100,false,false),
        ["gcp.sql.disco.bytes"]=new("cloudsql_database","cloudsql.googleapis.com/database/disk/bytes_used","bytes",1,false,false),
        ["gcp.sql.disco.limite"]=new("cloudsql_database","cloudsql.googleapis.com/database/disk/quota","bytes",1,false,false),
        ["gcp.sql.conexoes"]=new("cloudsql_database","cloudsql.googleapis.com/database/network/connections","conexões",1,false,false),
        ["gcp.sql.rede.rx"]=new("cloudsql_database","cloudsql.googleapis.com/database/network/received_bytes_count","bytes/min",1,false,false),
        ["gcp.sql.rede.tx"]=new("cloudsql_database","cloudsql.googleapis.com/database/network/sent_bytes_count","bytes/min",1,false,false),
        ["gcp.sql.disco.iops.rx"]=new("cloudsql_database","cloudsql.googleapis.com/database/disk/read_ops_count","ops/min",1,false,false),
        ["gcp.sql.disco.iops.tx"]=new("cloudsql_database","cloudsql.googleapis.com/database/disk/write_ops_count","ops/min",1,false,false),
        ["gcp.sql.estado"]=new("cloudsql_database","cloudsql.googleapis.com/database/instance_state","estado",1,false,true),
    };

    internal static bool TipoAzure(string tipo)=>tipo=="azure.vm.estado" || Azure.ContainsKey(tipo);
    internal static bool TipoGoogle(string tipo)=>Google.ContainsKey(tipo);
    internal static bool Tipo(string tipo)=>TipoAzure(tipo)||TipoGoogle(tipo);
    internal static bool CredAzure(string nome)=>nome=="NGS_CRED_AZUREAPP" || nome.StartsWith("NGS_CRED_AZUREAPP_",StringComparison.Ordinal);
    internal static bool CredGoogle(string nome)=>nome=="NGS_CRED_GCPSVC" || nome.StartsWith("NGS_CRED_GCPSVC_",StringComparison.Ordinal);
    internal static bool CompatibilidadeCredencial(string tipo,string nome)=>
        (!CredAzure(nome) || TipoAzure(tipo) || tipo=="azure.oauth") &&
        (!CredGoogle(nome) || TipoGoogle(tipo) || tipo=="google.oauth") &&
        (!TipoAzure(tipo) || CredAzure(nome)) && (!TipoGoogle(tipo) || CredGoogle(nome));

    internal static bool Estado(string tipo)=>tipo=="azure.vm.estado" || Google.TryGetValue(tipo,out var def) && def.Estado;
    internal static bool Validar(Medicao m)=>m.Porta==null && m.Segredo.Length>0 && CompatibilidadeCredencial(m.Tipo,m.Segredo) &&
        (!Estado(m.Tipo) || m.Fator==1 && m.Min==null && m.Max==null && m.Unidade is "" or "estado") &&
        (TipoAzure(m.Tipo)?RecursoAzure(m):FiltroGoogle(m)!=null);

    internal static bool RecursoAzure(Medicao m)
    {
        AzureDef def;
        if(m.Tipo=="azure.vm.estado")def=new("Microsoft.Compute","virtualMachines","","","","estado",1);
        else if(Azure.TryGetValue(m.Tipo,out var encontrada))def=encontrada;
        else return false;
        if(m.Campo!=""&&(def.Filtro==null||!Regex.IsMatch(m.Campo,def.Entidade?@"\A[A-Za-z0-9_.-]{1,128}\z":@"\A[A-Za-z0-9_.:~-]{1,128}\z")))return false;
        if(!ConsultasDeNuvem.Azure(m.Alvo,"Teste|Average"))return false;
        string[] p=m.Alvo.Split('/');
        return p.Length==(def.Filho==""?9:11) &&
            p[6].Equals(def.Namespace,StringComparison.OrdinalIgnoreCase) &&
            p[7].Equals(def.TipoRecurso,StringComparison.OrdinalIgnoreCase) &&
            (def.Filho=="" || p[9].Equals(def.Filho,StringComparison.OrdinalIgnoreCase));
    }

    internal static string? FiltroGoogle(Medicao m)
    {
        if(!Google.TryGetValue(m.Tipo,out var def))return null;
        string filtro="metric.type = \""+def.Metrica+"\" AND resource.type = \""+def.Recurso+"\"";
        if(!Regex.IsMatch(m.Alvo,@"\A[a-z][a-z0-9-]{4,28}[a-z0-9]\z") || !ConsultasDeNuvem.Google(m.Alvo,filtro))return null;
        filtro+=" AND resource.labels.project_id = \""+m.Alvo+"\"";
        if(def.Recurso=="gce_instance")
        {
            if(!Regex.IsMatch(m.Campo,@"\A[0-9]{1,20}\z"))return null;
            filtro+=" AND resource.labels.instance_id = \""+m.Campo+"\"";
        }
        else
        {
            if(!Regex.IsMatch(m.Campo,@"\A[a-z][a-z0-9-]{4,28}[a-z0-9]:[a-z][a-z0-9-]{0,97}\z") ||
                !m.Campo.StartsWith(m.Alvo+":",StringComparison.Ordinal))return null;
            filtro+=" AND resource.labels.database_id = \""+m.Campo+"\"";
        }
        if(def.Estado)filtro+=" AND metric.labels.state = \"RUNNING\"";
        return filtro;
    }
}
