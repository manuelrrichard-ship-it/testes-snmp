# Cobertura de monitoramento da Preview 43

Este inventário foi extraído das definições do projeto. Um tipo pode existir em mais de uma interface. Cada linha indica uma opção configurável, sem certificar a interoperabilidade de um fabricante.

| Área | Disponível no código | Limite conhecido |
|---|---|---|
| Central e sondas | Serviço Windows, eleição de titular, estado atual, histórico e fila local do POP | PostgreSQL compartilhado. Não replica banco, filas locais ou certificados. |
| Descoberta | Modelos para inventário conhecido, ping, uptime, estado e tráfego SNMP | A descoberta recorrente não cadastra automaticamente novos hosts em sub-redes. |
| SNMP | OIDs numéricos, estados e contadores | Importação de MIBs ASN.1 e perfis universais de fabricantes pendentes. |
| Alertas | Manutenção recorrente, repetição, escalonamento e recuperação no POP | Não há escala completa de plantão com rodízio de pessoas. |
| Relatórios | Períodos civis em UTC, CSV, JSON, PDF diário e resumo por correio | Agendamento por plano. Sem editor completo de relatórios. |
| Visualização | Painéis compartilhados de sensores, curvas, rotação e alerta de desvio | Desvio visual robusto sem modelo sazonal. |
| Integrações | API HTTPS de consulta, atualização de políticas, transições de incidentes e entrada numérica | Sem administração integral da instalação. As chaves não substituem a integração LDAP, AD ou SSO, ainda pendente. |
| Automação | Valores produzidos por scripts externos e recebidos via HTTPS | O servidor não executa arquivos enviados. |
| Nuvem e virtualização | Integração por séries e endpoints específicos com tokens fornecidos pelo operador | AWS depende de gateway. Faltam autenticação nativa e cobertura ampla dos recursos de nuvem. |
| Bancos e voz | Métricas PostgreSQL, SIP, ping, perda e jitter ICMP | Permanecem pendentes conectores específicos para outros bancos e medições RTP, MOS e QoS entre sondas. |
| Aplicativos | Painel web de plantão | Aplicativos nativos e push em segundo plano pendentes. |
| Homologação | Verificação estática de referências e sintaxe | Sem compilação, validação de carga, execução no Windows ou validação com dispositivos reais nesta entrega. |

A lista de referência do PRTG e os capítulos sobre descoberta, agendas e cluster foram usados para organizar prioridades. O inventário abaixo descreve apenas o Netgatewaysaver.

- [Catálogo de sensores do PRTG](https://manuals.paessler.com/list_of_available_sensor_types.htm)
- [Descoberta automática](https://www.paessler.com/manuals/prtg/auto-discovery)
- [Agendas](https://manuals.paessler.com/schedules.htm)
- [Cluster](https://www.paessler.com/manuals/prtg/failover_cluster)

## Plano da sonda

| Identificador | Medição |
|---|---|
| `arquivo.idade` | Arquivo · idade em horas |
| `arquivo.tamanho` | Arquivo · tamanho |
| `aws.gateway` | CloudWatch · via gateway |
| `azure.metrica` | Azure Monitor · métrica |
| `backup.idade` | Backup · horas desde o último arquivo não vazio |
| `certificado` | Validade do certificado |
| `cpu` | CPU |
| `disco` | Disco |
| `dns` | Resolução DNS |
| `docker.estado` | Docker · estado local |
| `externo.push` | Entrada HTTPS · scripts e integrações |
| `google.metrica` | Google Cloud · série numérica |
| `https` | Serviço HTTPS |
| `hyperv` | Estado Hyper-V |
| `hyperv.cpu` | Hyper-V · CPU da máquina virtual |
| `hyperv.memoria` | Hyper-V · memória atribuída |
| `interface.rx` | Interface · recepção |
| `interface.tx` | Interface · envio |
| `jitter` | Variação de latência |
| `kubernetes.pod` | Kubernetes · pod pronto |
| `kubernetes.reinicios` | Kubernetes · reinícios no pod |
| `kubernetes.replicas` | Kubernetes · réplicas prontas |
| `linux.arquivos` | Linux · descritores em uso |
| `linux.carga` | Linux · carga média |
| `linux.processos` | Linux · processos |
| `linux.swap` | Linux · swap |
| `linux.temperatura` | Linux · temperatura |
| `memoria` | Memória |
| `ntp` | NTP · desvio do relógio |
| `nuvem.json` | Métrica de API |
| `pasta.quantidade` | Pasta · número de arquivos |
| `perda` | Perda ICMP |
| `ping` | Latência ICMP |
| `postgres.ativas` | PostgreSQL · sessões em atividade |
| `postgres.bloqueios` | PostgreSQL · bloqueios em espera |
| `postgres.conexoes` | PostgreSQL · conexões |
| `postgres.deadlocks` | PostgreSQL · deadlocks acumulados |
| `postgres.ociosas` | PostgreSQL · transações ociosas |
| `postgres.rollback` | PostgreSQL · rollbacks acumulados |
| `postgres.tamanho` | PostgreSQL · tamanho |
| `postgres.temporarios` | PostgreSQL · bytes temporários acumulados |
| `postgres.transacao` | PostgreSQL · idade da transação mais antiga |
| `postgresql` | Consulta PostgreSQL |
| `processo` | Processo local |
| `processo.memoria` | Processo · memória física |
| `processo.threads` | Processo · threads |
| `prometheus` | Prometheus · consulta instantânea |
| `servico.composto` | Serviço composto · defina o mínimo em % |
| `servico.windows` | Serviço Windows |
| `sip` | Telefonia SIP |
| `snmp.v3` | SNMPv3 numérico |
| `tcp` | Porta TCP |
| `tcp.estabelecidas` | TCP · conexões estabelecidas |
| `uptime` | Tempo ligado |
| `vmware` | Estado VMware |
| `web.bytes` | Web · tamanho da resposta |
| `web.conteudo` | HTTPS · texto esperado |
| `web.expressao` | Web · expressão regular |
| `web.status` | Web · código de resposta |
| `windows.disco.fila` | Windows · fila total de disco |
| `windows.eventos` | Windows · erros e críticos da última hora |
| `windows.fila` | Windows · fila de CPU |
| `windows.paginacao` | Windows · uso do arquivo de paginação |
| `windows.processos` | Windows · total de processos |

## Inventário do NOC

| Identificador | Medição |
|---|---|
| `ambient.door` | Estado da porta do rack |
| `ambient.humidity` | Umidade relativa |
| `bgp.peer` | Sessão BGP |
| `dns.query` | Consulta DNS |
| `fan.status` | Ventiladores |
| `gpon.olt.pon` | Estado PON |
| `gpon.olt.rx` | Potência recebida na OLT |
| `gpon.onu.rx` | Potência ONU RX |
| `gpon.onu.tx` | Potência transmitida pela ONU |
| `gpon.pon.offline` | ONUs desconectadas |
| `gpon.pon.online` | ONUs conectadas |
| `http.response` | HTTP/HTTPS |
| `https.response` | HTTPS |
| `icmp.ping` | Ping |
| `optical.ber` | BER |
| `optical.bias` | Corrente do laser |
| `optical.fec` | Erros corrigidos por FEC |
| `optical.osnr` | OSNR |
| `optical.postber` | BER após FEC |
| `optical.q` | Fator Q |
| `optical.rx` | Potência óptica RX |
| `optical.temperature` | Temperatura do transceptor |
| `optical.tx` | Potência óptica TX |
| `optical.voltage` | Tensão do transceptor |
| `ospf.neighbor` | Vizinho OSPF |
| `power.battery` | Carga da bateria |
| `power.current` | Corrente de alimentação |
| `power.runtime` | Autonomia estimada |
| `power.supply` | Fonte de alimentação |
| `power.voltage` | Tensão de alimentação |
| `snmp.cpu` | CPU |
| `snmp.disk` | Disco e armazenamento |
| `snmp.interface.rx` | Entrada de interface |
| `snmp.interface.status` | Estado da interface |
| `snmp.interface.tx` | Saída de interface |
| `snmp.memory` | Memória |
| `snmp.numeric` | OID numérico |
| `snmp.temperature` | Temperatura |
| `snmp.uptime` | Tempo ligado do agente |
| `tcp.port` | Porta TCP |
