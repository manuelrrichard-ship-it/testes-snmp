using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class CatalogoAws
{
    internal sealed record Definicao(string Namespace,string Metrica,string Estatistica,int Periodo,string Dimensoes,string Unidade);
    internal static readonly IReadOnlyDictionary<string,Definicao> Tipos=new Dictionary<string,Definicao>(StringComparer.Ordinal)
    {
        ["aws.ec2.cpu"]=new("AWS/EC2","CPUUtilization","Average",300,"InstanceId","%"),
        ["aws.ec2.creditos"]=new("AWS/EC2","CPUCreditBalance","Average",300,"InstanceId","créditos"),
        ["aws.ec2.rede.rx"]=new("AWS/EC2","NetworkIn","Sum",300,"InstanceId","bytes/5min"),
        ["aws.ec2.rede.tx"]=new("AWS/EC2","NetworkOut","Sum",300,"InstanceId","bytes/5min"),
        ["aws.ec2.disco.rx"]=new("AWS/EC2","DiskReadBytes","Sum",300,"InstanceId","bytes/5min"),
        ["aws.ec2.disco.tx"]=new("AWS/EC2","DiskWriteBytes","Sum",300,"InstanceId","bytes/5min"),
        ["aws.ec2.estado"]=new("AWS/EC2","StatusCheckFailed","Maximum",60,"InstanceId","falhas"),
        ["aws.ec2.estado.instancia"]=new("AWS/EC2","StatusCheckFailed_Instance","Maximum",60,"InstanceId","falhas"),
        ["aws.ec2.estado.sistema"]=new("AWS/EC2","StatusCheckFailed_System","Maximum",60,"InstanceId","falhas"),
        ["aws.ebs.leitura"]=new("AWS/EBS","VolumeReadBytes","Sum",60,"VolumeId","bytes/min"),
        ["aws.ebs.escrita"]=new("AWS/EBS","VolumeWriteBytes","Sum",60,"VolumeId","bytes/min"),
        ["aws.ebs.operacoes.leitura"]=new("AWS/EBS","VolumeReadOps","Sum",60,"VolumeId","ops/min"),
        ["aws.ebs.operacoes.escrita"]=new("AWS/EBS","VolumeWriteOps","Sum",60,"VolumeId","ops/min"),
        ["aws.ebs.fila"]=new("AWS/EBS","VolumeQueueLength","Average",60,"VolumeId","operações"),
        ["aws.ebs.burst"]=new("AWS/EBS","BurstBalance","Average",60,"VolumeId","%"),
        ["aws.rds.cpu"]=new("AWS/RDS","CPUUtilization","Average",60,"DBInstanceIdentifier","%"),
        ["aws.rds.conexoes"]=new("AWS/RDS","DatabaseConnections","Average",60,"DBInstanceIdentifier","conexões"),
        ["aws.rds.armazenamento"]=new("AWS/RDS","FreeStorageSpace","Minimum",60,"DBInstanceIdentifier","bytes"),
        ["aws.rds.memoria"]=new("AWS/RDS","FreeableMemory","Minimum",60,"DBInstanceIdentifier","bytes"),
        ["aws.rds.swap"]=new("AWS/RDS","SwapUsage","Average",60,"DBInstanceIdentifier","bytes"),
        ["aws.rds.fila"]=new("AWS/RDS","DiskQueueDepth","Average",60,"DBInstanceIdentifier","operações"),
        ["aws.rds.iops.leitura"]=new("AWS/RDS","ReadIOPS","Average",60,"DBInstanceIdentifier","IOPS"),
        ["aws.rds.iops.escrita"]=new("AWS/RDS","WriteIOPS","Average",60,"DBInstanceIdentifier","IOPS"),
        ["aws.rds.latencia.leitura"]=new("AWS/RDS","ReadLatency","Average",60,"DBInstanceIdentifier","s"),
        ["aws.rds.latencia.escrita"]=new("AWS/RDS","WriteLatency","Average",60,"DBInstanceIdentifier","s"),
        ["aws.rds.throughput.leitura"]=new("AWS/RDS","ReadThroughput","Average",60,"DBInstanceIdentifier","bytes/s"),
        ["aws.rds.throughput.escrita"]=new("AWS/RDS","WriteThroughput","Average",60,"DBInstanceIdentifier","bytes/s"),
        ["aws.rds.rede.rx"]=new("AWS/RDS","NetworkReceiveThroughput","Average",60,"DBInstanceIdentifier","bytes/s"),
        ["aws.rds.rede.tx"]=new("AWS/RDS","NetworkTransmitThroughput","Average",60,"DBInstanceIdentifier","bytes/s"),
        ["aws.rds.replica"]=new("AWS/RDS","ReplicaLag","Maximum",60,"DBInstanceIdentifier","s"),
        ["aws.rds.creditos"]=new("AWS/RDS","CPUCreditBalance","Average",300,"DBInstanceIdentifier","créditos"),
        ["aws.rds.binlog"]=new("AWS/RDS","BinLogDiskUsage","Average",60,"DBInstanceIdentifier","bytes"),
        ["aws.cache.cpu"]=new("AWS/ElastiCache","CPUUtilization","Average",60,"CacheClusterId|CacheNodeId","%"),
        ["aws.cache.engine.cpu"]=new("AWS/ElastiCache","EngineCPUUtilization","Average",60,"CacheClusterId|CacheNodeId","%"),
        ["aws.cache.memoria"]=new("AWS/ElastiCache","FreeableMemory","Minimum",60,"CacheClusterId|CacheNodeId","bytes"),
        ["aws.cache.conexoes"]=new("AWS/ElastiCache","CurrConnections","Average",60,"CacheClusterId|CacheNodeId","conexões"),
        ["aws.cache.evictions"]=new("AWS/ElastiCache","Evictions","Sum",60,"CacheClusterId|CacheNodeId","itens/min"),
        ["aws.elb.saudaveis"]=new("AWS/ELB","HealthyHostCount","Minimum",60,"LoadBalancerName","hosts"),
        ["aws.elb.falhos"]=new("AWS/ELB","UnHealthyHostCount","Maximum",60,"LoadBalancerName","hosts"),
        ["aws.elb.pedidos"]=new("AWS/ELB","RequestCount","Sum",60,"LoadBalancerName","pedidos/min"),
        ["aws.elb.latencia"]=new("AWS/ELB","Latency","Average",60,"LoadBalancerName","s"),
        ["aws.elb.http5xx"]=new("AWS/ELB","HTTPCode_ELB_5XX","Sum",60,"LoadBalancerName","erros/min"),
        ["aws.elb.conexoes.erros"]=new("AWS/ELB","BackendConnectionErrors","Sum",60,"LoadBalancerName","erros/min"),
        ["aws.alb.pedidos"]=new("AWS/ApplicationELB","RequestCount","Sum",60,"LoadBalancer","pedidos/min"),
        ["aws.alb.latencia.p95"]=new("AWS/ApplicationELB","TargetResponseTime","p95",60,"LoadBalancer","s"),
        ["aws.alb.http5xx"]=new("AWS/ApplicationELB","HTTPCode_ELB_5XX_Count","Sum",60,"LoadBalancer","erros/min"),
        ["aws.alb.bytes"]=new("AWS/ApplicationELB","ProcessedBytes","Sum",60,"LoadBalancer","bytes/min"),
        ["aws.alb.conexoes"]=new("AWS/ApplicationELB","ActiveConnectionCount","Sum",60,"LoadBalancer","conexões"),
        ["aws.alb.target.saudaveis"]=new("AWS/ApplicationELB","HealthyHostCount","Minimum",60,"LoadBalancer|TargetGroup","hosts"),
        ["aws.alb.target.falhos"]=new("AWS/ApplicationELB","UnHealthyHostCount","Maximum",60,"LoadBalancer|TargetGroup","hosts"),
        ["aws.alb.target.http5xx"]=new("AWS/ApplicationELB","HTTPCode_Target_5XX_Count","Sum",60,"LoadBalancer|TargetGroup","erros/min"),
        ["aws.alb.target.latencia"]=new("AWS/ApplicationELB","TargetResponseTime","Average",60,"LoadBalancer|TargetGroup","s"),
        ["aws.nlb.fluxos"]=new("AWS/NetworkELB","ActiveFlowCount","Maximum",60,"LoadBalancer","fluxos"),
        ["aws.nlb.fluxos.novos"]=new("AWS/NetworkELB","NewFlowCount","Sum",60,"LoadBalancer","fluxos/min"),
        ["aws.nlb.bytes"]=new("AWS/NetworkELB","ProcessedBytes","Sum",60,"LoadBalancer","bytes/min"),
        ["aws.nlb.reset"]=new("AWS/NetworkELB","TCP_ELB_Reset_Count","Sum",60,"LoadBalancer","resets/min"),
        ["aws.nlb.target.saudaveis"]=new("AWS/NetworkELB","HealthyHostCount","Minimum",60,"LoadBalancer|TargetGroup","hosts"),
        ["aws.nlb.target.falhos"]=new("AWS/NetworkELB","UnHealthyHostCount","Maximum",60,"LoadBalancer|TargetGroup","hosts"),
        ["aws.sqs.visiveis"]=new("AWS/SQS","ApproximateNumberOfMessagesVisible","Maximum",60,"QueueName","mensagens"),
        ["aws.sqs.inflight"]=new("AWS/SQS","ApproximateNumberOfMessagesNotVisible","Maximum",60,"QueueName","mensagens"),
        ["aws.sqs.atrasadas"]=new("AWS/SQS","ApproximateNumberOfMessagesDelayed","Maximum",60,"QueueName","mensagens"),
        ["aws.sqs.idade"]=new("AWS/SQS","ApproximateAgeOfOldestMessage","Maximum",60,"QueueName","s"),
        ["aws.sqs.enviadas"]=new("AWS/SQS","NumberOfMessagesSent","Sum",60,"QueueName","mensagens/min"),
        ["aws.sqs.recebidas"]=new("AWS/SQS","NumberOfMessagesReceived","Sum",60,"QueueName","mensagens/min"),
        ["aws.sqs.excluidas"]=new("AWS/SQS","NumberOfMessagesDeleted","Sum",60,"QueueName","mensagens/min"),
        ["aws.sns.publicadas"]=new("AWS/SNS","NumberOfMessagesPublished","Sum",60,"TopicName","mensagens/min"),
        ["aws.sns.entregues"]=new("AWS/SNS","NumberOfNotificationsDelivered","Sum",60,"TopicName","notificações/min"),
        ["aws.sns.falhas"]=new("AWS/SNS","NumberOfNotificationsFailed","Sum",60,"TopicName","notificações/min"),
        ["aws.lambda.invocacoes"]=new("AWS/Lambda","Invocations","Sum",60,"FunctionName","invocações/min"),
        ["aws.lambda.erros"]=new("AWS/Lambda","Errors","Sum",60,"FunctionName","erros/min"),
        ["aws.lambda.throttles"]=new("AWS/Lambda","Throttles","Sum",60,"FunctionName","eventos/min"),
        ["aws.lambda.duracao.p95"]=new("AWS/Lambda","Duration","p95",60,"FunctionName","ms"),
        ["aws.lambda.concorrencia"]=new("AWS/Lambda","ConcurrentExecutions","Maximum",60,"FunctionName","execuções"),
    };
    internal static bool Tipo(string tipo)=>tipo=="aws.alarm" || Tipos.ContainsKey(tipo);
    internal static bool Credencial(string nome)=>nome.Equals("NGS_CRED_AWS",StringComparison.OrdinalIgnoreCase) ||
        nome.StartsWith("NGS_CRED_AWS_",StringComparison.OrdinalIgnoreCase);
    internal static bool UsaAws(string tipo)=>tipo=="aws.cloudwatch" || Tipo(tipo);

    internal static bool Regiao(string alvo)=>Regex.IsMatch(alvo,@"\A(?:af|ap|ca|eu|il|me|mx|sa|us)-[a-z]+-[0-9]{1,2}\z") &&
        !alvo.StartsWith("us-gov",StringComparison.Ordinal);

    internal static bool Validar(Medicao m)=>Regiao(m.Alvo) && Credencial(m.Segredo) && m.Porta==null &&
        (m.Tipo=="aws.alarm" ? m.Campo.Length is >=1 and <=255 && !m.Campo.Any(char.IsControl) &&
            m.Fator==1 && m.Min==null && m.Max==null && m.Unidade is "" or "estado" : Consulta(m)!=null);

    internal static ConsultasDeNuvem.ConsultaAws? Consulta(Medicao m)
    {
        if(!Regiao(m.Alvo)||!Tipos.TryGetValue(m.Tipo,out var def)) return null;
        string[] chaves=def.Dimensoes.Split('|'), valores=m.Campo.Split('|');
        if(chaves.Length!=valores.Length) return null;
        var dimensoes=new Dictionary<string,string>(StringComparer.Ordinal);
        for(int i=0;i<chaves.Length;i++)
        {
            string regex=chaves[i] switch
            {
                "InstanceId"=>@"\Ai-(?:[0-9a-f]{8}|[0-9a-f]{17})\z",
                "VolumeId"=>@"\Avol-(?:[0-9a-f]{8}|[0-9a-f]{17})\z",
                "CacheNodeId"=>@"\A[0-9]{4}\z",
                "LoadBalancer"=>m.Tipo.StartsWith("aws.alb",StringComparison.Ordinal)?
                    @"\Aapp/[A-Za-z0-9-]{1,32}/[0-9a-f]{16}\z":@"\Anet/[A-Za-z0-9-]{1,32}/[0-9a-f]{16}\z",
                "TargetGroup"=>@"\Atargetgroup/[A-Za-z0-9-]{1,32}/[0-9a-f]{16}\z",
                "QueueName" or "TopicName"=>@"\A[A-Za-z0-9_-]{1,128}(?:\.fifo)?\z",
                _=>@"\A[A-Za-z0-9][A-Za-z0-9_-]{0,127}\z"
            };
            if(valores[i].Length>128 || !Regex.IsMatch(valores[i],regex)) return null;
            dimensoes.Add(chaves[i],valores[i]);
        }
        return new(def.Namespace,def.Metrica,def.Estatistica,def.Periodo,dimensoes);
    }
}
