# Netgatewaysaver 4.1.0-preview.30

## Estado desta prévia

- SNMPv3 authPriv Trap/Inform com USM, SHA-2, AES-128, validação de Engine ID/timeliness, contexto e ACK Response-PDU para Inform.
- Descoberta SNMPv3 básica, IF-MIB (incluindo ifXTable), LLDP-MIB, inventário de interfaces/vizinhos e cálculo de taxa por delta.
- Catálogo de fabricantes baseado em raízes PEN da IANA; perfil MIB específico documentado para Datacom DM706C; os demais perfis proprietários ainda precisam de documentação e homologação por firmware.
- Notificações por outbox JSON, webhook HTTPS com HMAC-SHA-256, SMTP STARTTLS, roteamento por origem/severidade/equipe, retenção e restauração.
- Syslog TCP/TLS com RFC 6587 octet-counting/LF e mTLS opcional; allowlists e limites de recursos.
- Painel NOC com resumo de incidentes e cache; caminhos JSON centralizados em `CaminhosDeDadosDaPlataforma`.
- Persistência permanece em JSON. Nenhum banco de dados foi introduzido.

**Verificação:** 93 verificações estão registradas no harness. Não foram executadas e a solução não foi compilada neste ambiente, que não possui SDK .NET 10. Não declarar build, testes ou interoperabilidade com equipamentos como aprovados até executar no CI e homologar no laboratório.

**Documentação:** `REVISAO_TECNICA_PREVIEW28.md`, `TESTES_INTEROPERABILIDADE_SNMP_PREVIEW28.md` e `Documentacao/ETAPA_30_TOPOLOGIA_TRANSPORTE_OPTICO.md` descrevem arquitetura, controles, referências e matriz de homologação.

---

## Preview 20 — cobertura de monitoramento e eventos inspirada no PRTG

A Preview 19 adicionou um catálogo inicial de sensores independentes de fabricante, com 34 tipos para disponibilidade, conectividade, DNS/HTTP/TCP/UDP, SNMP, CPU, memória, temperatura, interfaces, armazenamento, BGP/OSPF, NetFlow/IPFIX/sFlow/jFlow, QoS, óptica, GPON, serviços Windows/Linux, certificados, energia, ventilação e bancos de dados. Inclui avaliação de limites, histórico JSON com gravação atômica, deduplicação e consulta temporal, além de agendador com concorrência limitada, prevenção de sobreposição por sensor e backoff exponencial após falhas.

Os sensores que dependem de agentes, exportadores de fluxo, APIs ou MIBs específicas possuem catálogo e pontos de integração, mas não são declarados como coletores reais prontos. A coleta efetiva será conectada por adaptadores e validada no laboratório. O histórico JSON é adequado à fase de desenvolvimento e precisa de política de retenção/agregação antes de volumes elevados.


## Preview 18 — núcleo multifabricante e laboratório simulado

- Contratos normalizados para interfaces, métricas, rotas, DWDM e alarmes.
- Interfaces de coleta separadas por capacidade, permitindo suporte parcial por fabricante/modelo.
- Executor de coletas com concorrência limitada, timeout e cancelamento.
- Adaptador simulado para desenvolver e exercitar módulos sem equipamentos reais; os dados são marcados como sintéticos.
- Persistência JSON mantida conforme decisão do projeto.
- A Preview 18 continua sendo pré-produção: build e testes precisam ser executados no ambiente .NET 10 e os adaptadores reais serão homologados posteriormente no laboratório.

# Netgatewaysaver 4.1.0-preview.16

**Plataformas:** WPF permanece como host Windows; Avalonia 12.2.1 é o host multiplataforma. O Core compartilhado e os provedores nativos Windows, Linux e macOS estão separados em assemblies próprios. A interface Avalonia ainda é um painel técnico, não a migração completa de todas as telas WPF.

![status](https://img.shields.io/badge/status-preview-purple) ![.NET](https://img.shields.io/badge/.NET-10%20LTS-512BD4) ![UI](https://img.shields.io/badge/UI-WPF%20Windows-blueviolet)

## Finalidade

Ferramenta desktop para engenharia e operação de redes ISP/NOC: inventário, monitoramento SNMP, consulta de roteamento, terminal de equipamentos, diagnóstico TCP, Nmap, captura de quadros, métricas, descoberta de vizinhos e topologia. Use somente em infraestrutura própria ou autorizada.

## Funcionalidades principais

- SNMP v1/v2c com parser BER local e SNMPv3 USM authPriv via SharpSnmpLib (SHA-2/AES).
- Monitoramento de equipamentos/interface, alarmes e inventário protegido.
- Coleta de rotas, vizinhos, informações BGP/OSPF e árvore OID a partir das MIBs expostas pelos agentes.
- Simulador inicial de contingência OSPF/BGP e análise de impacto físico por falha de porta, com ressalvas explícitas quando o inventário não comprova um caminho.
- Inventário de portas/chassis/placas, conexões físicas com sentido explícito, evidência, confiança, confirmação e correlação de circuitos/enlaces/canais DWDM.
- Ingestão óptica normalizada com validação de unidade, timestamp UTC, janela temporal, deduplicação limitada e detecção de telemetria desatualizada/tendência.
- Exportação CSV UTF-8 de inventário físico para Excel e ingestão em Power BI; contratos neutros para futuros conectores CRM/ERP/ITSM/Data Warehouse.
- Terminal SSH com pinning de host key, Telnet legado e console serial.
- Scanner TCP connect, descoberta de hosts IPv4, Nmap externo e políticas de autorização por escopo.
- Captura via SharpPcap, decodificação de quadros e agregação limitada de fluxos/hosts.
- Login local, PBKDF2, sessões, RBAC, aprovações com uso único e trilha de auditoria.

## Arquitetura da preview 4.1.0

```text
Netgatewaysaver.slnx
├── Netgatewaysaver.Core/                 # net10.0, modelos, serviços, segurança e contratos
├── Netgatewaysaver.csproj                # host WPF em net10.0-windows
├── Netgatewaysaver.Desktop/              # host Avalonia 12.2.1 net10.0
├── Netgatewaysaver.Platform.Windows/     # assembly de provedores nativos Windows
├── Netgatewaysaver.Platform.Linux/       # assembly de provedores nativos Linux
├── Netgatewaysaver.Platform.MacOS/       # assembly de provedores nativos macOS
├── Plataformas/Windows/                  # DPAPI, Wi-Fi, IP Helper e elevação
├── Plataformas/Linux/                    # NetworkManager, /proc, Secret Service
├── Plataformas/MacOS/                    # AirPort, lsof, Keychain e elevação
├── Models/ e Services/                   # fontes vinculadas ao assembly Core
├── Security/                             # autenticação/RBAC e telas WPF
├── ViewModels/                           # estado/apresentação WPF
└── Tests/                                # testes Windows e Core portável
```

Contratos atuais: `IProtecaoSegredos`, `ILeitorDeRedesWifi`, `ILeitorDePortasLocais`, `ILeitorDeVizinhosDeRede`, `ILocalizadorDeNmap`, `IVerificadorDePermissoesElevadas` e `IControladorDeCaptura`. O Core reúne os modelos, serviços, autenticação/RBAC e contratos. O host Avalonia existe como painel técnico de capacidades e registra os provedores por sistema operacional; a migração de todas as telas WPF para Avalonia continua pendente.

## Dependências principais

| Pacote | Versão | Uso |
|---|---:|---|
| CommunityToolkit.Mvvm | 8.4.2 | MVVM / propriedades observáveis e comandos |
| Lextm.SharpSnmpLib | 12.5.9 (revisão de atualização pendente) | SNMPv3 USM |
| ManagedNativeWifi | 3.1.0 | Wi-Fi Windows (host WPF) |
| SharpPcap | 6.3.1 | Captura com Npcap/libpcap |
| SSH.NET | 2026.0.1 | SSH-2 / shell |
| System.IO.Ports | 10.0.16 | Console serial |
| ProtectedData | 10.0.16 | DPAPI Windows |

## Limitações por plataforma

| Recurso | Windows | Linux | macOS |
|---|---|---|---|
| Interface | WPF atual + Avalonia inicial | Avalonia inicial | Avalonia inicial |
| Wi-Fi | ManagedNativeWifi | NetworkManager/nmcli | AirPort/system_profiler |
| Segredos | DPAPI CurrentUser | Secret Service/secret-tool | Keychain/Security.framework |
| Portas/PID locais | IP Helper API | /proc/net + /proc/[pid]/fd | lsof + PID |
| Captura | Npcap/SharpPcap | libpcap a homologar | BPF/libpcap a homologar |
| Tabela de vizinhos | ARP/NDP best-effort | ip neigh best-effort | arp/ndp best-effort |
| SNMP / SSH | Bibliotecas .NET | Núcleo reutilizável | Núcleo reutilizável |
| Serial | COM | ttyUSB/ttyACM (System.IO.Ports) | cu.* (System.IO.Ports) |

O normalizador de captura reconhece DLT Ethernet (1), Linux Cooked v1 (113), Linux Cooked v2 (276), IP bruto (12), NULL (0) e LOOP (108). Outros DLTs, como 802.11/radiotap e PPP, são rejeitados explicitamente. A agregação por IP/porta permanece IPv4; captura IPv6 pode ser decodificada onde o decoder suportar, mas não deve ser confundida com métricas IPv6 completas.

## Segurança operacional

NOC e Administrador de redes mantêm acesso máximo. Suporte técnico e de campo mantêm permissões limitadas e aprovação do NOC/Admin para operações privilegiadas. Endereços públicos são válidos em operação ISP autorizada; o controle usa papel, alvo, escopo e aprovação. Telnet permanece sem criptografia. Nenhum segredo deve aparecer nos logs.

O segundo capturador raw IPv4 foi removido: o gerenciador SharpPcap agora alimenta também o agregador por IP/porta; o parser suporta Ethernet/VLAN/IPv4 com limites. O cache DNS agora usa TTL, cache negativo e concorrência/timeout limitados. Essas mudanças precisam passar por testes runtime e benchmark antes do release.

## Tema

A paleta WPF segue inspiração Visual Studio Code: base `#1E1E1E`, painéis `#252526`, bordas `#3E3E42`, texto `#D4D4D4`, roxo `#9B6DFF`, roxo secundário `#C586C0`, sucesso `#4EC9B0`, aviso `#D7BA7D` e erro `#F48771`.

## Compilação e validação

Requisito: .NET SDK 10.0.405 ou posterior (seleção pelo global.json) e runtime/targeting pack .NET 10.0.16 ou posterior. Para a aplicação WPF, compilar em Windows. Os testes `Tests/Core` podem ser executados em um host com .NET 10 sem carregar WPF.

No Windows, executar o verificador completo em PowerShell:

```powershell
.\verificar-projeto.ps1
```

Em Linux/macOS, executar a validação do Core e a compilação da solução (o host WPF continua sendo destinado ao Windows):

```bash
bash ./verificar-projeto.sh
```

Os scripts conferem o SDK .NET 10.0.405 ou patch posterior da linha 10.0, restauram os pacotes, consultam vulnerabilidades diretas e transitivas nos seis projetos de produção, compilam em Release e executam os testes portáveis. No Windows, também executam a bateria WPF. Em Linux/macOS, os testes WPF são explicitamente ignorados.

## Estado desta entrega

Preview de engenharia 4.1.0-preview.20, com núcleo compartilhado, catálogo de sensores, agendador, interpretação e recepção Syslog, histórico JSON e módulos de engenharia ISP. A interface de eventos ainda precisa ser conectada aos serviços e a cobertura completa de monitoramento continua em evolução. O painel Avalonia ainda é um painel técnico e não substitui as telas WPF. Não foi executado restore, build, testes runtime, auditoria transitiva NuGet ou homologação de hardware, porque o ambiente de edição não contém .NET SDK/MSBuild nem ambientes nativos Linux/macOS. Não afirmar que compila ou que está homologado até esses gates passarem.

**Atenção ao sistema operacional:** Windows 10 Home/Pro encerrou o suporte regular em 14/10/2025. Em dezembro de 2026, utilizar Windows 11 suportado ou um ciclo LTSC/ESU válido para estações de produção.

## Documentação

Consulte `Documentacao/README.md` e `Documentacao/Manuais/01` a `13` para segurança, arquitetura, RFCs, hardware, responsabilidades, normalização de captura, testes e contingência ISP. Os manuais 01–04 mantêm o foco funcional original e devem ser lidos em conjunto com a atualização de portabilidade.


## Provedores nativos multiplataforma — preview.6

A solução separa os contratos no Core e implementa provedores específicos em `Plataformas/Windows`, `Plataformas/Linux` e `Plataformas/MacOS`. O host Avalonia seleciona o provedor pelo sistema operacional em `Netgatewaysaver.Desktop/RegistroDeProvedoresDaPlataforma.cs`.

- Windows: Native Wi-Fi/ManagedNativeWifi, IP Helper API, DPAPI e verificação de elevação.
- Linux: NetworkManager/nmcli para Wi-Fi, `/proc/net` e `/proc/[pid]/fd` para sockets/PID, Secret Service por `secret-tool` e `geteuid`.
- macOS: AirPort por `system_profiler`, sockets/PID por `lsof`, Keychain por Security.framework/CoreFoundation e `geteuid`.
- Vizinhos IP usam o leitor compartilhado que seleciona `arp`, `ip neigh` ou `ndp` conforme o sistema.
- Captura continua baseada em SharpPcap e requer Npcap/libpcap/BPF e permissões do sistema.

Dependências operacionais: Linux precisa de NetworkManager para a varredura Wi-Fi e `libsecret-tools`/Secret Service para o cofre; macOS precisa permitir acesso ao subsistema Wi-Fi e conceder as permissões de captura/processos quando solicitadas. A leitura de sockets/PID pode retornar PID/nome incompletos quando o usuário não tem permissão para inspecionar processos de outros usuários.

A implementação foi integrada estaticamente nesta prévia, mas precisa de compilação e testes de execução em Windows, Linux e macOS. O ambiente de edição não dispõe do .NET SDK nem de máquinas macOS/Linux para homologação nativa; portanto, não declarar estas plataformas homologadas até executar a matriz de testes documentada.


## Preview 4.1.0-preview.7 — NMS óptico e topologia física

Esta atualização adiciona contratos de inventário óptico, leituras de telemetria, canais DWDM, limites configuráveis, análise de saúde óptica e modelos de topologia física/circuitos. Consulte `Documentacao/PLANO_NMS_OPTICO_E_TOPOLOGIA.md` para o estado real, limitações e etapas de integração. A coleta óptica por fabricante ainda não está implementada nesta etapa.


## 4.1.0-preview.10 — simulador inicial de contingência ISP

- Adicionado `AnalisadorDeContingencia`, independente da UI e de polling SNMP.
- Simula a retirada bidirecional de um enlace OSPF e recalcula caminho alternativo por Dijkstra.
- Correlaciona conservadoramente prefixos BGP por peer diretamente coincidente com os extremos do enlace.
- Mostra custo e capacidade nominal de gargalo, com avisos de ausência de FIB, headroom e correlação canônica de Router ID.
- Adicionado painel de simulação somente leitura na aba Roteamento OSPF/BGP.
- Adicionados testes para caminho alternativo, redundância de prefixo e enlace não encontrado.
- Documentação normativa, limitações, segurança e validação em `Documentacao/ETAPA_10_SIMULADOR_CONTINGENCIA.md`.
- Build e testes continuam pendentes de execução no Windows com .NET SDK 10.0.405; o ambiente de edição não possui SDK/MSBuild.


## 4.1.0-preview.11 — correlação física e integrações

- Adicionado inventário tipado de portas físicas, identificação de chassis/slot/placa, ifName/ifIndex, meio, conector, velocidade, estado e vínculo óptico/DWDM.
- Adicionadas conexões físicas com sentido, evidência, confiança, confirmação, cabo, fibra, circuito, distância e atenuação.
- Adicionado correlacionador de caminhos físicos; conexões com sentido desconhecido não são presumidas bidirecionais.
- Adicionado analisador de impacto de falha de porta para conexões físicas, circuitos, enlaces lógicos e canais DWDM associados por identificadores explícitos.
- Adicionado exportador CSV UTF-8 com BOM, separador regional e mitigação de injeção de fórmulas para inventário de portas; exige RBAC ExportarDados.
- Adicionados contratos de integração corporativa para Excel, Power BI, CRM, ERP, ITSM, Data Warehouse e APIs genéricas. Conectores autenticados de fornecedores ainda não estão implementados.
- Adicionados testes de validação de portas, sentido, confirmação, caminho físico e impacto de falha.
- Build, restore, testes e auditoria NuGet precisam ser executados com .NET SDK 10.0.405 ou superior em ambiente de homologação.


## 4.1.0-preview.14 — telemetria óptica

- Adicionado processador de ingestão independente do fabricante para leituras ópticas já normalizadas.
- Validada compatibilidade entre métrica e unidade, timestamp UTC, validade numérica e janela temporal.
- Deduplicação de amostras limitada a 100.000 IDs recentes para controlar uso de memória. Persistência histórica permanece pendente.
- Incluída análise de atualidade e variação temporal de métricas, sem declarar falha por tendência isolada.
- Adicionados dois testes Core para validação de unidade, deduplicação, amostra vencida e tendência RX.
- Referências atualizadas: RFC 6933, RFC 3433, RFC 2863, RFC 3414, RFC 6353 e ITU-T G.697 (08/2026).
- Adaptadores reais Huawei NCE-T/Cisco ONC e coleta SNMP de sensores permanecem na próxima etapa; não há configuração remota nem SNMP SET.


### Preview 13 — alarmes ópticos com histerese

A avaliação de alarmes ópticos agora suporta confirmação por amostras consecutivas, histerese configurável, limpeza confirmada, rejeição temporal de amostras atrasadas e preservação do estado diante de leituras inválidas. Os limites devem vir de documentação do fabricante, tipo de óptica, distância, taxa, FEC e projeto de engenharia; nenhum valor universal é aplicado.

## 4.1.0-preview.14 — acesso PON, CTOs e integrações
A Preview 14 acrescenta modelos de OLT/portas PON/CTOs, validação geográfica, exportação operacional mult domínio, contratos de CRM e descoberta de OLT, adaptador de rotas Google Maps e painel WPF inicial de acesso PON/GIS. A tela usa mapa esquemático ilustrativo e não deve ser confundida com mapa externo conectado. Descoberta real Huawei/ZTE/Nokia, integração CRM/Power BI/Microsoft Graph e persistência da fila dependem de configuração e adaptadores específicos. Não houve build .NET neste ambiente.


## Preview 15 — operação de campo

O Core agora inclui ordens de serviço de campo, histórico de eventos, execução, medições, pendências, evidências com SHA-256, persistência JSON local e contratos de adaptadores multifabricante. Consulte `Documentacao/ETAPA_15_OPERACAO_DE_CAMPO_MULTIFABRICANTE.md`. A tela ainda precisa ser conectada ao serviço e o repositório JSON é destinado a piloto de instância única.

### Operação de campo — preview 15
- Fluxo de ordens de serviço, execução do técnico, medições, pendências e evidências com SHA-256.
- Persistência JSON local de piloto, RBAC por perfil e validação independente pelo NOC.
- Adaptador SNMPv3 MIB-II genérico experimental para sysDescr/sysObjectID/sysName/sysUpTime e contratos para NETCONF, RESTCONF, HTTP API, gNMI, Syslog e telemetria.
- 38 verificações Core declaradas; não executadas neste ambiente por ausência do SDK .NET.
- Manual: `Documentacao/Manuais/17_Operacao_de_Campo_Multifabricante.docx`.

## Preview 16 — revisão de engenharia

A Preview 16 inclui endurecimento do fluxo de ordens de serviço, integridade dos vínculos de medições/evidências e uma linha de base documentada de qualidade, segurança e validação. Consulte `Documentacao/REVISAO_ENGENHARIA_PREVIEW16.md` e o manual `Documentacao/Manuais/18_Revisao_Engenharia_Qualidade_Seguranca.docx`.

Para validar em Windows com SDK .NET 10, execute `./verificar-qualidade-preview16.ps1`. O script realiza restore em modo lock, build Release, testes e auditoria de pacotes vulneráveis. A execução deve ser registrada como evidência de release; a entrega desta prévia não declara build ou testes aprovados.

## Preview 18 — contratos normalizados e laboratório simulado

A Preview 18 amplia a camada de integração multifabricante com contratos comuns para interfaces, métricas, rotas, canais ópticos e alarmes. O `ExecutorDeColetasMultifabricante` aplica limite de concorrência, timeout e cancelamento. O `AdaptadorSimuladoMultifabricante` fornece dados sintéticos explicitamente marcados como simulação, permitindo desenvolver painéis, correlação e fluxos antes de conectar equipamentos. A persistência continua em JSON nesta etapa.



## Preview 20 — eventos Syslog

Adiciona interpretação Syslog RFC 5424/RFC 3164, modelo normalizado de eventos, regras de classificação, receptor UDP com allowlist obrigatória, fila limitada e persistência JSON. A allowlist não autentica criptograficamente o emissor; restringir por ACL/firewall e usar redes de gerenciamento. Syslog TLS/TCP, SNMP Traps, correlação de incidentes e interface de eventos permanecem no backlog. Consulte `Documentacao/ETAPA_20_SYSLOG_EVENTOS_E_REGRAS.md`.

### Preview 21 — Incidentes e correlação

A Preview 21 adiciona o serviço inicial de incidentes de rede, correlação determinística de eventos Syslog e ciclo de vida operacional com histórico. Consulte `Documentacao/ETAPA_21_INCIDENTES_CORRELACAO.md` para escopo e limitações.

## Atualização 4.1.0-preview.29

A prévia inclui assinatura HMAC para webhooks, canal SMTP STARTTLS limitado, roteamento por severidade/origem/equipe, retenção e arquivamento da fila JSON, catálogo de raízes PEN e perfil documentado Datacom DM706C, receptor SNMPv3 authPriv Trap/Inform com ACK, coleta IF-MIB/LLDP-MIB, cálculo de taxa por delta e resumo operacional no painel desktop. A interoperabilidade com agentes externos e a compilação ainda são gates pendentes. Consulte `REVISAO_TECNICA_PREVIEW28.md` e `TESTES_INTEROPERABILIDADE_SNMP_PREVIEW28.md` para limites, pré-condições e critérios de homologação.
