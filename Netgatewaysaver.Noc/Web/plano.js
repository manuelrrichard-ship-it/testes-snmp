'use strict';
function abrirPlano() {
  const tipos = {
    "script.valor":["Script local · Valor numérico", "ID autorizado do script", null, "ID do canal"],
    "script.estado":["Script local · Estado (0/1)", "ID autorizado do script", null, "ID do canal"],
    "hpe.ventiladores.presentes":["HPE · Ventiladores Presentes", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.ventiladores.ok":["HPE · Ventiladores Saudáveis", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.ventiladores.degradados":["HPE · Ventiladores Degradados", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.ventiladores.falhas":["HPE · Ventiladores Falhas", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "dell.idrac.global":["Dell iDRAC · Saúde global", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.chassis":["Dell iDRAC · Chassis", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.fonte":["Dell iDRAC · Fontes", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.tensao":["Dell iDRAC · Tensão", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.corrente":["Dell iDRAC · Corrente", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.ventilador":["Dell iDRAC · Refrigeração", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.termico":["Dell iDRAC · Temperatura", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.memoria":["Dell iDRAC · Memória", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.intrusao":["Dell iDRAC · Intrusão", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.energia":["Dell iDRAC · Unidades de alimentação", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.refrigeracao":["Dell iDRAC · Unidades de refrigeração", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.cpu":["Dell iDRAC · Processadores", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.bateria":["Dell iDRAC · Baterias", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.sd":["Dell iDRAC · Unidades SD", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.global":["Dell OMSA · Saúde global", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.chassis":["Dell OMSA · Chassis", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.fonte":["Dell OMSA · Fontes", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.tensao":["Dell OMSA · Tensão", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.corrente":["Dell OMSA · Corrente", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.ventilador":["Dell OMSA · Refrigeração", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.termico":["Dell OMSA · Temperatura", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.memoria":["Dell OMSA · Memória", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.intrusao":["Dell OMSA · Intrusão", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.energia":["Dell OMSA · Unidades de alimentação", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.refrigeracao":["Dell OMSA · Unidades de refrigeração", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.cpu":["Dell OMSA · Processadores", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.bateria":["Dell OMSA · Baterias", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.omsa.sd":["Dell OMSA · Unidades SD", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.saude":["Dell iDRAC · Saúde geral", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "dell.idrac.fonte.estado":["Dell iDRAC · Fonte individual", "IP", 161, "v3/v2c|índice composto (ex.: 1.1)", "NGS_CRED_SNMP"],
    "dell.idrac.tensao.estado":["Dell iDRAC · Sonda de tensão", "IP", 161, "v3/v2c|índice composto (ex.: 1.1)", "NGS_CRED_SNMP"],
    "dell.idrac.corrente.estado":["Dell iDRAC · Sonda de corrente", "IP", 161, "v3/v2c|índice composto (ex.: 1.1)", "NGS_CRED_SNMP"],
    "dell.idrac.ventilador.estado":["Dell iDRAC · Dispositivo de refrigeração", "IP", 161, "v3/v2c|índice composto (ex.: 1.1)", "NGS_CRED_SNMP"],
    "dell.idrac.temperatura.estado":["Dell iDRAC · Sonda térmica", "IP", 161, "v3/v2c|índice composto (ex.: 1.1)", "NGS_CRED_SNMP"],
    "dell.idrac.temperatura":["Dell iDRAC · Temperatura", "IP", 161, "v3/v2c|índice composto (ex.: 1.1)", "NGS_CRED_SNMP"],
    "dell.idrac.fonte.capacidade":["Dell iDRAC · Capacidade máxima da fonte", "IP", 161, "v3/v2c|índice composto (ex.: 1.1)", "NGS_CRED_SNMP"],
    "dell.idrac.disco.estado":["Dell iDRAC · Estado do disco (enum)", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.disco.componente":["Dell iDRAC · Saúde do disco", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.disco.smart":["Dell iDRAC · Alerta preditivo SMART", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.disco.capacidade":["Dell iDRAC · Capacidade do disco", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "dell.idrac.disco.spare":["Dell iDRAC · Disco spare", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "hpe.saude":["HPE · Saúde geral", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.termico":["HPE · Saúde térmica", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.temperatura.estado":["HPE · Sensores térmicos", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.ventilador.sistema":["HPE · Ventiladores do sistema", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.ventilador.cpu":["HPE · Ventiladores de CPU", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.ventilador.estado":["HPE · Ventilador individual", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.temperatura.componente.estado":["HPE · Estado do componente térmico", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.fonte.estado":["HPE · Saúde da fonte", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.controladora.estado":["HPE · Controladora de discos", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "hpe.disco.condicao":["HPE · Condição do disco", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.disco.smart":["HPE · SMART do disco", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.volume.condicao":["HPE · Condição do volume lógico", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.disco.estado":["HPE · Estado do disco", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.temperatura":["HPE · Temperatura do componente", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.potencia":["HPE · Potência atual", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "hpe.fonte.tensao":["HPE · Tensão da fonte", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.fonte.potencia":["HPE · Potência da fonte", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.fonte.capacidade":["HPE · Capacidade máxima da fonte", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.fonte.redundancia":["HPE · Redundância da fonte (enum)", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.disco.capacidade":["HPE · Capacidade do disco", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "hpe.volume.rebuild":["HPE · Progresso reconstrução", "IP", 161, "v3/v2c|índice composto (ex.: 0.1)", "NGS_CRED_SNMP"],
    "qnap.cpu.uso":["QNAP · CPU total", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "qnap.memoria.total":["QNAP · Memória total", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "qnap.memoria.livre":["QNAP · Memória livre", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "qnap.uptime":["QNAP · Tempo desde inicialização", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "qnap.cpu.temperatura":["QNAP · Temperatura CPU", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "qnap.temperatura":["QNAP · Temperatura do sistema", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "qnap.cpu.nucleo":["QNAP · CPU por núcleo", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.ventilador.rpm":["QNAP · Ventilador (tabela EX)", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.ventilador.estado":["QNAP · Estado do ventilador", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.ventilador.modular.rpm":["QNAP · Velocidade do ventilador modular", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.fonte.estado":["QNAP · Estado da fonte", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.fonte.rpm":["QNAP · Ventilador da fonte", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.fonte.temperatura":["QNAP · Temperatura da fonte", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.disco.estado":["QNAP · Estado do disco EX", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.disco.temperatura":["QNAP · Temperatura do disco EX", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.disco.capacidade":["QNAP · Capacidade do disco EX", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.disco.smart":["QNAP · S.M.A.R.T. do disco", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.disco.modular.temperatura":["QNAP · Temperatura do disco modular", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.disco.spare":["QNAP · Disco hot spare global", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.disco.modular.capacidade":["QNAP · Capacidade do disco modular", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.msata.smart":["QNAP · S.M.A.R.T. mSATA", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.msata.temperatura":["QNAP · Temperatura mSATA", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.msata.capacidade":["QNAP · Capacidade mSATA", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.pool.estado":["QNAP · Estado do pool", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.total":["QNAP · Volume EX — total", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.livre":["QNAP · Volume EX — livre", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.modular.total":["QNAP · Volume modular — total", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.modular.livre":["QNAP · Volume modular — livre", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.raid.total":["QNAP · RAID — total", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.raid.livre":["QNAP · RAID — livre", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.pool.total":["QNAP · Pool — total", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.pool.livre":["QNAP · Pool — livre", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.cache":["QNAP · Cache SSD habilitado", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.thin":["QNAP · Volume thin provisioned", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.memoria.ocupacao":["QNAP · Memória — ocupação", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "qnap.memoria.usado":["QNAP · Memória — espaço usado", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "qnap.volume.ocupacao":["QNAP · Volume EX — ocupação", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.usado":["QNAP · Volume EX — espaço usado", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.modular.ocupacao":["QNAP · Volume modular — ocupação", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.modular.usado":["QNAP · Volume modular — espaço usado", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.raid.ocupacao":["QNAP · RAID — ocupação", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.raid.usado":["QNAP · RAID — espaço usado", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.pool.ocupacao":["QNAP · Pool — ocupação", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.pool.usado":["QNAP · Pool — espaço usado", "IP", 161, "v3/v2c|índice", "NGS_CRED_SNMP"],
    "qnap.volume.estado":["QNAP · Volume EX — estado", "IP", 161, "v3/v2c|índice|estado saudável exato", "NGS_CRED_SNMP"],
    "qnap.volume.modular.estado":["QNAP · Volume modular — estado", "IP", 161, "v3/v2c|índice|estado saudável exato", "NGS_CRED_SNMP"],
    "qnap.raid.estado":["QNAP · RAID — estado", "IP", 161, "v3/v2c|índice|estado saudável exato", "NGS_CRED_SNMP"],
    "nutanix.cluster.capacidade":["Nutanix · Cluster · capacidade total","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "nutanix.cluster.usado":["Nutanix · Cluster · espaço utilizado","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "nutanix.cluster.iops":["Nutanix · Cluster · IOPS médios","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "nutanix.cluster.banda":["Nutanix · Cluster · largura de banda","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "nutanix.pool.capacidade":["Nutanix · Pool · capacidade total","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.pool.usado":["Nutanix · Pool · espaço utilizado","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.pool.iops":["Nutanix · Pool · IOPS médios","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.pool.latencia":["Nutanix · Pool · latência média","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.pool.banda":["Nutanix · Pool · largura de banda","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.container.capacidade":["Nutanix · Container · capacidade total","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.container.usado":["Nutanix · Container · espaço utilizado","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.container.iops":["Nutanix · Container · IOPS médios","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.container.latencia":["Nutanix · Container · latência média","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "nutanix.container.banda":["Nutanix · Container · largura de banda","IP",161,"v3/v2c|índice (inclusive 0)","NGS_CRED_SNMP"],
    "fortigate.cpu.uso":["FortiGate · CPU utilizada","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.memoria.uso":["FortiGate · RAM utilizada","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.memoria.capacidade":["FortiGate · Capacidade RAM","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.disco.usado":["FortiGate · Disco utilizado (se presente)","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.disco.capacidade":["FortiGate · Capacidade de disco","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.sessoes.ativas":["FortiGate · Sessões ativas","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.lowmem.uso":["FortiGate · Lowmem utilizada","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.lowmem.capacidade":["FortiGate · Capacidade lowmem","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.sessoes.taxa1m":["FortiGate · Criação de sessões (1 min)","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.sessoes.taxa10m":["FortiGate · Criação de sessões (10 min)","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.sessoes.taxa30m":["FortiGate · Criação de sessões (30 min)","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.sessoes.taxa60m":["FortiGate · Criação de sessões (60 min)","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.ipv6.sessoes":["FortiGate · Sessões IPv6 ativas","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.ipv6.taxa1m":["FortiGate · Criação de sessões IPv6 (1 min)","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.ipv6.taxa10m":["FortiGate · Criação de sessões IPv6 (10 min)","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "fortigate.ipv6.taxa30m":["FortiGate · Criação de sessões IPv6 (30 min)","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "paloalto.sessoes.uso":["Palo Alto · Tabela de sessões utilizada","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "paloalto.sessoes.maximo":["Palo Alto · Capacidade de sessões","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "paloalto.sessoes.ativas":["Palo Alto · Sessões ativas","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "paloalto.sessoes.tcp":["Palo Alto · Sessões TCP","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "paloalto.sessoes.udp":["Palo Alto · Sessões UDP","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "paloalto.sessoes.icmp":["Palo Alto · Sessões ICMP","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "paloalto.sslproxy.sessoes":["Palo Alto · Sessões SSL proxy","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "paloalto.sslproxy.uso":["Palo Alto · SSL proxy utilizado","IP",161,"v3/v2c","NGS_CRED_SNMP"],
    "synology.sistema.estado":["Synology · Estado do sistema", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.temperatura":["Synology · Temperatura do NAS", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.energia.estado":["Synology · Estado da energia", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.ventilador.sistema":["Synology · Ventilador do sistema", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.ventilador.cpu":["Synology · Ventilador da CPU", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.atualizacao":["Synology · Atualização DSM", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.disco.estado":["Synology · Estado do disco", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.disco.temperatura":["Synology · Temperatura do disco", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.disco.retry":["Synology · Retries do disco", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.disco.setores":["Synology · Setores defeituosos", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.disco.reidentificacao":["Synology · Reidentificações do disco", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.disco.saude":["Synology · Saúde do disco", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.raid.estado":["Synology · Estado do RAID", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.raid.resumo":["Synology · Resumo do RAID (DSM Enterprise)", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.raid.livre":["Synology · Espaço livre RAID", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.raid.total":["Synology · Espaço total RAID", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.raid.hotspare":["Synology · Hot spare RAID", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.sha.failover":["Synology · Failover automático", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.sha.estado":["Synology · Estado do cluster HA", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.sha.heartbeat":["Synology · Heartbeat HA", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.cpu.usuario":["Synology · CPU usuário", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.cpu.sistema":["Synology · CPU sistema", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.cpu.inativo":["Synology · CPU inativa", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.memoria.total":["Synology · Memória física total", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.memoria.livre":["Synology · Memória física livre", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.raid.ocupacao":["Synology · Ocupação RAID", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.raid.usado":["Synology · Espaço usado RAID", "IP", 161, "v3/v2c|índice (inclusive 0)", "NGS_CRED_SNMP"],
    "synology.cpu.uso":["Synology · CPU não ociosa", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.memoria.ocupacao":["Synology · Memória não livre", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.sha.latencia":["Synology · Latência heartbeat", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
    "synology.sha.trafego":["Synology · Tráfego heartbeat", "IP", 161, "v3/v2c", "NGS_CRED_SNMP"],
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
    "email.transacao.oauth":["E-mail OAuth2 · SMTP STARTTLS e entrega IMAPS", "Servidor SMTP", 587, "Servidor IMAPS", "NGS_CRED_MAILOAUTH_CAIXA"],
    "rtp.pacotes":["RTP · Pacotes recebidos", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "rtp.perda":["RTP · Perda por sequência", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "rtp.jitter":["RTP · Jitter RFC 3550", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "rtp.duplicados":["RTP · Pacotes duplicados", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "rtp.mos":["RTP · MOS estimado G.711", "IP privado de origem", 5004, "SSRC decimal|Payload type|Clock Hz|Atraso base ms"],
    "ipsla.operacao":["Cisco IP SLA · Estado operacional (6 = ativo)", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.estado":["Cisco IP SLA · Resultado da operação (1 = OK)", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.idade":["Cisco IP SLA · Idade da última medição", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.frescor":["Cisco IP SLA · Resultado atual (1 = válido)", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.rtt":["Cisco IP SLA · Último RTT", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.rtt.media":["Cisco IP SLA · RTT médio", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.rtt.min":["Cisco IP SLA · RTT mínimo", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.rtt.max":["Cisco IP SLA · RTT máximo", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.rtt.amostras":["Cisco IP SLA · Amostras RTT", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.jitter":["Cisco IP SLA · Jitter médio", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.jitter.sd":["Cisco IP SLA · Jitter ida", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.jitter.ds":["Cisco IP SLA · Jitter volta", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.perda.sd":["Cisco IP SLA · Pacotes perdidos ida", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.perda.ds":["Cisco IP SLA · Pacotes perdidos volta", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.perda.indefinida":["Cisco IP SLA · Pacotes perdidos sem direção", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.foraordem":["Cisco IP SLA · Pacotes fora de ordem", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.atrasados":["Cisco IP SLA · Pacotes atrasados", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.mos":["Cisco IP SLA · MOS reportado", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.icpif":["Cisco IP SLA · ICPIF reportado", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.ntp":["Cisco IP SLA · Sincronização NTP", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.ow.sd":["Cisco IP SLA · Latência média ida", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.ow.sd.min":["Cisco IP SLA · Latência mínima ida", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.ow.sd.max":["Cisco IP SLA · Latência máxima ida", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.ow.ds":["Cisco IP SLA · Latência média volta", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.ow.ds.min":["Cisco IP SLA · Latência mínima volta", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
    "ipsla.ow.ds.max":["Cisco IP SLA · Latência máxima volta", "IP", 161, "v3/v2c|índice da operação UDP jitter", "NGS_CRED_SNMP"],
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
    "opcua.valor":["OPC UA · Valor escalar de NodeId", "Servidor OPC UA", 4840, "NodeId autorizado", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.estado":["OPC UA · Estado do servidor", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.uptime":["OPC UA · Tempo ligado", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.sessoes":["OPC UA · Sessões atuais", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.inscricoes":["OPC UA · Subscrições atuais", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.sessoes.rejeitadas":["OPC UA · Sessões rejeitadas", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.sessoes.seguranca":["OPC UA · Sessões rejeitadas por segurança", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.sessoes.timeout":["OPC UA · Sessões encerradas por timeout", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.sessoes.abortadas":["OPC UA · Sessões abortadas", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.pedidos.rejeitados":["OPC UA · Requisições rejeitadas", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.pedidos.seguranca":["OPC UA · Requisições rejeitadas por segurança", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.certificado.dias":["OPC UA · Dias até validade do certificado", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.certificado.bits":["OPC UA · Bits da chave pública", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
    "opcua.certificado.autoassinado":["OPC UA · Certificado autoassinado", "Servidor OPC UA", 4840, "Vazio", "NGS_CRED_OPCUA_SERVIDOR"],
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
    "meraki.online":["Meraki · dispositivo online","ID da organização",null,"Serial","NGS_CRED_MERAKI"],
    "meraki.estado":["Meraki · estado do dispositivo","ID da organização",null,"Serial","NGS_CRED_MERAKI"],
    "m365.operacional":["Microsoft 365 · serviço operacional","Tenant ID",null,"Nome exato do serviço","NGS_CRED_M365"],
    "m365.estado":["Microsoft 365 · estado do serviço","Tenant ID",null,"Nome exato do serviço","NGS_CRED_M365"],
    "netapp.volume.online":["NetApp ONTAP · volume online","Origem HTTPS do cluster",null,"UUID do volume","NGS_CRED_NETAPP"],
    "netapp.volume.usado":["NetApp ONTAP · volume usado","Origem HTTPS do cluster",null,"UUID do volume","NGS_CRED_NETAPP"],
    "netapp.volume.livre":["NetApp ONTAP · volume livre","Origem HTTPS do cluster",null,"UUID do volume","NGS_CRED_NETAPP"],
    "netapp.volume.total":["NetApp ONTAP · volume total","Origem HTTPS do cluster",null,"UUID do volume","NGS_CRED_NETAPP"],
    "netapp.volume.percentual":["NetApp ONTAP · volume utilizado %","Origem HTTPS do cluster",null,"UUID do volume","NGS_CRED_NETAPP"],
    "netapp.volume.footprint":["NetApp ONTAP · volume footprint","Origem HTTPS do cluster",null,"UUID do volume","NGS_CRED_NETAPP"],
    "veeam.job.resultado":["Veeam VBR · resultado do job","Origem HTTPS (porta 9419)",null,"UUID do job","NGS_CRED_VEEAM"],
    "veeam.job.rodando":["Veeam VBR · job em execução","Origem HTTPS (porta 9419)",null,"UUID do job","NGS_CRED_VEEAM"],
    "veeam.job.objetos":["Veeam VBR · objetos no job","Origem HTTPS (porta 9419)",null,"UUID do job","NGS_CRED_VEEAM"],
    "veeam.job.idade":["Veeam VBR · horas desde última execução","Origem HTTPS (porta 9419)",null,"UUID do job","NGS_CRED_VEEAM"],
    "azure.oauth":["Azure Monitor · OAuth2", "ID do recurso ARM", null, "Métrica|Average/Minimum/Maximum/Total/Count", "NGS_CRED_AZURE"],
    "azure.appgw.saudaveis":["Azure Application Gateway · Backends saudáveis","ID ARM do recurso",null,"BackendSettingsPool (opcional)","NGS_CRED_AZUREAPP"],
    "azure.appgw.falhos":["Azure Application Gateway · Backends não saudáveis","ID ARM do recurso",null,"BackendSettingsPool (opcional)","NGS_CRED_AZUREAPP"],
    "azure.appgw.pedidos":["Azure Application Gateway · Requisições bem-sucedidas","ID ARM do recurso",null,"BackendSettingsPool (opcional)","NGS_CRED_AZUREAPP"],
    "azure.appgw.erros":["Azure Application Gateway · Requisições falhas","ID ARM do recurso",null,"BackendSettingsPool (opcional)","NGS_CRED_AZUREAPP"],
    "azure.appgw.throughput":["Azure Application Gateway · Throughput","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.appgw.cpu":["Azure Application Gateway · CPU","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.appgw.conexoes":["Azure Application Gateway · Novas conexões por segundo","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.appgw.compute":["Azure Application Gateway · Unidades de computação","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.appgw.http":["Azure Application Gateway · Respostas HTTP por grupo","ID ARM do recurso",null,"HttpStatusGroup (opcional)","NGS_CRED_AZUREAPP"],
    "azure.appgw.waf":["Azure Application Gateway · Eventos WAF por regra","ID ARM do recurso",null,"RuleId (opcional)","NGS_CRED_AZUREAPP"],
    "azure.lb.vip":["Azure Load Balancer · Disponibilidade do caminho de dados","ID ARM do recurso",null,"FrontendIPAddress (opcional)","NGS_CRED_AZUREAPP"],
    "azure.lb.dip":["Azure Load Balancer · Sondas de saúde de backend","ID ARM do recurso",null,"BackendIPAddress (opcional)","NGS_CRED_AZUREAPP"],
    "azure.lb.bytes":["Azure Load Balancer · Bytes transmitidos","ID ARM do recurso",null,"FrontendIPAddress (opcional)","NGS_CRED_AZUREAPP"],
    "azure.lb.pacotes":["Azure Load Balancer · Pacotes transmitidos","ID ARM do recurso",null,"FrontendIPAddress (opcional)","NGS_CRED_AZUREAPP"],
    "azure.lb.syn":["Azure Load Balancer · Pacotes SYN","ID ARM do recurso",null,"FrontendIPAddress (opcional)","NGS_CRED_AZUREAPP"],
    "azure.lb.snat.conexoes":["Azure Load Balancer · Novas conexões SNAT","ID ARM do recurso",null,"BackendIPAddress (opcional)","NGS_CRED_AZUREAPP"],
    "azure.lb.snat.portas":["Azure Load Balancer · Portas SNAT alocadas","ID ARM do recurso",null,"BackendIPAddress (opcional)","NGS_CRED_AZUREAPP"],
    "azure.lb.snat.uso":["Azure Load Balancer · Portas SNAT utilizadas","ID ARM do recurso",null,"BackendIPAddress (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.ativas":["Azure Service Bus · Mensagens ativas","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.deadletter":["Azure Service Bus · Mensagens dead-letter","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.agendadas":["Azure Service Bus · Mensagens agendadas","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.total":["Azure Service Bus · Mensagens totais","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.tamanho":["Azure Service Bus · Tamanho da fila/tópico","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.entrada":["Azure Service Bus · Mensagens recebidas","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.saida":["Azure Service Bus · Mensagens entregues","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.bytes.rx":["Azure Service Bus · Bytes recebidos","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.bytes.tx":["Azure Service Bus · Bytes enviados","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.pedidos":["Azure Service Bus · Requisições","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.erros.servidor":["Azure Service Bus · Erros do servidor","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.erros.usuario":["Azure Service Bus · Erros do usuário","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.throttles":["Azure Service Bus · Requisições limitadas","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.latencia":["Azure Service Bus · Latência de envio","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.cpu":["Azure Service Bus · CPU Premium","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.servicebus.memoria":["Azure Service Bus · Memória Premium","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.servicebus.concluidas":["Azure Service Bus · Mensagens concluídas","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.servicebus.abandonadas":["Azure Service Bus · Mensagens abandonadas","ID ARM do recurso",null,"Nome da fila/tópico (opcional)","NGS_CRED_AZUREAPP"],
    "azure.keyvault.disponibilidade":["Azure Key Vault · Disponibilidade","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.keyvault.saturacao":["Azure Key Vault · Saturação","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.keyvault.latencia":["Azure Key Vault · Latência API","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.keyvault.chamadas":["Azure Key Vault · Chamadas API","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.keyvault.resultados":["Azure Key Vault · Resultados API","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.cpu":["Azure VM · CPU","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.creditos":["Azure VM · Créditos restantes","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.creditos.usados":["Azure VM · Créditos consumidos","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.memoria":["Azure VM · Memória livre","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.memoria.percentual":["Azure VM · Memória livre (%)","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.rede.rx":["Azure VM · Rede recebida","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.rede.tx":["Azure VM · Rede enviada","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.disco.rx":["Azure VM · Leitura de disco","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.disco.tx":["Azure VM · Escrita de disco","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.disco.latencia":["Azure VM · Latência do disco SO","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.disco.iops.rx":["Azure VM · IOPS leitura","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.disco.iops.tx":["Azure VM · IOPS escrita","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.storage.disponibilidade":["Azure STORAGE · Disponibilidade","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.storage.transacoes":["Azure STORAGE · Transações","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.storage.ingresso":["Azure STORAGE · Ingress","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.storage.egresso":["Azure STORAGE · Egress","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.storage.latencia":["Azure STORAGE · Latência E2E","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.storage.latencia.servidor":["Azure STORAGE · Latência do servidor","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.storage.capacidade":["Azure STORAGE · Capacidade usada","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.cpu":["Azure SQL · CPU","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.data.io":["Azure SQL · Data IO","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.log.io":["Azure SQL · Log IO","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.storage":["Azure SQL · Ocupação","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.sessoes":["Azure SQL · Sessões","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.sessoes.total":["Azure SQL · Sessões totais","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.workers":["Azure SQL · Workers","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.deadlocks":["Azure SQL · Deadlocks","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.conexoes.falhas":["Azure SQL · Conexões falhas","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.conexoes.ok":["Azure SQL · Conexões bem sucedidas","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.dtu":["Azure SQL · DTU","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.cpu":["Azure SQL · CPU","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.data.io":["Azure SQL · Data IO","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.log.io":["Azure SQL · Log IO","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.storage":["Azure SQL · Espaço utilizado","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.storage.limite":["Azure SQL · Limite de espaço","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.sessoes":["Azure SQL · Sessões","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.sessoes.total":["Azure SQL · Sessões totais","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.workers":["Azure SQL · Workers","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.sql.pool.dtu":["Azure SQL · DTU","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.web.pedidos":["Azure WEB · Requisições","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.web.http5xx":["Azure WEB · HTTP 5xx","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.web.cpu":["Azure WEB · Tempo de CPU","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.web.memoria":["Azure WEB · Memória média","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.web.rede.rx":["Azure WEB · Rede recebida","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.web.rede.tx":["Azure WEB · Rede enviada","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.web.funcoes":["Azure WEB · Execuções de funções","ID ARM do recurso",null,null,"NGS_CRED_AZUREAPP"],
    "azure.vm.estado":["Azure VM · Estado de energia","ID ARM da VM",null,null,"NGS_CRED_AZUREAPP"],
    "gcp.compute.cpu":["Google Cloud COMPUTE · CPU","ID do projeto",null,"ID numérico da instância GCE","NGS_CRED_GCPSVC"],
    "gcp.compute.vcpu":["Google Cloud COMPUTE · vCPUs reservadas","ID do projeto",null,"ID numérico da instância GCE","NGS_CRED_GCPSVC"],
    "gcp.compute.rede.rx":["Google Cloud COMPUTE · Rede recebida","ID do projeto",null,"ID numérico da instância GCE","NGS_CRED_GCPSVC"],
    "gcp.compute.rede.tx":["Google Cloud COMPUTE · Rede enviada","ID do projeto",null,"ID numérico da instância GCE","NGS_CRED_GCPSVC"],
    "gcp.sql.cpu":["Google Cloud SQL · CPU","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.memoria":["Google Cloud SQL · Memória","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.memoria.bytes":["Google Cloud SQL · Memória total usada","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.disco":["Google Cloud SQL · Disco","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.disco.bytes":["Google Cloud SQL · Disco usado","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.disco.limite":["Google Cloud SQL · Limite do disco","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.conexoes":["Google Cloud SQL · Conexões","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.rede.rx":["Google Cloud SQL · Rede recebida","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.rede.tx":["Google Cloud SQL · Rede enviada","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.disco.iops.rx":["Google Cloud SQL · Operações leitura","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.disco.iops.tx":["Google Cloud SQL · Operações escrita","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "gcp.sql.estado":["Google Cloud SQL · Em execução","ID do projeto",null,"ID do banco project:instância","NGS_CRED_GCPSVC"],
    "google.oauth":["Google Cloud Monitoring · OAuth2", "ID do projeto", null, "Filtro metric.type = \"...\" e recurso", "NGS_CRED_GCP"],
    "aws.cloudwatch":["AWS CloudWatch · GetMetricData (CLI v2)", "Região AWS", null, "Namespace|Métrica|Estatística|Segundos|Dimensão=valor;...", "NGS_CRED_AWS"],
    "aws.ec2.cpu":["AWS EC2 · CPU","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ec2.creditos":["AWS EC2 · Créditos CPU","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ec2.rede.rx":["AWS EC2 · Rede recebida","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ec2.rede.tx":["AWS EC2 · Rede enviada","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ec2.disco.rx":["AWS EC2 · Instance-store leitura","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ec2.disco.tx":["AWS EC2 · Instance-store escrita","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ec2.estado":["AWS EC2 · Falha de status","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ec2.estado.instancia":["AWS EC2 · Falha da instância","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ec2.estado.sistema":["AWS EC2 · Falha do sistema","Região AWS",null,"ID da instância i-…","NGS_CRED_AWS"],
    "aws.ebs.leitura":["AWS EBS · Leitura","Região AWS",null,"ID do volume vol-…","NGS_CRED_AWS"],
    "aws.ebs.escrita":["AWS EBS · Escrita","Região AWS",null,"ID do volume vol-…","NGS_CRED_AWS"],
    "aws.ebs.operacoes.leitura":["AWS EBS · Operações leitura","Região AWS",null,"ID do volume vol-…","NGS_CRED_AWS"],
    "aws.ebs.operacoes.escrita":["AWS EBS · Operações escrita","Região AWS",null,"ID do volume vol-…","NGS_CRED_AWS"],
    "aws.ebs.fila":["AWS EBS · Fila","Região AWS",null,"ID do volume vol-…","NGS_CRED_AWS"],
    "aws.ebs.burst":["AWS EBS · Créditos burst","Região AWS",null,"ID do volume vol-…","NGS_CRED_AWS"],
    "aws.rds.cpu":["AWS RDS · CPU","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.conexoes":["AWS RDS · Conexões","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.armazenamento":["AWS RDS · Armazenamento livre","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.memoria":["AWS RDS · Memória livre","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.swap":["AWS RDS · Swap","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.fila":["AWS RDS · Fila de disco","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.iops.leitura":["AWS RDS · IOPS leitura","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.iops.escrita":["AWS RDS · IOPS escrita","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.latencia.leitura":["AWS RDS · Latência leitura","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.latencia.escrita":["AWS RDS · Latência escrita","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.throughput.leitura":["AWS RDS · Throughput leitura","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.throughput.escrita":["AWS RDS · Throughput escrita","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.rede.rx":["AWS RDS · Rede recebida","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.rede.tx":["AWS RDS · Rede enviada","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.replica":["AWS RDS · Atraso de réplica","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.creditos":["AWS RDS · Créditos CPU","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.rds.binlog":["AWS RDS · Uso do binlog","Região AWS",null,"Identificador da instância RDS","NGS_CRED_AWS"],
    "aws.cache.cpu":["AWS CACHE · CPU","Região AWS",null,"ID do cluster|ID do nó (0001)","NGS_CRED_AWS"],
    "aws.cache.engine.cpu":["AWS CACHE · CPU do engine","Região AWS",null,"ID do cluster|ID do nó (0001)","NGS_CRED_AWS"],
    "aws.cache.memoria":["AWS CACHE · Memória livre","Região AWS",null,"ID do cluster|ID do nó (0001)","NGS_CRED_AWS"],
    "aws.cache.conexoes":["AWS CACHE · Conexões","Região AWS",null,"ID do cluster|ID do nó (0001)","NGS_CRED_AWS"],
    "aws.cache.evictions":["AWS CACHE · Evictions","Região AWS",null,"ID do cluster|ID do nó (0001)","NGS_CRED_AWS"],
    "aws.elb.saudaveis":["AWS ELB · Hosts íntegros","Região AWS",null,"Nome do Classic Load Balancer","NGS_CRED_AWS"],
    "aws.elb.falhos":["AWS ELB · Hosts falhos","Região AWS",null,"Nome do Classic Load Balancer","NGS_CRED_AWS"],
    "aws.elb.pedidos":["AWS ELB · Requisições","Região AWS",null,"Nome do Classic Load Balancer","NGS_CRED_AWS"],
    "aws.elb.latencia":["AWS ELB · Latência","Região AWS",null,"Nome do Classic Load Balancer","NGS_CRED_AWS"],
    "aws.elb.http5xx":["AWS ELB · HTTP 5xx","Região AWS",null,"Nome do Classic Load Balancer","NGS_CRED_AWS"],
    "aws.elb.conexoes.erros":["AWS ELB · Erros de conexão","Região AWS",null,"Nome do Classic Load Balancer","NGS_CRED_AWS"],
    "aws.alb.pedidos":["AWS ALB · Requisições","Região AWS",null,"app/nome/id","NGS_CRED_AWS"],
    "aws.alb.latencia.p95":["AWS ALB · Latência p95","Região AWS",null,"app/nome/id","NGS_CRED_AWS"],
    "aws.alb.http5xx":["AWS ALB · HTTP 5xx do ALB","Região AWS",null,"app/nome/id","NGS_CRED_AWS"],
    "aws.alb.bytes":["AWS ALB · Bytes processados","Região AWS",null,"app/nome/id","NGS_CRED_AWS"],
    "aws.alb.conexoes":["AWS ALB · Conexões ativas","Região AWS",null,"app/nome/id","NGS_CRED_AWS"],
    "aws.alb.target.saudaveis":["AWS ALB.TARGET · Hosts íntegros","Região AWS",null,"app/nome/id|targetgroup/nome/id","NGS_CRED_AWS"],
    "aws.alb.target.falhos":["AWS ALB.TARGET · Hosts falhos","Região AWS",null,"app/nome/id|targetgroup/nome/id","NGS_CRED_AWS"],
    "aws.alb.target.http5xx":["AWS ALB.TARGET · HTTP 5xx do destino","Região AWS",null,"app/nome/id|targetgroup/nome/id","NGS_CRED_AWS"],
    "aws.alb.target.latencia":["AWS ALB.TARGET · Latência do destino","Região AWS",null,"app/nome/id|targetgroup/nome/id","NGS_CRED_AWS"],
    "aws.nlb.fluxos":["AWS NLB · Fluxos ativos","Região AWS",null,"net/nome/id","NGS_CRED_AWS"],
    "aws.nlb.fluxos.novos":["AWS NLB · Novos fluxos","Região AWS",null,"net/nome/id","NGS_CRED_AWS"],
    "aws.nlb.bytes":["AWS NLB · Bytes processados","Região AWS",null,"net/nome/id","NGS_CRED_AWS"],
    "aws.nlb.reset":["AWS NLB · Resets TCP pelo NLB","Região AWS",null,"net/nome/id","NGS_CRED_AWS"],
    "aws.nlb.target.saudaveis":["AWS NLB.TARGET · Hosts íntegros","Região AWS",null,"net/nome/id|targetgroup/nome/id","NGS_CRED_AWS"],
    "aws.nlb.target.falhos":["AWS NLB.TARGET · Hosts falhos","Região AWS",null,"net/nome/id|targetgroup/nome/id","NGS_CRED_AWS"],
    "aws.sqs.visiveis":["AWS SQS · Mensagens disponíveis","Região AWS",null,"Nome da fila SQS","NGS_CRED_AWS"],
    "aws.sqs.inflight":["AWS SQS · Em processamento","Região AWS",null,"Nome da fila SQS","NGS_CRED_AWS"],
    "aws.sqs.atrasadas":["AWS SQS · Atrasadas","Região AWS",null,"Nome da fila SQS","NGS_CRED_AWS"],
    "aws.sqs.idade":["AWS SQS · Idade da mais antiga","Região AWS",null,"Nome da fila SQS","NGS_CRED_AWS"],
    "aws.sqs.enviadas":["AWS SQS · Enviadas","Região AWS",null,"Nome da fila SQS","NGS_CRED_AWS"],
    "aws.sqs.recebidas":["AWS SQS · Recebidas","Região AWS",null,"Nome da fila SQS","NGS_CRED_AWS"],
    "aws.sqs.excluidas":["AWS SQS · Excluídas","Região AWS",null,"Nome da fila SQS","NGS_CRED_AWS"],
    "aws.sns.publicadas":["AWS SNS · Publicadas","Região AWS",null,"Nome do tópico SNS","NGS_CRED_AWS"],
    "aws.sns.entregues":["AWS SNS · Entregues","Região AWS",null,"Nome do tópico SNS","NGS_CRED_AWS"],
    "aws.sns.falhas":["AWS SNS · Falhas de entrega","Região AWS",null,"Nome do tópico SNS","NGS_CRED_AWS"],
    "aws.lambda.invocacoes":["AWS LAMBDA · Invocações","Região AWS",null,"Nome da função Lambda","NGS_CRED_AWS"],
    "aws.lambda.erros":["AWS LAMBDA · Erros","Região AWS",null,"Nome da função Lambda","NGS_CRED_AWS"],
    "aws.lambda.throttles":["AWS LAMBDA · Throttles","Região AWS",null,"Nome da função Lambda","NGS_CRED_AWS"],
    "aws.lambda.duracao.p95":["AWS LAMBDA · Duração p95","Região AWS",null,"Nome da função Lambda","NGS_CRED_AWS"],
    "aws.lambda.concorrencia":["AWS LAMBDA · Concorrência","Região AWS",null,"Nome da função Lambda","NGS_CRED_AWS"],
    "aws.alarm":["AWS · Estado do alarme","Região AWS",null,"Nome exato do alarme","NGS_CRED_AWS"],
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
    "imaps.login.oauth":["IMAPS OAuth2 · tempo de login", "Nome no certificado", 993, "Usuário", "NGS_CRED_MAILOAUTH_CAIXA"],
    "imaps.mensagens":["IMAPS · mensagens na INBOX", "Nome no certificado", 993, "Usuário", "NGS_CRED_EMAIL"],
    "imaps.mensagens.oauth":["IMAPS OAuth2 · mensagens na INBOX", "Nome no certificado", 993, "Usuário", "NGS_CRED_MAILOAUTH_CAIXA"],
    "imaps.naolidas":["IMAPS · mensagens não lidas", "Nome no certificado", 993, "Usuário", "NGS_CRED_EMAIL"],
    "imaps.naolidas.oauth":["IMAPS OAuth2 · mensagens não lidas", "Nome no certificado", 993, "Usuário", "NGS_CRED_MAILOAUTH_CAIXA"],
    "pop3s.login":["POP3S · tempo de login", "Nome no certificado", 995, "Usuário", "NGS_CRED_EMAIL"],
    "pop3s.login.oauth":["POP3S OAuth2 · tempo de login", "Nome no certificado", 995, "Usuário", "NGS_CRED_MAILOAUTH_CAIXA"],
    "pop3s.mensagens":["POP3S · mensagens na caixa", "Nome no certificado", 995, "Usuário", "NGS_CRED_EMAIL"],
    "pop3s.mensagens.oauth":["POP3S OAuth2 · mensagens na caixa", "Nome no certificado", 995, "Usuário", "NGS_CRED_MAILOAUTH_CAIXA"],
    "pop3s.bytes":["POP3S · tamanho da caixa", "Nome no certificado", 995, "Usuário", "NGS_CRED_EMAIL"],
    "pop3s.bytes.oauth":["POP3S OAuth2 · tamanho da caixa", "Nome no certificado", 995, "Usuário", "NGS_CRED_MAILOAUTH_CAIXA"],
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
    "mqtt.valor":["MQTT · Valor numérico recebido", "Servidor TLS", 8883, "Tópico exato", "NGS_CRED_MQTTDATA_BROKER"],
    "mqtt.json":["MQTT · Valor de JSON", "Servidor TLS", 8883, "Tópico|/caminho JSON", "NGS_CRED_MQTTDATA_BROKER"],
    "mqtt.mensagens":["MQTT · Mensagens em 5 s", "Servidor TLS", 8883, "Tópicos separados por vírgula", "NGS_CRED_MQTTDATA_BROKER"],
    "mqtt.bytes":["MQTT · Bytes de payload em 5 s", "Servidor TLS", 8883, "Tópicos separados por vírgula", "NGS_CRED_MQTTDATA_BROKER"],
    "mqtt.topicos":["MQTT · Tópicos ativos em 5 s", "Servidor TLS", 8883, "Tópicos separados por vírgula", "NGS_CRED_MQTTDATA_BROKER"],
    "mqtt.roundtrip":["MQTT · Eco de publicação", "Servidor TLS", 8883, "ngs/teste/nome", "NGS_CRED_MQTTDATA_BROKER"],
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
    'formula.valor':['Fórmula · Valor calculado',null,null,'Expressão (ex.: valor(rx)+valor(tx))'],
    'formula.estado':['Fórmula · Estado operacional',null,null,'Expressão lógica (ex.: ou(ok(link1),ok(link2)))'],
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
  function eFormula(s){return s.tipo==='formula.valor'||s.tipo==='formula.estado';}
  function referenciasFormula(s){
    return eFormula(s)?[...(s.campo||'').matchAll(/\b(?:valor|ok) *\( *([a-zA-Z0-9._-]{1,96}) *\)/g)].map(r=>r[1]):[];
  }
  function renomearFormula(s,antes,depois){
    return (s.campo||'').replace(/(\b(?:valor|ok) *\( *)([a-zA-Z0-9._-]{1,96})( *\))/g,
      (original,inicio,referencia,fim)=>referencia===antes?inicio+depois+fim:original);
  }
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
        if(plano.sensores.some(y=>y.depende===s.id || y.tipo==='servico.composto' && (y.campo||'').split(',').map(k=>k.trim()).includes(s.id) || referenciasFormula(y).includes(s.id))) return avisoPlano('Remova primeiro a dependência de '+s.id+'.');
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
      if(f.elements.campo) f.elements.campo.maxLength=eFormula({tipo})?1024:256;
      if(eFormula({tipo})){
        const ajuda=document.createElement('small');
        ajuda.textContent='Use valor(ID), ok(ID), + - * / %, min, max, media, soma, porcentagem, e, ou, nao, se. Só sensores anteriores; decimal com ponto. Dados ausentes não viram zero.';
        $('pEspecifico').append(ajuda);
      }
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
      if(novo.tipo==='script.valor'||novo.tipo==='script.estado'){
        if(!/^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/.test(novo.alvo||'')||!/^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/.test(novo.campo||''))
          return avisoPlano('Informe o ID do script autorizado localmente e o ID do canal.');
        if(novo.tipo==='script.estado'&&(novo.fator!==undefined&&novo.fator!==1||novo.min!==undefined||novo.max!==undefined||novo.unidade&&novo.unidade!=='estado'))
          return avisoPlano('Estado: fator 1, sem limites numéricos; unidade vazia ou estado.');
      }
      if(novo.tipo==="aws.alarm"&&(novo.fator!==undefined&&novo.fator!==1||novo.min!==undefined||novo.max!==undefined||novo.unidade&&novo.unidade!=="estado"))
        return avisoPlano("Alarme AWS: fator 1, sem limites numéricos; unidade vazia ou estado.");
      if(eFormula(novo)){
        const anteriores=new Set(plano.sensores.slice(0,i<0?undefined:i).map(s=>s.id));
        const refs=referenciasFormula(novo);
        if(!refs.length||refs.some(ref=>!anteriores.has(ref)))return avisoPlano('A fórmula precisa referenciar sensores anteriores do mesmo plano.');
        if(novo.tipo==='formula.estado'&&(novo.fator!==undefined&&novo.fator!==1||novo.min!==undefined||novo.max!==undefined||novo.unidade&&novo.unidade!=='estado'))
          return avisoPlano('Estado: fator 1, sem limites numéricos; unidade vazia ou estado.');
      }
      if(i>=0&&plano.sensores.some(s=>s!==m&&eFormula(s)&&renomearFormula(s,m.id,id).length>1024))
        return avisoPlano('O novo ID faria uma fórmula ultrapassar 1024 caracteres.');
      if(i<0) plano.sensores.push(novo);
      else {
        plano.sensores[i]=novo;
        for(const s of plano.sensores) {
          if(s.depende===m.id) s.depende=id;
          if(s.tipo==='servico.composto' && s.campo)s.campo=s.campo.split(',').map(k=>k.trim()===m.id?id:k.trim()).join(',');
          if(eFormula(s))s.campo=renomearFormula(s,m.id,id);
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
