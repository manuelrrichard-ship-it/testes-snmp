# Cobertura funcional atual do Netgatewaysaver

Inventário extraído das definições de código. Algumas medições aparecem nas duas interfaces. Opções configuráveis não implicam compatibilidade comprovada com equipamentos. A meta é avaliar funcionalidades do PRTG por famílias.

| Família | Já disponível | Lacuna |
|---|---|---|
| Central e sondas | Coleta contínua, serviço Windows, eleição de titular, fila, supervisão de nós e seleção do banco primário, distribuição e histórico de planos por POP, revisão aplicada, provisionamento Windows por WinRM HTTPS/Kerberos com pré-validação do banco, atualização assistida sequencial com backup, rollback e validação do sinal | Operação do cluster PostgreSQL externa, provisionamento fora de domínios Windows, gestão central de credenciais e atualização desassistida ainda pendentes |
| Descoberta | Modelos recorrentes dos ativos registrados, MIBs numéricas, índices via WALK, agrupamento simultâneo de OIDs SNMPv2c/v3, descoberta manual e recorrente de sub-redes privadas, registro de hosts novos/ausentes e inclusão revisada no plano | Identificação baseada no sysObjectID e aplicação de modelos autorizados com OIDs confirmados; falta catálogo completo de modelos e interpretação integral de MIBs |
| Infraestrutura | SNMP v1/v2c/v3 nas sondas, ICMP, TCP, DNS, storage, CPU, processos, serviços, VMware, Hyper-V, Proxmox, Redfish, Modbus TCP leitura, UPS-MIB, ENTITY-SENSOR, HOST-RESOURCES, SSH Linux autenticado, CIM Windows remoto por TLS, ODBC, PostgreSQL, Kubernetes, Azure e Google Cloud com OAuth2, gateway AWS e CloudWatch via AWS CLI oficial | Catálogo específico Cisco (incluindo ENTITY-SENSOR dBm/dB), Huawei, Juniper, Gutor, MikroTik, APC e Eaton; faltam mais conectores especializados e abrangência das métricas remotas, renovação de credenciais AWS via IAM/STS e conectores específicos de serviços cloud |
| Aplicações | HTTP(S), TLS, DNS TCP, FTP explícito TLS, MQTT TLS, saudação SSH, sequência de GETs, IMAPS/POP3S autenticados, LDAPS, Redis TLS, RabbitMQ, Elasticsearch, NATS, Docker HTTP API, SIP, QoS UDP, RTP janela passiva, MOS G.711 estimado, RTCP SR/RR e XR com métricas reportadas, transação SMTP/IMAPS, JSON, comparação SNMP textual, push numérico | Autenticação OAuth2 para e-mail, chamada SIP de teste, SRTCP e atraso unidirecional, mais comandos de monitoramento SSH, MQTT de dados e outros protocolos |
| Alertas | Limites, dependências, manutenção, atraso, repetição, soma, variação, incidentes, rotas por origem/equipe/gravidade, agenda semanal e SMTP separado por equipe | Calendário de exceções/feriados, rodízio automático por pessoa e gestão de rotas na interface |
| Relatórios | SLA e cobertura, PDF, JSON e CSV, meta de SLA, painéis, histórico, P95, editor por sensor/POP com exportação CSV/JSON/HTML e projeção linear condicionada e projeção sazonal diária/semanal com agregação horária PostgreSQL e validação cronológica | Editor PDF nativo com layout configurável por blocos; falta editor livre por arrastar e soltar, agregações de longo prazo pré-calculadas e previsão probabilística |
| Web e API | Portal leitura/operação/administração, SSO Windows opcional, entrada externa, auditoria, publicação, histórico e restauração de planos por POP, introspecção OAuth2, login interativo Code+PKCE na central com IdP e regras por identidade/grupo, POP e sensor | Login federado nativo desktop/MAUI, LDAP/SAML nativos (federação via IdP), CRUD remoto integral e escopos múltiplos |
| Móvel | Painel web instalável, código MAUI Android/iOS com consulta do POP ou central (chaves e tokens federados), avisos via ntfy, roteiro de homologação | Validação física Android/iOS, assinatura/app stores, push nativo direto |
| Interoperabilidade | Revisão estática dos IDs, referências e rotas | Sem compilação, homologação de carga, execução em Windows ou testes com equipamentos reais |

Referência geral oficial: https://www.paessler.com/manuals/prtg (catálogo e capítulos de monitoramento). A implementação tem interface própria e não utiliza ativos visuais do PRTG.

## Plano de coleta — 255 opções

| ID | Medição |
|---|---|
| apc.bateria.autonomia | APC · Autonomia restante |
| apc.bateria.carga | APC · Carga da bateria |
| apc.bateria.substituicao | APC · Indicador de troca da bateria (1/2) |
| apc.bateria.temperatura | APC · Temperatura interna UPS |
| apc.entrada.tensao | APC · Tensão de entrada |
| apc.saida.carga | APC · Carga da saída |
| arquivo.idade | Arquivo · idade em horas |
| arquivo.json | Integração local · canal JSON |
| arquivo.tamanho | Arquivo · tamanho |
| aws.cloudwatch | AWS CloudWatch · GetMetricData (CLI v2) |
| aws.gateway | CloudWatch · via gateway |
| azure.metrica | Azure Monitor · métrica |
| azure.oauth | Azure Monitor · OAuth2 |
| backup.idade | Backup · horas desde o último arquivo não vazio |
| certificado | Validade do certificado |
| cim.cpu | Windows remoto · CPU em uso |
| cim.disco | Windows remoto · ocupação de volume |
| cim.disco.escrita | Windows remoto · gravação de disco |
| cim.disco.leitura | Windows remoto · leitura de disco |
| cim.filacpu | Windows remoto · fila de CPU |
| cim.filadisco | Windows remoto · fila de disco |
| cim.memoria | Windows remoto · memória utilizada |
| cim.processos | Windows remoto · processos |
| cim.servico | Windows remoto · serviço Windows |
| cim.uptime | Windows remoto · tempo ligado |
| cisco.cpu.5min | Cisco · CPU média 5 min |
| cisco.entity.sensor | Cisco · Sensor físico (dBm/dB/temperatura/etc.) |
| cpu | CPU |
| disco | Disco |
| dns | Resolução DNS |
| dns.registros | DNS TCP · quantidade de respostas |
| dns.tcp | DNS TCP · tempo de consulta |
| dns.ttl | DNS TCP · menor TTL |
| docker.containers | Docker · contêineres em execução |
| docker.estado | Docker · estado local |
| docker.imagens | Docker · imagens |
| docker.parados | Docker · contêineres parados |
| eaton.bateria.autonomia | Eaton · Autonomia restante |
| eaton.bateria.carga | Eaton · Carga da bateria |
| eaton.bateria.corrente | Eaton · Corrente da bateria |
| eaton.bateria.tensao | Eaton · Tensão da bateria |
| eaton.entrada.frequencia | Eaton · Frequência da entrada |
| eaton.saida.carga | Eaton · Carga da saída |
| elastic.nos | Elasticsearch · nós |
| elastic.saude | Elasticsearch · saúde do cluster |
| elastic.shards | Elasticsearch · shards não alocados |
| email.transacao | E-mail · SMTP STARTTLS e entrega IMAPS |
| entity.sensor | Sensor físico ENTITY-SENSOR · escala automática |
| externo.push | Entrada HTTPS · scripts e integrações |
| ftps.login | FTP · login e PWD sobre TLS |
| ftps.tls | FTP · negociação TLS explícita |
| google.metrica | Google Cloud · série numérica |
| google.oauth | Google Cloud Monitoring · OAuth2 |
| gutor.bateria.carga | Gutor · carga calculada da bateria |
| gutor.bateria.corrente | Gutor · corrente de bateria |
| gutor.bateria.tensao | Gutor · tensão DC de bateria |
| gutor.entrada.tensao | Gutor · tensão AC por fase |
| gutor.retificador.corrente | Gutor · corrente DC dos módulos |
| gutor.retificador.estado | Gutor · modo do retificador |
| host.cpu.snmp | CPU SNMP por índice |
| host.storage.bytes | Armazenamento SNMP · bytes utilizados |
| host.storage.percentual | Armazenamento SNMP · utilização |
| https | Serviço HTTPS |
| huawei.cpu | Huawei · CPU por entidade |
| huawei.memoria | Huawei · memória por entidade |
| hyperv | Estado Hyper-V |
| hyperv.checkpoints | Hyper-V · pontos de verificação |
| hyperv.cpu | Hyper-V · CPU da máquina virtual |
| hyperv.ligadas | Hyper-V · VMs ligadas |
| hyperv.memoria | Hyper-V · memória atribuída |
| hyperv.pausadas | Hyper-V · VMs pausadas |
| hyperv.replica | Hyper-V · réplicas com problemas |
| imaps | IMAPS · tempo até a saudação |
| imaps.login | IMAPS · tempo de login |
| imaps.mensagens | IMAPS · mensagens na INBOX |
| imaps.naolidas | IMAPS · mensagens não lidas |
| interface.rx | Interface · recepção |
| interface.tx | Interface · envio |
| jitter | Variação de latência |
| juniper.buffer | Juniper · buffer por componente |
| juniper.cpu | Juniper · CPU por componente |
| juniper.temperatura | Juniper · temperatura por componente |
| kubernetes.falhos | Kubernetes · pods com falha |
| kubernetes.jobs | Kubernetes · falhas do Job |
| kubernetes.node | Kubernetes · nó pronto |
| kubernetes.pendentes | Kubernetes · pods pendentes |
| kubernetes.pod | Kubernetes · pod pronto |
| kubernetes.reinicios | Kubernetes · reinícios no pod |
| kubernetes.replicas | Kubernetes · réplicas prontas |
| ldaps.bind | LDAPS · autenticação LDAPv3 |
| ldaps.root | LDAPS · leitura RootDSE |
| linux.arquivos | Linux · descritores em uso |
| linux.carga | Linux · carga média |
| linux.processos | Linux · processos |
| linux.raid | Linux · membros ausentes do RAID |
| linux.swap | Linux · swap |
| linux.temperatura | Linux · temperatura |
| memoria | Memória |
| mikrotik.cpu.temperatura | MikroTik · Temperatura CPU |
| mikrotik.fan1 | MikroTik · Ventilador 1 |
| mikrotik.fan2 | MikroTik · Ventilador 2 |
| mikrotik.gauge | MikroTik · Sensor de saúde por índice |
| mikrotik.placa.temperatura | MikroTik · Temperatura da placa |
| mikrotik.temperatura | MikroTik · Temperatura geral |
| mikrotik.tensao | MikroTik · Tensão de alimentação |
| modbus.leitura | CLP / Modbus TCP · leitura personalizada |
| mqtt.ping | MQTT · PINGRESP sobre TLS |
| mqtt.tls | MQTT · conexão TLS |
| mysql.ativas | MySQL/MariaDB · conexões ativas visíveis |
| mysql.sessoes | MySQL/MariaDB · conexões visíveis |
| nats.conexoes | NATS · conexões |
| nats.memoria | NATS · memória |
| nats.subscricoes | NATS · inscrições |
| ntp | NTP · desvio do relógio |
| nuvem.json | Métrica de API |
| odbc.tempo | ODBC · tempo de abertura e SELECT 1 |
| oracle.ativas | Oracle · sessões ativas de usuário |
| oracle.sessoes | Oracle · sessões de usuário |
| oracle.tempo | Oracle · tempo de abertura e SELECT 1 |
| pasta.quantidade | Pasta · número de arquivos |
| perda | Perda ICMP |
| ping | Latência ICMP |
| pop3s | POP3S · tempo até a saudação |
| pop3s.bytes | POP3S · tamanho da caixa |
| pop3s.login | POP3S · tempo de login |
| pop3s.mensagens | POP3S · mensagens na caixa |
| postgres.ativas | PostgreSQL · sessões em atividade |
| postgres.atraso | PostgreSQL · maior diferença de replay em bytes |
| postgres.bloqueios | PostgreSQL · bloqueios em espera |
| postgres.conexoes | PostgreSQL · conexões |
| postgres.deadlocks | PostgreSQL · deadlocks acumulados |
| postgres.ociosas | PostgreSQL · transações ociosas |
| postgres.recuperacao | PostgreSQL · em recuperação |
| postgres.replicas | PostgreSQL · réplicas em streaming |
| postgres.rollback | PostgreSQL · rollbacks acumulados |
| postgres.slots | PostgreSQL · slots inativos |
| postgres.tamanho | PostgreSQL · tamanho |
| postgres.temporarios | PostgreSQL · bytes temporários acumulados |
| postgres.transacao | PostgreSQL · idade da transação mais antiga |
| postgresql | Consulta PostgreSQL |
| processo | Processo local |
| processo.memoria | Processo · memória física |
| processo.threads | Processo · threads |
| prometheus | Prometheus · consulta instantânea |
| proxmox.no.cpu | Proxmox · CPU do nó |
| proxmox.no.memoria | Proxmox · memória do nó |
| proxmox.no.raiz | Proxmox · disco raiz do nó |
| proxmox.no.swap | Proxmox · swap do nó |
| proxmox.no.uptime | Proxmox · tempo ligado do nó |
| proxmox.storage | Proxmox · ocupação do storage |
| proxmox.vm.cpu | Proxmox · CPU VM ou CT |
| proxmox.vm.estado | Proxmox · estado VM ou CT |
| proxmox.vm.memoria | Proxmox · memória VM ou CT |
| proxmox.vm.uptime | Proxmox · tempo ligado VM ou CT |
| qos.jitter | QoS UDP · variação de latência |
| qos.perda | QoS UDP · perda |
| qos.pico | QoS UDP · pico de latência |
| qos.rtt | QoS UDP · ida e volta média |
| rabbit.consumidores | RabbitMQ · consumidores |
| rabbit.pendentes | RabbitMQ · não confirmadas |
| rabbit.prontas | RabbitMQ · mensagens prontas |
| redfish.cpu | Redfish · processadores |
| redfish.disco.capacidade | Redfish · capacidade de disco |
| redfish.disco.falha | Redfish · previsão de falha de disco |
| redfish.disco.vida | Redfish · vida restante de disco |
| redfish.energia | Redfish · estado de energia |
| redfish.memoria | Redfish · memória instalada |
| redfish.saude | Redfish · estado de integridade |
| redfish.sensor | Redfish · leitura de sensor |
| redis.chaves | Redis · chaves no banco padrão |
| redis.tls | Redis · PING TLS |
| rtcp.dlsr | RTCP · Tempo desde último SR (não RTT) |
| rtcp.jitter | RTCP · Jitter reportado RR |
| rtcp.perda | RTCP · Perda do último intervalo RR |
| rtcp.perdidos | RTCP · Perdidos acumulados RR (signed) |
| rtcp.xr.atrasoterminal | RTCP · XR · Atraso terminal reportado |
| rtcp.xr.buffer | RTCP · XR · Buffer nominal |
| rtcp.xr.buffermax | RTCP · XR · Buffer máximo |
| rtcp.xr.descarte | RTCP · XR · Descarte no receptor |
| rtcp.xr.intervalo | RTCP · XR · Duração média do intervalo |
| rtcp.xr.moscq | RTCP · XR · MOS-CQ informado |
| rtcp.xr.moslq | RTCP · XR · MOS-LQ informado |
| rtcp.xr.perda | RTCP · XR · Perda desde início |
| rtcp.xr.r | RTCP · XR · R factor |
| rtcp.xr.rajada | RTCP · XR · Duração média da rajada |
| rtcp.xr.rtt | RTCP · XR · RTT reportado |
| rtp.duplicados | RTP · Pacotes duplicados |
| rtp.jitter | RTP · Jitter RFC 3550 |
| rtp.mos | RTP · MOS estimado G.711 |
| rtp.pacotes | RTP · Pacotes recebidos |
| rtp.perda | RTP · Perda por sequência |
| servico.composto | Serviço composto · defina o mínimo em % |
| servico.windows | Serviço Windows |
| sip | Telefonia SIP |
| smtps | SMTPS · tempo até a saudação |
| snmp.texto | SNMP · comparação de texto personalizada |
| snmp.v1 | SNMPv1 · OID numérico |
| snmp.v2c | SNMPv2c · OID numérico |
| snmp.v3 | SNMPv3 numérico |
| sqlserver.esperas | SQL Server · requisições bloqueadas |
| sqlserver.sessoes | SQL Server · sessões de usuários |
| ssh.banner | SSH · saudação |
| ssh.linux.carga | Linux SSH · carga de 1 minuto |
| ssh.linux.cpu | Linux SSH · CPU em uso |
| ssh.linux.disco | Linux SSH · ocupação de disco |
| ssh.linux.fila | Linux SSH · processos executáveis |
| ssh.linux.inodes | Linux SSH · ocupação de inodes |
| ssh.linux.memoria | Linux SSH · memória utilizada |
| ssh.linux.processos | Linux SSH · total de processos |
| ssh.linux.servico | Linux SSH · serviço systemd |
| ssh.linux.swap | Linux SSH · swap utilizado |
| ssh.linux.uptime | Linux SSH · tempo ligado |
| storage.discos | Windows · discos físicos sem integridade confirmada |
| storage.pools | Windows · pools de armazenamento sem integridade confirmada |
| storage.virtuais | Windows · discos virtuais sem integridade confirmada |
| storage.volumes | Windows · volumes sem integridade confirmada |
| tcp | Porta TCP |
| tcp.estabelecidas | TCP · conexões estabelecidas |
| ups.alarmes | UPS · Alarmes ativos |
| ups.autonomia | UPS · Autonomia restante |
| ups.bateria.carga | UPS · Carga da bateria |
| ups.bateria.corrente | UPS · Corrente da bateria |
| ups.bateria.estado | UPS · Estado da bateria |
| ups.bateria.segundos | UPS · Tempo em bateria |
| ups.bateria.temperatura | UPS · Temperatura da bateria |
| ups.bateria.tensao | UPS · Tensão da bateria |
| ups.entrada.corrente | UPS · Corrente de entrada |
| ups.entrada.frequencia | UPS · Frequência de entrada |
| ups.entrada.potencia | UPS · Potência de entrada |
| ups.entrada.tensao | UPS · Tensão de entrada |
| ups.saida.carga | UPS · Carga da saída |
| ups.saida.corrente | UPS · Corrente de saída |
| ups.saida.fonte | UPS · Fonte da saída |
| ups.saida.frequencia | UPS · Frequência de saída |
| ups.saida.potencia | UPS · Potência de saída |
| ups.saida.tensao | UPS · Tensão de saída |
| uptime | Tempo ligado |
| vmware | Estado VMware |
| vmware.cpu | vCenter · vCPUs configuradas |
| vmware.datastore | vCenter · ocupação do datastore |
| vmware.memoria | vCenter · memória configurada |
| web.bytes | Web · tamanho da resposta |
| web.conteudo | HTTPS · texto esperado |
| web.expressao | Web · expressão regular |
| web.status | Web · código de resposta |
| web.transacao | HTTPS · sequência de páginas |
| windows.disco.fila | Windows · fila total de disco |
| windows.escrita | Windows · gravação de disco |
| windows.eventos | Windows · erros e críticos da última hora |
| windows.fila | Windows · fila de CPU |
| windows.iops | Windows · operações de disco |
| windows.leitura | Windows · leitura de disco |
| windows.paginacao | Windows · uso do arquivo de paginação |
| windows.processos | Windows · total de processos |
| windows.smb | Windows · sessões SMB |

## Catálogo NOC — 40 opções

| ID | Medição |
|---|---|
| ambient.door | Estado da porta do rack |
| ambient.humidity | Umidade relativa |
| bgp.peer | Sessão BGP |
| dns.query | Consulta DNS |
| fan.status | Ventiladores |
| gpon.olt.pon | Estado PON |
| gpon.olt.rx | Potência recebida na OLT |
| gpon.onu.rx | Potência ONU RX |
| gpon.onu.tx | Potência transmitida pela ONU |
| gpon.pon.offline | ONUs desconectadas |
| gpon.pon.online | ONUs conectadas |
| http.response | HTTP/HTTPS |
| https.response | HTTPS |
| icmp.ping | Ping |
| optical.ber | BER |
| optical.bias | Corrente do laser |
| optical.fec | Erros corrigidos por FEC |
| optical.osnr | OSNR |
| optical.postber | BER após FEC |
| optical.q | Fator Q |
| optical.rx | Potência óptica RX |
| optical.temperature | Temperatura do transceptor |
| optical.tx | Potência óptica TX |
| optical.voltage | Tensão do transceptor |
| ospf.neighbor | Vizinho OSPF |
| power.battery | Carga da bateria |
| power.current | Corrente de alimentação |
| power.runtime | Autonomia estimada |
| power.supply | Fonte de alimentação |
| power.voltage | Tensão de alimentação |
| snmp.cpu | CPU |
| snmp.disk | Disco e armazenamento |
| snmp.interface.rx | Entrada de interface |
| snmp.interface.status | Estado da interface |
| snmp.interface.tx | Saída de interface |
| snmp.memory | Memória |
| snmp.numeric | OID numérico |
| snmp.temperature | Temperatura |
| snmp.uptime | Tempo ligado do agente |
| tcp.port | Porta TCP |
