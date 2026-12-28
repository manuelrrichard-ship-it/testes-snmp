'use strict';
function abrirPlano() {
  const tipos = {
    "mikrotik.tensao":["MikroTik · Tensão de alimentação", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "mikrotik.temperatura":["MikroTik · Temperatura geral", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "mikrotik.cpu.temperatura":["MikroTik · Temperatura CPU", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "mikrotik.placa.temperatura":["MikroTik · Temperatura da placa", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "mikrotik.fan1":["MikroTik · Ventilador 1", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "mikrotik.fan2":["MikroTik · Ventilador 2", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "apc.bateria.carga":["APC · Carga da bateria", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "apc.bateria.temperatura":["APC · Temperatura interna UPS", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "apc.bateria.autonomia":["APC · Autonomia restante", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "apc.bateria.substituicao":["APC · Indicador de troca da bateria (1/2)", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "apc.entrada.tensao":["APC · Tensão de entrada", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "apc.saida.carga":["APC · Carga da saída", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "eaton.bateria.autonomia":["Eaton · Autonomia restante", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "eaton.bateria.tensao":["Eaton · Tensão da bateria", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "eaton.bateria.corrente":["Eaton · Corrente da bateria", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "eaton.bateria.carga":["Eaton · Carga da bateria", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "eaton.saida.carga":["Eaton · Carga da saída", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "eaton.entrada.frequencia":["Eaton · Frequência da entrada", "IP", 161, "v3/v2c/v1", "NGS_CRED_SNMP"],
    "cisco.entity.sensor":["Cisco · Sensor físico (dBm/dB/temperatura/etc.)", "IP", 161, "v3/v2c/v1|índice Entity", "NGS_CRED_SNMP"],
    "mikrotik.gauge":["MikroTik · Sensor de saúde por índice", "IP", 161, "v3/v2c/v1|índice GaugeTable", "NGS_CRED_SNMP"],
    "rtcp.perda":["RTCP · Perda do último intervalo RR", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.perdidos":["RTCP · Perdidos acumulados RR (signed)", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.jitter":["RTCP · Jitter reportado RR", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.dlsr":["RTCP · Tempo desde último SR (não RTT)", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.perda":["RTCP · XR · Perda desde início", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.descarte":["RTCP · XR · Descarte no receptor", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.rajada":["RTCP · XR · Duração média da rajada", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.intervalo":["RTCP · XR · Duração média do intervalo", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.rtt":["RTCP · XR · RTT reportado", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.atrasoterminal":["RTCP · XR · Atraso terminal reportado", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.r":["RTCP · XR · R factor", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.moslq":["RTCP · XR · MOS-LQ informado", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.moscq":["RTCP · XR · MOS-CQ informado", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.buffer":["RTCP · XR · Buffer nominal", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "rtcp.xr.buffermax":["RTCP · XR · Buffer máximo", "IP privado do emissor RTCP", 5005, "SSRC emissor|SSRC fluxo|Clock Hz"],
    "email.transacao":["E-mail · SMTP STARTTLS e entrega IMAPS", "Servidor SMTP", 587, "Servidor IMAPS", "NGS_CRED_EMAIL"],
    "rtp.pacotes":["RTP · Pacotes recebidos", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "rtp.perda":["RTP · Perda por sequência", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "rtp.jitter":["RTP · Jitter RFC 3550", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "rtp.duplicados":["RTP · Pacotes duplicados", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "rtp.mos":["RTP · MOS estimado G.711", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "cisco.cpu.5min":["Cisco · CPU média 5 min", "IP", 161, "v3/v2c/v1|índice MIB", "NGS_CRED_SNMP"],
    "huawei.cpu":["Huawei · CPU por entidade", "IP", 161, "v3/v2c/v1|índice MIB", "NGS_CRED_SNMP"],
    "huawei.memoria":["Huawei · memória por entidade", "IP", 161, "v3/v2c/v1|índice MIB", "NGS_CRED_SNMP"],
    "juniper.cpu":["Juniper · CPU por componente", "IP", 161, "v3/v2c/v1|índice MIB", "NGS_CRED_SNMP"],
    "juniper.temperatura":["Juniper · temperatura por componente", "IP", 161, "v3/v2c/v1|índice MIB", "NGS_CRED_SNMP"],
    "juniper.buffer":["Juniper · buffer por componente", "IP", 161, "v3/v2c/v1|índice MIB", "NGS_CRED_SNMP"],
    "gutor.bateria.carga":["Gutor · carga calculada da bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "gutor.bateria.tensao":["Gutor · tensão DC de bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "gutor.bateria.corrente":["Gutor · corrente de bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "gutor.retificador.estado":["Gutor · modo do retificador", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "gutor.retificador.corrente":["Gutor · corrente DC dos módulos", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "gutor.entrada.tensao":["Gutor · tensão AC por fase", "IP", 161, "v3/v2c/v1|índice MIB", "NGS_CRED_SNMP"],
    "modbus.leitura":["CLP / Modbus TCP · leitura personalizada", "IP privado", 502, "Unidade|Função 1/2/3/4|Endereço 0-based|Formato|Ordem"],
    "ups.bateria.estado":["UPS · Estado da bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.bateria.segundos":["UPS · Tempo em bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.autonomia":["UPS · Autonomia restante", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.bateria.carga":["UPS · Carga da bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.bateria.tensao":["UPS · Tensão da bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.bateria.corrente":["UPS · Corrente da bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.bateria.temperatura":["UPS · Temperatura da bateria", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.entrada.frequencia":["UPS · Frequência de entrada", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "ups.entrada.tensao":["UPS · Tensão de entrada", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "ups.entrada.corrente":["UPS · Corrente de entrada", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "ups.entrada.potencia":["UPS · Potência de entrada", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "ups.saida.fonte":["UPS · Fonte da saída", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.saida.frequencia":["UPS · Frequência de saída", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "ups.saida.tensao":["UPS · Tensão de saída", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "ups.saida.corrente":["UPS · Corrente de saída", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "ups.saida.potencia":["UPS · Potência de saída", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "ups.saida.carga":["UPS · Carga da saída", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "ups.alarmes":["UPS · Alarmes ativos", "IP", 161, "v3, v2c ou v1", "NGS_CRED_SNMP"],
    "host.cpu.snmp":["CPU SNMP por índice", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "host.storage.percentual":["Armazenamento SNMP · utilização", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "host.storage.bytes":["Armazenamento SNMP · bytes utilizados", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "entity.sensor":["Sensor físico ENTITY-SENSOR · escala automática", "IP", 161, "v3/v2c/v1|índice", "NGS_CRED_SNMP"],
    "snmp.texto":["SNMP · comparação de texto personalizada", "IP", 161, "v3/v2c/v1|OID|igual/contem/prefixo|texto", "NGS_CRED_SNMP"],
    "azure.oauth":["Azure Monitor · OAuth2", "ID do recurso ARM", null, "Métrica|Average/Minimum/Maximum/Total/Count", "NGS_CRED_AZURE"],
    "google.oauth":["Google Cloud Monitoring · OAuth2", "ID do projeto", null, "Filtro metric.type = \"...\" e recurso", "NGS_CRED_GCP"],
    "aws.cloudwatch":["AWS CloudWatch · GetMetricData (CLI v2)", "Região AWS", null, "Namespace|Métrica|Estatística|Segundos|Dimensão=valor;...", "NGS_CRED_AWS"],
    "snmp.v1":["SNMPv1 · OID numérico","IP",161,"OID completo","NGS_CRED_SNMPV1"],
    "snmp.v2c":["SNMPv2c · OID numérico","IP",161,"OID completo","NGS_CRED_SNMPV2"],
    "redfish.saude":["Redfish · estado de integridade", "URL HTTPS Recurso Redfish", null, null, "NGS_CRED_REDFISH"],
    "redfish.energia":["Redfish · estado de energia", "URL HTTPS ComputerSystem", null, null, "NGS_CRED_REDFISH"],
    "redfish.memoria":["Redfish · memória instalada", "URL HTTPS ComputerSystem", null, null, "NGS_CRED_REDFISH"],
    "redfish.cpu":["Redfish · processadores", "URL HTTPS ComputerSystem", null, null, "NGS_CRED_REDFISH"],
    "redfish.sensor":["Redfish · leitura de sensor", "URL HTTPS Sensor", null, null, "NGS_CRED_REDFISH"],
    "redfish.disco.capacidade":["Redfish · capacidade de disco", "URL HTTPS Drive", null, null, "NGS_CRED_REDFISH"],
    "redfish.disco.falha":["Redfish · previsão de falha de disco", "URL HTTPS Drive", null, null, "NGS_CRED_REDFISH"],
    "redfish.disco.vida":["Redfish · vida restante de disco", "URL HTTPS Drive", null, null, "NGS_CRED_REDFISH"],
    "proxmox.no.cpu":["Proxmox · CPU do nó", "URL HTTPS /api2/json/.../nodes/NODE/status", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.no.memoria":["Proxmox · memória do nó", "URL HTTPS /api2/json/.../nodes/NODE/status", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.no.swap":["Proxmox · swap do nó", "URL HTTPS /api2/json/.../nodes/NODE/status", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.no.raiz":["Proxmox · disco raiz do nó", "URL HTTPS /api2/json/.../nodes/NODE/status", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.no.uptime":["Proxmox · tempo ligado do nó", "URL HTTPS /api2/json/.../nodes/NODE/status", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.vm.cpu":["Proxmox · CPU VM ou CT", "URL HTTPS /api2/json/.../status/current", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.vm.estado":["Proxmox · estado VM ou CT", "URL HTTPS /api2/json/.../status/current", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.vm.memoria":["Proxmox · memória VM ou CT", "URL HTTPS /api2/json/.../status/current", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.vm.uptime":["Proxmox · tempo ligado VM ou CT", "URL HTTPS /api2/json/.../status/current", null, null, "NGS_CRED_PROXMOX"],
    "proxmox.storage":["Proxmox · ocupação do storage", "URL HTTPS /api2/json/.../storage/STORAGE/status", null, null, "NGS_CRED_PROXMOX"],
    "imaps.login":["IMAPS · tempo de login", "Nome no certificado", 993, "Usuário", "NGS_CRED_EMAIL"],
    "imaps.mensagens":["IMAPS · mensagens na INBOX", "Nome no certificado", 993, "Usuário", "NGS_CRED_EMAIL"],
    "imaps.naolidas":["IMAPS · mensagens não lidas", "Nome no certificado", 993, "Usuário", "NGS_CRED_EMAIL"],
    "pop3s.login":["POP3S · tempo de login", "Nome no certificado", 995, "Usuário", "NGS_CRED_EMAIL"],
    "pop3s.mensagens":["POP3S · mensagens na caixa", "Nome no certificado", 995, "Usuário", "NGS_CRED_EMAIL"],
    "pop3s.bytes":["POP3S · tamanho da caixa", "Nome no certificado", 995, "Usuário", "NGS_CRED_EMAIL"],
    "redis.tls":["Redis · PING TLS", "Nome no certificado", 6380, "Usuário ACL opcional", ""],
    "redis.chaves":["Redis · chaves no banco padrão", "Nome no certificado", 6380, "Usuário ACL opcional", ""],
    "ldaps.bind":["LDAPS · autenticação LDAPv3", "Nome no certificado", 636, "DN completo opcional", ""],
    "ldaps.root":["LDAPS · leitura RootDSE", "Nome no certificado", 636, "DN completo opcional", ""],
    "rabbit.prontas":["RabbitMQ · mensagens prontas", "URL HTTPS da fila", null, null, "NGS_CRED_RABBIT"],
    "rabbit.pendentes":["RabbitMQ · não confirmadas", "URL HTTPS da fila", null, null, "NGS_CRED_RABBIT"],
    "rabbit.consumidores":["RabbitMQ · consumidores", "URL HTTPS da fila", null, null, "NGS_CRED_RABBIT"],
    "elastic.saude":["Elasticsearch · saúde do cluster", "URL HTTPS /_cluster/health", null, null, ""],
    "elastic.nos":["Elasticsearch · nós", "URL HTTPS /_cluster/health", null, null, ""],
    "elastic.shards":["Elasticsearch · shards não alocados", "URL HTTPS /_cluster/health", null, null, ""],
    "nats.conexoes":["NATS · conexões", "URL HTTPS /varz", null, null, ""],
    "nats.subscricoes":["NATS · inscrições", "URL HTTPS /varz", null, null, ""],
    "nats.memoria":["NATS · memória", "URL HTTPS /varz", null, null, ""],
    "docker.containers":["Docker · contêineres em execução", "URL HTTPS /info", null, null, ""],
    "docker.parados":["Docker · contêineres parados", "URL HTTPS /info", null, null, ""],
    "docker.imagens":["Docker · imagens", "URL HTTPS /info", null, null, ""],
    "ssh.linux.uptime":["Linux SSH · tempo ligado", "Host", 22, null, "NGS_CRED_LINUX"],
    "ssh.linux.memoria":["Linux SSH · memória utilizada", "Host", 22, null, "NGS_CRED_LINUX"],
    "ssh.linux.swap":["Linux SSH · swap utilizado", "Host", 22, null, "NGS_CRED_LINUX"],
    "ssh.linux.carga":["Linux SSH · carga de 1 minuto", "Host", 22, null, "NGS_CRED_LINUX"],
    "ssh.linux.fila":["Linux SSH · processos executáveis", "Host", 22, null, "NGS_CRED_LINUX"],
    "ssh.linux.processos":["Linux SSH · total de processos", "Host", 22, null, "NGS_CRED_LINUX"],
    "ssh.linux.disco":["Linux SSH · ocupação de disco", "Host", 22, "Caminho absoluto de montagem", "NGS_CRED_LINUX"],
    "ssh.linux.inodes":["Linux SSH · ocupação de inodes", "Host", 22, "Caminho absoluto de montagem", "NGS_CRED_LINUX"],
    "ssh.linux.servico":["Linux SSH · serviço systemd", "Host", 22, "Nome da unidade .service", "NGS_CRED_LINUX"],
    "ssh.linux.cpu":["Linux SSH · CPU em uso", "Host", 22, null, "NGS_CRED_LINUX"],
    "cim.cpu":["Windows remoto · CPU em uso", "Nome DNS no certificado", 5986, null, ""],
    "cim.memoria":["Windows remoto · memória utilizada", "Nome DNS no certificado", 5986, null, ""],
    "cim.uptime":["Windows remoto · tempo ligado", "Nome DNS no certificado", 5986, null, ""],
    "cim.processos":["Windows remoto · processos", "Nome DNS no certificado", 5986, null, ""],
    "cim.disco":["Windows remoto · ocupação de volume", "Nome DNS no certificado", 5986, "Letra do volume, ex. C:", ""],
    "cim.servico":["Windows remoto · serviço Windows", "Nome DNS no certificado", 5986, "Nome do serviço", ""],
    "cim.filacpu":["Windows remoto · fila de CPU", "Nome DNS no certificado", 5986, null, ""],
    "cim.filadisco":["Windows remoto · fila de disco", "Nome DNS no certificado", 5986, null, ""],
    "cim.disco.leitura":["Windows remoto · leitura de disco", "Nome DNS no certificado", 5986, null, ""],
    "cim.disco.escrita":["Windows remoto · gravação de disco", "Nome DNS no certificado", 5986, null, ""],
    "ssh.banner":["SSH · saudação", "Servidor", 22, null],
    "ftps.tls":["FTP · negociação TLS explícita", "Servidor", 21, null],
    "ftps.login":["FTP · login e PWD sobre TLS", "Servidor", 21, "Usuário FTP", "NGS_CRED_FTP"],
    "mqtt.tls":["MQTT · conexão TLS", "Servidor", 8883, "Usuário opcional", ""],
    "mqtt.ping":["MQTT · PINGRESP sobre TLS", "Servidor", 8883, "Usuário opcional", ""],
    "dns.tcp":["DNS TCP · tempo de consulta", "Servidor", 53, "Nome|A, AAAA, MX, TXT, NS, SOA ou CNAME"],
    "dns.registros":["DNS TCP · quantidade de respostas", "Servidor", 53, "Nome|tipo"],
    "dns.ttl":["DNS TCP · menor TTL", "Servidor", 53, "Nome|tipo"],
    "web.transacao":["HTTPS · sequência de páginas", "URL raiz HTTPS", null, "Caminhos absolutos locais separados por |", ""],
    "postgres.slots":["PostgreSQL · slots inativos",null,null,null,"NGS_CRED_BANCO"],
    "postgres.recuperacao":["PostgreSQL · em recuperação",null,null,null,"NGS_CRED_BANCO"],
    "postgres.atraso":["PostgreSQL · maior diferença de replay em bytes",null,null,null,"NGS_CRED_BANCO"],
    "postgres.replicas":["PostgreSQL · réplicas em streaming",null,null,null,"NGS_CRED_BANCO"],
    "arquivo.json":["Integração local · canal JSON", "Arquivo relativo",null,"Nome do canal"],
    "qos.perda":["QoS UDP · perda", "IP privado do refletor", 5099, null, "NGS_CRED_QOS"],
    "qos.rtt":["QoS UDP · ida e volta média", "IP privado do refletor", 5099, null, "NGS_CRED_QOS"],
    "qos.pico":["QoS UDP · pico de latência", "IP privado do refletor", 5099, null, "NGS_CRED_QOS"],
    "qos.jitter":["QoS UDP · variação de latência", "IP privado do refletor", 5099, null, "NGS_CRED_QOS"],
    "smtps":["SMTPS · tempo até a saudação", "Nome no certificado", 465],
    "imaps":["IMAPS · tempo até a saudação", "Nome no certificado", 993],
    "pop3s":["POP3S · tempo até a saudação", "Nome no certificado", 995],
    "kubernetes.node":["Kubernetes · nó pronto", "URL HTTPS do recurso", null, null, "NGS_CRED_KUBE"],
    "kubernetes.pendentes":["Kubernetes · pods pendentes", "URL HTTPS do recurso", null, null, "NGS_CRED_KUBE"],
    "kubernetes.falhos":["Kubernetes · pods com falha", "URL HTTPS do recurso", null, null, "NGS_CRED_KUBE"],
    "kubernetes.jobs":["Kubernetes · falhas do Job", "URL HTTPS do recurso", null, null, "NGS_CRED_KUBE"],
    "storage.discos":["Windows · discos físicos sem integridade confirmada"],
    "storage.virtuais":["Windows · discos virtuais sem integridade confirmada"],
    "storage.pools":["Windows · pools de armazenamento sem integridade confirmada"],
    "storage.volumes":["Windows · volumes sem integridade confirmada"],
    "hyperv.ligadas":["Hyper-V · VMs ligadas"],
    "hyperv.pausadas":["Hyper-V · VMs pausadas"],
    "hyperv.replica":["Hyper-V · réplicas com problemas"],
    "hyperv.checkpoints":["Hyper-V · pontos de verificação", "Nome da máquina virtual"],
    "windows.iops":["Windows · operações de disco"],
    "windows.leitura":["Windows · leitura de disco"],
    "windows.escrita":["Windows · gravação de disco"],
    "windows.smb":["Windows · sessões SMB"],
    "sqlserver.sessoes":["SQL Server · sessões de usuários", null, null, null, "NGS_CRED_ODBC"],
    "sqlserver.esperas":["SQL Server · requisições bloqueadas", null, null, null, "NGS_CRED_ODBC"],
    "mysql.sessoes":["MySQL/MariaDB · conexões visíveis", null, null, null, "NGS_CRED_ODBC"],
    "mysql.ativas":["MySQL/MariaDB · conexões ativas visíveis", null, null, null, "NGS_CRED_ODBC"],
    "oracle.sessoes":["Oracle · sessões de usuário", null, null, null, "NGS_CRED_ODBC"],
    "oracle.ativas":["Oracle · sessões ativas de usuário", null, null, null, "NGS_CRED_ODBC"],
    "odbc.tempo":["ODBC · tempo de abertura e SELECT 1", null, null, null, "NGS_CRED_ODBC"],
    "oracle.tempo":["Oracle · tempo de abertura e SELECT 1", null, null, null, "NGS_CRED_ODBC"],
    "linux.raid":["Linux · membros ausentes do RAID", "Nome do array, ex. md0"],
    "vmware.cpu":["vCenter · vCPUs configuradas", "vCenter", 443, "Identificador vm-123", "NGS_CRED_VCENTER"],
    "vmware.memoria":["vCenter · memória configurada", "vCenter", 443, "Identificador vm-123", "NGS_CRED_VCENTER"],
    "vmware.datastore":["vCenter · ocupação do datastore", "vCenter", 443, "Identificador datastore-123", "NGS_CRED_VCENTER"],
    "tcp.estabelecidas":["TCP · conexões estabelecidas"],
    "processo.memoria":["Processo · memória física", "Nome sem extensão"],
    "processo.threads":["Processo · threads", "Nome sem extensão"],
    "linux.arquivos":["Linux · descritores em uso"],
    "linux.processos":["Linux · processos"],
    "arquivo.idade":["Arquivo · idade em horas", "Caminho relativo à pasta monitorada"],
    "arquivo.tamanho":["Arquivo · tamanho", "Caminho relativo à pasta monitorada"],
    "backup.idade":["Backup · horas desde o último arquivo não vazio", "Subpasta", null, "Sufixo do backup, ex. .bak"],
    "pasta.quantidade":["Pasta · número de arquivos", "Subpasta", null, "Sufixo opcional"],
    "azure.metrica":["Azure Monitor · métrica", "URL HTTPS da série", null, "average, minimum, maximum, total ou count", "NGS_CRED_AZURE"],
    "google.metrica":["Google Cloud · série numérica", "URL HTTPS da série", null, null, "NGS_CRED_GCP"],
    "aws.gateway":["CloudWatch · via gateway", "URL HTTPS do JSON GetMetricData", null, "ID da consulta", "NGS_CRED_GATEWAY"],
    "prometheus":["Prometheus · consulta instantânea", "URL HTTPS com consulta", null, null, "NGS_CRED_PROM"],
    "kubernetes.pod":["Kubernetes · pod pronto", "URL HTTPS do pod", null, null, "NGS_CRED_KUBE"],
    "kubernetes.reinicios":["Kubernetes · reinícios no pod", "URL HTTPS do pod", null, null, "NGS_CRED_KUBE"],
    "web.status":["Web · código de resposta", "URL HTTPS", null, null, ""],
    "web.bytes":["Web · tamanho da resposta", "URL HTTPS", null, null, ""],
    "web.expressao":["Web · expressão regular", "URL HTTPS", null, "Padrão obrigatório", ""],
    "windows.eventos":["Windows · erros e críticos da última hora", "System ou Application"],
    "windows.paginacao":["Windows · uso do arquivo de paginação"],
    "windows.disco.fila":["Windows · fila total de disco"],
    "hyperv.cpu":["Hyper-V · CPU da máquina virtual", "Nome da máquina virtual"],
    "hyperv.memoria":["Hyper-V · memória atribuída", "Nome da máquina virtual"],
    "postgres.ativas":["PostgreSQL · sessões em atividade", null, null, null, "NGS_CRED_BANCO"],
    "postgres.ociosas":["PostgreSQL · transações ociosas", null, null, null, "NGS_CRED_BANCO"],
    "postgres.deadlocks":["PostgreSQL · deadlocks acumulados", null, null, null, "NGS_CRED_BANCO"],
    "postgres.rollback":["PostgreSQL · rollbacks acumulados", null, null, null, "NGS_CRED_BANCO"],
    "postgres.temporarios":["PostgreSQL · bytes temporários acumulados", null, null, null, "NGS_CRED_BANCO"],
    "postgres.transacao":["PostgreSQL · idade da transação mais antiga", null, null, null, "NGS_CRED_BANCO"],

    'externo.push':['Entrada HTTPS · scripts e integrações',null,null,'Validade da leitura em segundos (15 a 86400)'],
    'linux.carga':['Linux · carga média',null,null,'Janela em minutos (1, 5 ou 15)'],
    'linux.swap':['Linux · swap'], 'linux.temperatura':['Linux · temperatura',null,null,'Número da zona térmica'],
    'windows.fila':['Windows · fila de CPU'],'windows.processos':['Windows · total de processos'],
    'postgres.conexoes':['PostgreSQL · conexões',null,null,null,'NGS_CRED_BANCO'],
    'postgres.tamanho':['PostgreSQL · tamanho',null,null,null,'NGS_CRED_BANCO'],
    'postgres.bloqueios':['PostgreSQL · bloqueios em espera',null,null,null,'NGS_CRED_BANCO'],
    'web.conteudo':['HTTPS · texto esperado','URL HTTPS',null,'Texto esperado',''],
    'kubernetes.replicas':['Kubernetes · réplicas prontas','URL HTTPS do recurso',null,null,'NGS_CRED_KUBE'],
    'docker.estado':['Docker · estado local','Nome do contêiner'],
    'servico.composto':['Serviço composto · defina o mínimo em %',null,null,'IDs dos sensores anteriores separados por vírgula'],
    ntp:['NTP · desvio do relógio','Host ou IP',123],
    ping:['Latência ICMP','Host ou IP'],perda:['Perda ICMP','Host ou IP'],jitter:['Variação de latência','Host ou IP'],
    dns:['Resolução DNS','Nome DNS'],tcp:['Porta TCP','Host ou IP',443],sip:['Telefonia SIP','Host ou IP',5060],
    certificado:['Validade do certificado','Nome DNS',443],https:['Serviço HTTPS','URL HTTPS'],
    'snmp.v3':['SNMPv3 numérico','IP',161,'OID numérico','NGS_CRED_SNMP'],
    postgresql:['Consulta PostgreSQL',null,null,null,'NGS_CRED_BANCO'],
    'nuvem.json':['Métrica de API','URL HTTPS',null,'Caminho no JSON','NGS_CRED_API'],
    vmware:['Estado VMware','vCenter',443,'Identificador vm-123','NGS_CRED_VCENTER'],
    hyperv:['Estado Hyper-V','Nome da máquina virtual'], 'servico.windows':['Serviço Windows','Nome do serviço'],
    processo:['Processo local','Processo sem extensão'],disco:['Disco','Raiz do volume'],
    'interface.rx':['Interface · recepção','ID da interface'], 'interface.tx':['Interface · envio','ID da interface'],
    cpu:['CPU'],memoria:['Memória'],uptime:['Tempo ligado']
  };
  const local = () => ({pop:'local',no:'principal',intervalo:60,paralelismo:6,descobrirLocal:true,equipamentos:[],
    sensores:[{id:'banco.tcp',tipo:'tcp',alvo:'127.0.0.1',porta:5432},
      {id:'banco.sql',tipo:'postgresql',segredo:'NGS_CRED_BANCO',depende:'banco.tcp'}]});
  const btn = (id,t,c='') => '<button type="button" id="'+id+'" class="'+c+'">'+t+'</button>';
  const f = $('form');
  let plano, indice=-1;
  const valor = k => f.elements.namedItem(k)?.value.trim() || '';
  const numeroCampo = k => valor(k) === '' ? undefined : Number(valor(k));
  const avisoPlano = t => { $('erro').textContent=t; };
  const carregar = p => {
    plano=p;
    plano.sensores ||= [];
    f.innerHTML='<div class="linha">'+btn('pLocal','Modelo local')+btn('pNovo','Novo plano')+
      '<label class="arquivo-plano">Abrir JSON<input id="pArquivo" type="file" accept=".json,application/json"></label></div>'+
      '<label class="larga descobrir"><input id="pCentral" type="checkbox" '+(p.central?'checked':'')+'> Ativar central do cadastro no POP local</label>'+
      '<div class="linha">'+['dia','semana','mes'].map((k,i)=>'<label class="descobrir"><input type="checkbox" data-relatorio="'+k+'" '+(p.relatorios?.includes(k)?'checked':'')+'> '+['Diário','Semanal','Mensal'][i]+'</label>').join('')+'</div>'+
      campo('prefixoRelatorio','Relatar apenas IDs iniciados por',p.prefixoRelatorio||'')+
      num('metaSla','Filtrar SLA abaixo de (%)',p.metaSla,'min="0" max="100"')+
      num('coberturaMinima','Alertar cobertura abaixo de (%)',p.coberturaMinima??0,'min="0" max="100"')+
      num('horaRelatorioUtc' ,'Hora dos relatórios em UTC',p.horaRelatorioUtc??6,'min="0" max="23"')+
      campo('pop','POP',p.pop)+campo('no','Nó',p.no)+num('intervalo','Intervalo em segundos',p.intervalo??60)+
      num('paralelismo','Coletas simultâneas',p.paralelismo??6)+
      '<label class="larga descobrir"><input id="pAuto" type="checkbox" '+(p.descobrirLocal?'checked':'')+'> Descobrir recursos locais ao iniciar</label>'+
      '<label class="larga">Equipamentos para ping e DNS<textarea rows="2" id="pEquip" placeholder="Um IP ou nome por linha">'+
      esc((p.equipamentos||[]).join('\n'))+'</textarea></label><div class="linha">'+
      btn('pInventario','Incluir IPs do inventário','link')+btn('pDescobrir','Descobrir sub-rede','link')+
      btn('pAgenda','Consultar descoberta agendada','link')+
      '<label class="arquivo-plano">Importar descoberta de sonda<input id="pResultado" type="file" accept=".json,application/json"></label><span id="pTotal"></span></div>'+
      '<div id="pLista" class="larga"></div><div id="pEditor" class="larga"></div>'+
      '<p>Use nomes de variáveis para as credenciais. A validação confere o plano sem consultar os equipamentos.</p>'+
      '<div class="linha">'+btn('pAdicionar','＋ Sensor')+btn('pBaixar','Validar e baixar JSON','main')+'</div>'+
      '<p id="pInfo" role="status"></p>';
    function importarDescoberta(r){
      if(r?.versao!==1||!Array.isArray(r.redes)||r.redes.length>16)throw Error('Inventário de descoberta inválido.');
      const ativas=r.redes.filter(x=>x&&typeof x.rede==='string'&&x.rede.length<=32&&!x.erro&&
        Number.isFinite(Date.parse(x.instante))&&Array.isArray(x.respondem)&&x.respondem.length<=256);
      if(!ativas.length){$('pInfo').textContent='Nenhuma rede com descoberta concluída. Confira a agenda e o último ciclo.';return;}
      const escolha=prompt('Escolha o número da rede para importar:\n'+ativas.map((x,i)=>
        (i+1)+'. '+x.rede+' · '+x.respondem.length+' respostas · '+new Date(x.instante).toLocaleString('pt-BR')).join('\n'),'1');
      if(escolha===null)return;
      const rede=ativas[Number(escolha)-1];
      if(!rede)throw Error('Número da rede inválido.');
      function ipv4Privado(ip){
        if(typeof ip!=='string'||!/^\d{1,3}(\.\d{1,3}){3}$/.test(ip))return false;
        const n=ip.split('.').map(Number);
        return n.every(x=>x>=0&&x<=255)&&(n[0]===10||n[0]===172&&n[1]>=16&&n[1]<=31||n[0]===192&&n[1]===168);
      }
      if(!rede.respondem.every(x=>x&&ipv4Privado(x.ip)))throw Error('O inventário contém endereços fora das redes privadas permitidas.');
      const ips=[...new Set(rede.respondem.map(x=>x.ip))];
      const total=[...new Set([...equipamentos(),...ips])];
      if(total.length>256)throw Error('O plano aceita no máximo 256 equipamentos. Remova entradas ou divida o plano.');
      const novos=Array.isArray(rede.novos)?rede.novos.length:0;
      const ausentes=Array.isArray(rede.ausentes)?rede.ausentes.length:0;
      if(ips.length&&confirm('Importar '+ips.length+' endereços dessa rede? Última coleta: '+new Date(rede.instante).toLocaleString('pt-BR')+'. Novos: '+novos+'; sem resposta desde a última coleta: '+ausentes+'.')){
        $('pEquip').value=total.join('\n');
        $('pInfo').textContent=ips.length+' endereços revisados. Valide e baixe o plano antes de aplicá-lo.';
      }
    }
    $('pAgenda').onclick=async()=>{
      const b=$('pAgenda');b.disabled=true;
      try{importarDescoberta(await api('descoberta-agendada'));}catch(e){avisoPlano(e.message);}finally{b.disabled=false;}
    };
    $('pResultado').onchange=async e=>{
      const input=e.target;
      try{
        const arq=input.files[0];
        if(!arq||arq.size>2097152)throw Error('Escolha um inventário de descoberta JSON de até 2 MiB.');
        importarDescoberta(JSON.parse(await arq.text()));
      }catch(err){avisoPlano(err.message);}finally{input.value='';}
    };
    $('pDescobrir').onclick=async()=>{
      const rede=prompt('Sub-rede IPv4 privada /24 a /32 autorizada, ex. 192.168.10.0/24');
      if(!rede)return;
      const porta=prompt('Porta TCP opcional. Deixe vazia para testar apenas ICMP.','');
      if(porta===null||!confirm('Confirmar descoberta em '+rede+' a partir deste computador?'))return;
      const b=$('pDescobrir');b.disabled=true;
      try{
        const r=await api('descobrir-rede',{rede:rede.trim(),porta:porta.trim()===''?null:Number(porta)});
        if(r.respondem.length && confirm(r.respondem.length+' de '+r.consultados+' endereços responderam. Incluir no plano?')){
          $('pEquip').value=[...new Set([...$('pEquip').value.split(/\s+/).filter(Boolean),...r.respondem.map(x=>x.ip)])].join('\n');
        }
        $('pInfo').textContent=r.respondem.length+' hosts responderam de '+r.consultados+'. Hosts que não responderam podem estar filtrando ICMP/TCP.';
      }catch(e){avisoPlano(e.message);}finally{b.disabled=false;}
    };
    $('pLocal').onclick=()=>{ if(confirm('Substituir o plano em edição pelo modelo local?')) carregar(local()); };
    $('pNovo').onclick=()=>{ if(confirm('Começar um plano vazio?')) carregar({...local(),sensores:[]}); };
    $('pArquivo').onchange=async e=>{
      try {
        const arq=e.target.files[0];
        if(!arq || arq.size>1048576) throw Error('Escolha um JSON de até 1 MB.');
        const v=JSON.parse(await arq.text());
        if(!Array.isArray(v?.sensores) || v.sensores.some(x=>!x || !Object.hasOwn(tipos,x.tipo)) ||
          v.equipamentos!=null && !Array.isArray(v.equipamentos)) throw Error('Use o formato do modelo local.');
        await api('validar-plano',v);
        if($('janela').open && $('pLista')) carregar(v);
      }catch(err){avisoPlano(err.message);}
    };
    $('pInventario').onclick=()=>{
      const enderecos=new Set([...equipamentos(),...ativos.map(a=>a.ip).filter(Boolean)]);
      $('pEquip').value=[...enderecos].join('\n');
      $('pInfo').textContent=enderecos.size+' endereços na lista. Revise os destinos antes de iniciar.';
    };
    $('pAdicionar').onclick=()=>editarSensor(-1);
    $('pBaixar').onclick=baixar;
    listar();
  };
  function equipamentos(){return $('pEquip').value.split(/[\s,;]+/).filter(Boolean);}
  function listar() {
    avisoPlano('');
    $('pEditor').replaceChildren();
    $('pAdicionar').disabled=$('pBaixar').disabled=false;
    $('pTotal').textContent=plano.sensores.length+' sensores manuais';
    $('pLista').innerHTML=plano.sensores.map((s,i)=>'<div><div><b>'+esc(s.id)+'</b><small>'+
      esc(tipos[s.tipo][0])+(s.depende?' · depende de '+esc(s.depende):'')+'</small></div>'+
      btn('pEditar'+i,'Editar','link')+btn('pRemover'+i,'Remover','link perigo')+'</div>').join('');
    plano.sensores.forEach((s,i)=>{
      $('pEditar'+i).onclick=()=>editarSensor(i);
      $('pRemover'+i).onclick=()=>{
        if(plano.sensores.some(y=>y.depende===s.id || y.tipo==='servico.composto' && y.campo.split(',').map(k=>k.trim()).includes(s.id))) return avisoPlano('Remova primeiro a dependência de '+s.id+'.');
        if(confirm('Remover '+s.id+'?')) {plano.sensores.splice(i,1);listar();}
      };
    });
  }
  function editarSensor(i){
    if($('pEditor').childElementCount) return avisoPlano('Conclua ou cancele a edição do sensor atual.');
    indice=i;
    const m=plano.sensores[i]||{tipo:'ping'};
    $('pAdicionar').disabled=$('pBaixar').disabled=true;
    for(const b of $('pLista').querySelectorAll('button')) b.disabled=true;
    $('pEditor').innerHTML=campo('id','Identificador',m.id)+selecionarCampo('tipo','Tipo',
      Object.keys(tipos).map(k=>opt(k,tipos[k][0],m.tipo)).join(''))+
      '<div id="pEspecifico"></div>'+selecionarCampo('depende','Depende de',opt('','Independente',m.depende)+
        plano.sensores.slice(0,i<0?undefined:i).map(s=>opt(s.id,s.id,m.depende)).join('')+
        (m.depende&&!plano.sensores.some(s=>s.id===m.depende)?opt(m.depende,m.depende,m.depende):''))+
      num('fator','Fator de escala',m.fator??1)+num('min','Limite mínimo',m.min)+num('max','Limite máximo',m.max)+
      '<div class="linha">'+btn('pCancelar','Cancelar','link')+btn('pSalvar','Aplicar sensor','main')+'</div>';
    const especifico=()=>{
      const tipo=valor('tipo'), v=tipo===m.tipo?m:{};
      const [,alvo,porta,caminho,segredo]=tipos[tipo];
      $('pEspecifico').innerHTML=(alvo?campo('alvo',alvo,v.alvo):'')+(porta?num('porta','Porta',v.porta??porta):'')+
        (caminho?campo('campo',caminho,v.campo):'')+
        (segredo!==undefined||tipo==='https'||tipo==='web.conteudo'?campo('segredo','Variável de credencial',v.segredo??segredo):'')+
        campo('unidade','Unidade opcional',m.unidade);
      if(f.elements.alvo) f.elements.alvo.maxLength=1024;
      if(f.elements.campo) f.elements.campo.maxLength=256;
    };
    f.elements.tipo.onchange=especifico;
    especifico();
    $('pCancelar').onclick=listar;
    $('pSalvar').onclick=()=>{
      const id=valor('id');
      if(!/^[a-zA-Z0-9._-]{1,96}$/.test(id)||plano.sensores.some((s,j)=>j!==indice && s.id===id))
        return avisoPlano('Use um identificador único com letras sem acentos, números, ponto, hífen ou sublinhado.');
      if(valor('segredo')&&!/^NGS_CRED_[A-Z0-9_]{1,64}$/.test(valor('segredo'))) return avisoPlano('Informe o nome da variável NGS_CRED_…');
      const novo={id,tipo:valor('tipo')};
      for(const k of ['alvo','campo','segredo','unidade','depende']) if(valor(k)) novo[k]=valor(k);
      for(const k of ['porta','fator','min','max']) if(valor(k)) novo[k]=numeroCampo(k);
      if(i<0) plano.sensores.push(novo);
      else {
        plano.sensores[i]=novo;
        for(const s of plano.sensores) {
          if(s.depende===m.id) s.depende=id;
          if(s.tipo==='servico.composto' && s.campo)s.campo=s.campo.split(',').map(k=>k.trim()===m.id?id:k.trim()).join(',');
        }
      }
      listar();
    };
    f.elements.namedItem('id').focus();
    $('pEditor').scrollIntoView({block:'nearest'});
  }
  async function baixar(){
    try{
      avisoPlano('');
      const resultado={...plano,prefixoRelatorio:valor('prefixoRelatorio'),metaSla:numeroCampo('metaSla'),coberturaMinima:numeroCampo('coberturaMinima')??0,central:$('pCentral').checked,horaRelatorioUtc:numeroCampo('horaRelatorioUtc')??6,
        relatorios:[...f.querySelectorAll('[data-relatorio]:checked')].map(n=>n.dataset.relatorio),pop:valor('pop'),no:valor('no'),intervalo:numeroCampo('intervalo')??0,
        paralelismo:numeroCampo('paralelismo')??0,descobrirLocal:$('pAuto').checked,equipamentos:equipamentos()};
      const json=JSON.stringify(resultado,null,2);
      if(new Blob([json]).size>1048576) throw Error('O arquivo ultrapassa 1 MB.');
      const validado=await api('validar-plano',resultado);
      if(!$('pInfo'))return;
      const link=document.createElement('a');
      link.href=URL.createObjectURL(new Blob([json+'\n'],{type:'application/json'}));
      link.download='plano-'+resultado.pop+'.json';
      link.click();
      setTimeout(()=>URL.revokeObjectURL(link.href),30000);
      $('pInfo').textContent='Plano validado · '+validado.total+' sensores antes da descoberta de discos e interfaces. Use o arquivo com -PlanoSonda para o POP local ou -Plano na sonda remota.';
    }catch(e){avisoPlano(e.message);}
  }
  modal('Plano de coleta','');
  carregar(local());
}
