# Netgatewaysaver — Arquitetura e engenharia de redes

**Referência do produto:** 4.1.0-preview.127  
**Finalidade:** descrição técnica pública para profissionais de redes, NOC, infraestrutura, segurança, engenharia e integração.

## 1. Escopo e princípios

O Netgatewaysaver é uma plataforma de observabilidade e apoio à engenharia de redes de provedores de Internet (ISPs). Reúne aquisição de telemetria, inventário, análise de topologia, gestão de incidentes, engenharia de backbone, sondas distribuídas e interfaces operacionais. A finalidade é relacionar o comportamento de equipamentos e serviços aos recursos físicos e lógicos que os sustentam, de forma que a operação possa investigar falhas, priorizar atendimento e avaliar capacidade e redundância.

A plataforma distingue três domínios de atuação:

- **Observação:** consulta autorizada aos equipamentos e sistemas, coleta de métricas e recepção de eventos.
- **Análise:** associação de evidências, avaliação de limiares, tendências e simulação matemática de cenários hipotéticos de falha.
- **Mudança assistida:** operação explícita e autorizada de configuração por NETCONF, condicionada às capacidades e à validação do equipamento.

A versão é uma prévia de software. A presença de um componente não implica disponibilidade em todos os hosts ou fabricantes. As referências normativas fundamentam a semântica e as decisões de engenharia, não representam declaração de certificação, homologação ou conformidade integral.

## 2. Arquitetura do sistema

### 2.1 Contexto operacional

```mermaid
flowchart LR
    E["Equipamentos e serviços<br/>Roteadores, switches, OLT, DWDM, servidores"] -->|"Telemetria e eventos"| C["Coleta local ou distribuída"]
    C --> D["Modelos, métricas e histórico"]
    E -->|"Consultas autorizadas"| A["Serviços de engenharia"]
    I["Inventário e dependências"] --> A
    D --> A
    D --> N["NOC, alarmes e incidentes"]
    A --> N
    N --> U["Operação e engenharia"]
    N --> R["Relatórios e notificações"]
    U -->|"Revisão e autorização"| M["Mudança assistida NETCONF"]
    M --> E
```

O diagrama representa fronteiras lógicas, não conexões físicas obrigatórias. O monitoramento local pode funcionar sem banco central em cenários compatíveis; a coleta contínua distribuída emprega serviços de sonda e persistência PostgreSQL.

### 2.2 Perspectivas e responsabilidades

| Camada | Responsabilidade | Motivo arquitetural |
|---|---|---|
| Apresentação | Aplicativo WPF Windows, host Avalonia, painel web do NOC e cliente de plantão | Separar visualização e interação das rotinas de aquisição e análise. |
| Domínio / Core | Modelos, contratos, serviços de monitoramento, segurança e processamento | Reutilizar regras e manter conceitos de rede independentes do host gráfico. |
| NOC | Cadastro, sensores, topologia, incidente, fluxo, engenharia e apresentação operacional | Oferecer visão conjunta de ativos, serviços e dependências. |
| Sondas | Coleta por plano, execução contínua, armazenamento de ciclos, sinalização de disponibilidade e integração | Coletar próximo dos recursos monitorados e reduzir dependência do aplicativo aberto. |
| Persistência | Repositórios JSON locais e repositórios PostgreSQL opcionais para NOC; banco para operação distribuída | Equilibrar simplicidade de instalação e compartilhamento transacional de dados entre processos. |
| Adaptadores de plataforma | Capacidades específicas de Windows, Linux e macOS | Isolar permissões, APIs nativas, captura, Wi-Fi e proteção de segredos. |

A separação por perspectivas é orientada pelos conceitos de descrição arquitetural da [ISO/IEC/IEEE 42010:2022](https://www.iso.org/standard/74393.html). Para avaliação do produto, a [ISO/IEC 25010:2023](https://www.iso.org/standard/25010) oferece um modelo de qualidade pertinente a segurança, confiabilidade, eficiência, manutenibilidade e demais atributos. Essas normas não prescrevem WPF, MVVM ou PostgreSQL; as escolhas respondem aos requisitos e restrições deste sistema.

### 2.3 Qualidade da informação

Uma medida operacional necessita identidade do ativo/sensor, instante, unidade e contexto. Ausência de dados, amostra vencida, erro de consulta e estado normal são condições diferentes. Uma interface que não retorna contadores não pode ser considerada ociosa; uma consulta BGP vazia não comprova inexistência de rotas no equipamento.

As informações cadastradas expressam relações administrativas; as observadas expressam evidências em instantes determinados; as calculadas expressam inferências sob premissas. Um resultado de simulação não é telemetria. Essa distinção protege decisões de operação contra falsos estados saudáveis e conclusões de engenharia não sustentadas.

## 3. Monitoramento e análise de tráfego

| Funcionalidade | Finalidade e fundamento técnico | Condições de uso |
|---|---|---|
| SNMP v1/v2c/v3 | Consultar objetos definidos por MIB/OID, evitando interpretação de telas de CLI para cada métrica. | Preferir v3 authPriv e conta de leitura; v1/v2c têm proteção limitada. |
| Inventário e descoberta | Identificar ativos, portas, entidades e vizinhos; reduzir divergências entre cadastro e rede. | Escopo previamente autorizado; descoberta não substitui inventário validado. |
| Interfaces e tráfego | Observar estado administrativo/operacional, taxas, erros e descarte de quadros. | Contadores, velocidade nominal, reinicializações e intervalo de coleta devem ser conhecidos. |
| Captura e inspeção | Relacionar protocolos, endereços e tráfego observado no ponto de captura. | Requer interface e privilégios adequados; uma captura local não representa toda a rede. |
| Fluxos | Agregar dados de exportadores de fluxo para investigar volume e relações origem/destino. | Dependência dos templates, amostragem, relógio e configuração dos exportadores. |
| Testes ativos | ICMP, TCP, DNS, HTTPS, serviços autenticados e medições de qualidade permitem verificar disponibilidade e experiência além da leitura dos equipamentos. | Testes geram tráfego; limitar frequência e alvo. Ausência de resposta não prova queda quando há filtragem. |
| Catálogo e fórmulas | Representar sensores com unidade, limite, frequência e dependência; combinar métricas relevantes para operação. | Fórmulas exigem compatibilidade de unidades e amostras disponíveis. |

**Referências:** [RFC 3411](https://www.rfc-editor.org/info/rfc3411) (arquitetura SNMP), [RFC 3416](https://www.rfc-editor.org/info/rfc3416) (operações), [RFC 3414](https://www.rfc-editor.org/info/rfc3414) (USM), [RFC 2863](https://www.rfc-editor.org/info/rfc2863) (IF-MIB), [RFC 6933](https://www.rfc-editor.org/info/rfc6933) (ENTITY-MIB), [RFC 3433](https://www.rfc-editor.org/info/rfc3433) (sensores de entidades), [RFC 7011](https://www.rfc-editor.org/info/rfc7011) (IPFIX), [RFC 1034](https://www.rfc-editor.org/info/rfc1034) e [RFC 1035](https://www.rfc-editor.org/info/rfc1035) (DNS).

Para taxas obtidas por contadores acumulativos de octetos, o princípio é taxa em bit/s = 8 × diferença de octetos / intervalo em segundos. Reinicialização, descontinuidade, wrap e tempo inválido precisam ser tratados antes da conversão. Utilização percentual depende da capacidade efetiva da interface: 100 × taxa / capacidade em bit/s. Não se deve somar RX e TX indiscriminadamente para declarar saturação de enlace full-duplex.

## 4. Ethernet e topologia multicamada

O inventário físico e lógico permite associar ativos, racks, interfaces, pontos de presença (POPs), circuitos, enlaces e vizinhanças. As camadas têm identidades distintas: um enlace MPLS pode depender de um enlace Ethernet, que depende de transporte DWDM ou fibra. Uma única infraestrutura de suporte pode sustentar vários serviços.

| Mecanismo | Por que observar | Referência |
|---|---|---|
| Ethernet e PoE | Estado de portas, alimentação e capacidade física influenciam disponibilidade. | [IEEE 802.3](https://www.ieee802.org/3/) |
| VLAN e bridging | Identificar segmentação lógica e encaminhamento de camada 2; evitar confundir domínio de broadcast com topologia IP. | IEEE 802.1Q, [RFC 4363](https://www.rfc-editor.org/info/rfc4363) |
| FDB e STP | Associar MACs a portas e observar estado de pontes; distinguir bloqueio intencional de falha. | IEEE 802.1Q, [RFC 4188](https://www.rfc-editor.org/info/rfc4188) |
| LLDP | Identificar vizinhos de camada 2 anunciados pelos equipamentos. | IEEE 802.1AB |
| LAG/LACP | Avaliar agregadores e membros; identificar perda parcial de capacidade em enlace lógico. | [IEEE 802.1AX-2020](https://1.ieee802.org/tsn/802-1ax-rev/) |
| Wi-Fi | Observar redes e capacidades locais em ambiente compatível. | [IEEE 802.11](https://www.ieee802.org/11/) |

Consulte o [grupo IEEE 802.1](https://1.ieee802.org/) para as edições de bridging, LLDP e agregação. O Netgatewaysaver consulta informações disponíveis; não substitui a implementação de switching, STP ou LACP dos equipamentos.

## 5. Engenharia de roteamento e backbone

### 5.1 Plano de controle versus encaminhamento

BGP distribui alcançabilidade e atributos de prefixos entre sistemas autônomos. OSPF distribui informação de estado dos enlaces no domínio IGP e calcula caminhos com base em custo. MPLS encaminha pacotes por rótulos; uma VPN MPLS usa VRFs e mecanismos próprios de distribuição de rotas.

A análise conjunta considera prefixo, sessão BGP, atributos, next-hop, vizinhança IGP e segmentos MPLS quando observáveis. Não existe conversão automática de uma LSA OSPF em anúncio BGP: redistribuição exige política explícita e controle do equipamento. LOCAL_PREF e MED não constituem, isoladamente, prova da seleção efetiva. A RIB é informação de roteamento; FIB e LFIB representam encaminhamento; a topologia cadastrada é uma representação de engenharia independente dessas tabelas.

| Recurso | Benefício operacional | Escopo da versão |
|---|---|---|
| BGP e FIB | Investigar prefixos, peers, next-hop e rota observada. | Coletores por contrato e consultas SNMP; disponibilidade depende da MIB. |
| OSPF | Avaliar adjacências e topologia de roteamento. | Leitura e correlação; não participa do IGP. |
| MPLS / TE | Observar segmentos de entrada/saída, cross-connects, estados e túneis. | Consulta SNMP; não garante LFIB completa. |
| VRFs, RD e RT | Contextualizar isolamento lógico e importação/exportação de rotas VPN. | Inventário de VRF; não equivale à extração integral da VPNv4. |
| BGP/MPLS por prefixo | Identificar candidatos de contingência e capacidade por prefixo IPv4 exato. | Correlaciona rotas observadas com inventário; não cria sessões ou anúncios. |
| Painel backbone | Consolidar estados de enlaces, canais associados, dependências e consultas BGP/MPLS. | Distingue leituras recentes, antigas e ausentes; consulta sob demanda. |
| SR-MPLS, PCEP e topologia YANG | Expor informações de engenharia disponibilizadas pelo agente. | Leitura NETCONF dos modelos pertinentes; não atua como PCE/PCC. |
| BGP-LS | Interpretar informação de estado de enlace e atributos de TE exportados. | Importação offline de mensagens UPDATE binárias no formato aceito; não estabelece sessão BGP-LS e não atualiza automaticamente a topologia. |

Referências de protocolo: [RFC 4271](https://www.rfc-editor.org/info/rfc4271) (BGP-4), [RFC 2328](https://www.rfc-editor.org/info/rfc2328) (OSPFv2), [RFC 5340](https://www.rfc-editor.org/info/rfc5340) (OSPFv3, contexto), [RFC 3031](https://www.rfc-editor.org/info/rfc3031) (MPLS), [RFC 4364](https://www.rfc-editor.org/info/rfc4364) (BGP/MPLS VPN), [RFC 8402](https://www.rfc-editor.org/info/rfc8402) (Segment Routing), [RFC 9522](https://www.rfc-editor.org/info/rfc9522) (engenharia de tráfego).

Referências de gerenciamento: [RFC 4273](https://www.rfc-editor.org/info/rfc4273) (BGP4-MIB), [RFC 4750](https://www.rfc-editor.org/info/rfc4750) (OSPFv2 MIB), [RFC 3811](https://www.rfc-editor.org/info/rfc3811), [RFC 3812](https://www.rfc-editor.org/info/rfc3812) e [RFC 3813](https://www.rfc-editor.org/info/rfc3813) (tipos e MIBs MPLS), [RFC 4382](https://www.rfc-editor.org/info/rfc4382) (MPLS L3VPN MIB). Modelos e intercâmbio: [RFC 9020](https://datatracker.ietf.org/doc/html/rfc9020), [RFC 9826](https://datatracker.ietf.org/doc/html/rfc9826), [RFC 8345](https://www.rfc-editor.org/info/rfc8345) e [RFC 9552](https://datatracker.ietf.org/doc/html/rfc9552).

### 5.2 Contingência, capacidade e riscos comuns

A engenharia de tráfego considera caminhos direcionais, custos não negativos, capacidade nominal, reserva, disponibilidade medida e cadeia de suporte. Em termos gerais, a margem de um caminho não pode exceder a menor margem disponível de seus recursos. Se recursos compartilhados são reutilizados, a avaliação precisa contabilizar a demanda acumulada para evitar dupla contagem. A existência de um caminho no grafo não garante capacidade disponível ou convergência operacional.

A análise N-1 e N-2 remove hipoteticamente uma ou duas unidades de falha, por exemplo enlace, equipamento, POP ou grupo de risco comum (SRLG), e recalcula caminhos candidatos. Um grupo SRLG representa um possível ponto comum de falha: dois circuitos podem percorrer o mesmo duto, cabo, energia ou infraestrutura de terceiro. A associação deve ser cadastrada explicitamente e validada em campo.

O simulador utiliza o retrato observado e a topologia cadastrada; não calcula a futura seleção BGP de todos os roteadores, não reserva banda, não realiza failover e não comprova diversidade física absoluta. Lacunas cadastrais, capacidade desconhecida ou next-hop sem correspondência tornam a conclusão indeterminada. A [RFC 4202](https://www.rfc-editor.org/info/rfc4202) contextualiza recursos de engenharia e SRLG; a [RFC 8029](https://www.rfc-editor.org/info/rfc8029) descreve mecanismos de diagnóstico do plano de encaminhamento MPLS, cuja confirmação por equipamento é uma referência complementar, não uma promessa de implementação integral.

## 6. Transporte óptico, DWDM e acesso PON

A condição óptica precede frequentemente a indisponibilidade de camada 2/3: potência recebida pode degradar, ruído pode aumentar e erros podem crescer antes da perda total do circuito. Por isso, a arquitetura associa telemetria óptica a circuitos e dependências, em vez de considerar somente o estado IP.

| Indicador / recurso | Justificativa |
|---|---|
| Potência RX/TX (dBm) | Avaliar níveis de recepção e transmissão em relação ao perfil e ao orçamento óptico. |
| OSNR (dB) | Identificar relação sinal/ruído óptico segundo a metodologia do equipamento e banda de referência. |
| BER pré/pós-FEC | Distinguir qualidade bruta e qualidade após correção; são métricas diferentes. |
| Q-factor | Indicador complementar da qualidade, dependente da definição e unidade fornecidas pelo equipamento. |
| Canais e grade DWDM | Associar frequência, circuito e equipamento; evitar confundir comprimento de onda, canal e frequência. |
| PON, OLT e inventário geográfico | Relacionar acesso, elementos distribuídos e impactos potenciais aos serviços atendidos. A posição depende de cadastro e fonte geográfica. |
| Alarmes ópticos | Usar limiares por perfil, confirmação temporal e histerese para reduzir oscilações artificiais de estado. |
| Contingência óptica consultiva | Avaliar degradação sustentada, expandir vínculos de suporte e estimar efeitos em MPLS/BGP. Não comanda a mudança por alarme. |

Para potência, o valor absoluto em dBm não deve ser confundido com atenuação em dB. A margem óptica exige potência transmitida, perdas e faixa de recepção compatíveis com os transceptores e o projeto físico. Não há limiar universal válido para todos os canais, transponders, OLTs e ONUs. Ausência de OSNR ou BER não autoriza estimar valores fictícios.

Referências oficiais ITU-T: [G.697](https://www.itu.int/rec/T-REC-G.697/en) (monitoramento óptico DWDM), [G.694.1](https://www.itu.int/rec/T-REC-G.694.1/en) (grade espectral DWDM), [G.698.2](https://www.itu.int/rec/T-REC-G.698.2/en) (interfaces ópticas DWDM), [G.709](https://www.itu.int/rec/T-REC-G.709/en) (interfaces OTN), [G.798](https://www.itu.int/rec/T-REC-G.798/en) (funções de equipamentos OTN), [G.984.1](https://www.itu.int/rec/T-REC-G.984.1/en) (GPON) e [G.9807.1](https://www.itu.int/rec/T-REC-G.9807.1/en) (XGS-PON). As recomendações definem tecnologias e interfaces; não especificam os limiares universais do aplicativo. Consulte também os manuais e MIBs oficiais do fabricante.

## 7. Operação, incidentes e experiência do serviço

- **Syslog, traps e informs SNMP:** complementam coletas periódicas com eventos emitidos pelos agentes; normalização permite comparar fontes diferentes. UDP não assegura entrega, e a confirmação de Inform não prova processamento completo de incidente.
- **Alarmes e correlação:** agregam ocorrências por evidência e dependências; evitam tratar cada sintoma como causa raiz independente. Correlação indica hipótese diagnóstica, não causalidade comprovada.
- **SLA, histórico e previsão:** métricas históricas e agregações ajudam a distinguir tendência, sazonalidade e interrupções. A disponibilidade deve considerar período e cobertura amostral. Previsão estatística não garante comportamento futuro.
- **Qualidade RTP/RTCP e UDP:** medidas de perda, atraso e variação de atraso apoiam avaliação de voz e vídeo, condicionadas a relógios, pontos de observação e formato das medições.
- **Notificações e relatórios:** direcionam eventos por severidade/contexto e mantêm evidências para operadores. Filas persistentes reduzem perda transitória; não prometem entrega única em qualquer falha.
- **Ordens de serviço, inventário e integrações:** articulam o NOC com atividades de campo, cadastro de clientes e recursos; integrações dependem de adaptadores, contratos e autorização.
- **Operação móvel e CFTV:** oferecem interfaces de plantão e consulta autorizada a recursos de vídeo; conectividade de porta RTSP não demonstra disponibilidade de imagem ou gravação. Push depende de infraestrutura externa.

Referências: [RFC 5424](https://www.rfc-editor.org/info/rfc5424) e [RFC 5425](https://www.rfc-editor.org/info/rfc5425) (Syslog/TLS), [RFC 3550](https://www.rfc-editor.org/info/rfc3550) (RTP/RTCP), [RFC 7826](https://www.rfc-editor.org/info/rfc7826) (RTSP), [ONVIF specifications](https://www.onvif.org/profiles/specifications/), [RFC 5321](https://www.rfc-editor.org/info/rfc5321) (SMTP), [RFC 3207](https://www.rfc-editor.org/info/rfc3207) (STARTTLS). Para equipamentos industriais, os coletores Modbus, MQTT e OPC UA são orientados pelas especificações da [Modbus Organization](https://www.modbus.org/), [OASIS MQTT](https://www.oasis-open.org/standard/mqtt-v5-0/) e [OPC Foundation](https://opcfoundation.org/developer-tools/specifications-unified-architecture/).

## 8. Distribuição, desempenho e capacidade computacional

Sondas podem executar coletas fora da interface desktop. Planos definem os sensores e suas frequências; a execução considera paralelismo, cancelamento, timeout e erros independentes. A coleta centralizada facilita consolidação, enquanto a distribuição por POP reduz dependência de um único ponto de observação e permite testes entre localidades.

Estimativas iniciais de dimensionamento: para sensores i com intervalos T_i em segundos, a carga nominal de agendamento é a soma de 1/T_i ciclos por segundo; consultas reais por ciclo podem ser múltiplas. O volume nominal diário de registros é 86.400 vezes essa soma, antes de retries, amostras ausentes e agregações. Não há especificação universal de hardware: latência, CPU, memória, descritores, I/O, retenção, volume de tráfego e conexões de banco precisam ser medidos conforme a configuração. Evitar que o monitoramento sobrecarregue equipamentos de produção.

JSON simplifica persistência local. PostgreSQL permite compartilhamento, transações, restrições e consultas de histórico; requer administração, backups, retenção, TLS e privilégios mínimos. A configuração local não substitui o banco em todos os cenários de execução distribuída. Referência para interoperabilidade de dados JSON: [RFC 8259](https://www.rfc-editor.org/info/rfc8259).

## 9. Segurança e gerenciamento de mudanças

O modelo de acesso separa os papéis operacionais e administrativos e contempla aprovações para suporte em operações sensíveis. Identidades locais, integrações federadas e proteção de segredos dependem do host/configuração. A política de rede deve limitar origens e destinos, separar gerência de produção, exigir autenticação de serviços, validar certificados e chaves de host e manter auditoria sem incluir credenciais. Não se deve cadastrar dados reais em arquivos públicos de exemplo.

O modo NETCONF assistido separa cálculo de contingência de alteração da configuração. Na modalidade de mudança, a aplicação depende de capacidades do agente (candidate, validate, rollback-on-error e confirmed commit), revisão do XML/YANG e confirmação operacional; a configuração temporária precisa ser verificada e o resultado de rollback conferido independentemente. O plano recomendado não é uma autorização implícita de mudança nem valida por si só a intenção semântica da configuração.

Referências: [RFC 6241](https://www.rfc-editor.org/info/rfc6241) (NETCONF), [RFC 6242](https://www.rfc-editor.org/info/rfc6242) (NETCONF sobre SSH), [RFC 7950](https://www.rfc-editor.org/info/rfc7950) (YANG), [RFC 8446](https://www.rfc-editor.org/info/rfc8446) (TLS 1.3), [RFC 2104](https://www.rfc-editor.org/info/rfc2104) (HMAC), [RFC 3414](https://www.rfc-editor.org/info/rfc3414) (USM SNMP), [NIST SP 800-53 Rev. 5](https://csrc.nist.gov/pubs/sp/800/53/r5/upd1/final) (catálogo de controles de segurança, referência de gestão).

## 10. Critérios para uso operacional

Antes de depender da plataforma em um ambiente ISP, validar: identidade e permissões dos ativos; correspondência de interfaces, OIDs, modelos YANG e unidades; integridade temporal; limites de carga e retenção; recuperação após perda de conectividade; classificação de ausência de dados; topologia e SRLG em campo; consistência do inventário e das rotas; autorização e rollback de mudanças. Testar cada integração com a versão de equipamento, firmware e sistema operacional realmente utilizados.

As funções de observabilidade complementam os sistemas de gerenciamento e as decisões dos profissionais de rede. Nenhum resultado isolado autoriza intervenções em redes de produção.

**Documentação complementar:** [Referência técnica do código](REFERENCIA_TECNICA_DO_CODIGO.md), [Guia de uso](GUIA_DE_USO.md) e [Configuração e segurança](CONFIGURACAO_E_SEGURANCA.md).
