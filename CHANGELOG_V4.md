
## 4.1.0-preview.17

- Corrigida paginação de ordens para usar cursor composto por data e ID.
- Adicionado controle otimista de versão nos repositórios de ordens em memória e JSON.
- Adicionados testes para cursor inválido, duplicidade de página e atualização obsoleta.
- Adicionado workflow de CI e baseline de gates de release/produção.
- Não houve declaração de build/teste aprovados: execução requer SDK .NET 10.0.405.

# Changelog v4

## 4.1.0-preview.14
- Adicionado `AvaliadorDeAlarmesOpticos` com confirmação por amostras consecutivas, histerese configurável e limpeza com confirmação independente.
- Amostras fora de ordem ou repetidas não alteram o estado; leituras inválidas não limpam alarmes ativos.
- Políticas exigem limites finitos, métrica correspondente, unidade informada e parâmetros de temporização válidos.
- Os limites continuam sendo fornecidos por perfil de transceptor/equipamento; não há thresholds universais presumidos.

### Telemetria óptica
- Criado `ProcessadorDeTelemetriaOptica` para validar leituras normalizadas de qualquer adaptador.
- Validação de timestamp UTC, valores finitos/válidos, janela de aceitação e unidades compatíveis com a métrica; nenhuma conversão implícita.
- Deduplicação idempotente em janela limitada a 100.000 amostras recentes para evitar crescimento ilimitado de memória.
- Detecção de telemetria ausente/desatualizada e cálculo descritivo de variação absoluta/percentual.
- Dois testes adicionados ao conjunto Core.
- Coleta ENTITY-SENSOR-MIB e conectores NCE-T/ONC não estão implementados nesta versão; a ingestão espera dados normalizados.

### Validação
- XML/projetos e ZIP serão verificados estruturalmente. Build, restore, testes runtime e NuGet Audit dependem do SDK .NET 10.0.405, ausente neste ambiente.

## 4.1.0-preview.8 — correções de integração de APIs internas

- Corrigidas chamadas à `SerieDeslizante`: `Add` foi substituído pelo método existente `Adicionar`.
- Corrigidas chamadas ao `MotorDeAlarmes` para `ContarAtivos`, `ObterTotais` e `LimparDispositivo`.
- Corrigidas chamadas ao `MonitorSnmp` para `ObterSeriesTotais`, `ObterSeriesDeInterfaces` e `ConsultarAgora`.
- Corrigida a chamada ao `AmostradorDeVazao`: `Update` foi substituído por `Atualizar`.
- Corrigida a leitura do adaptador: `InformacoesDaRede.Read` foi substituída por `InformacoesDaRede.Ler`.
- Corrigidos os nomes dos comandos MVVM usados no code-behind para corresponder aos métodos `[RelayCommand]` existentes.
- Não foram criados métodos vazios nem aliases artificiais para mascarar incompatibilidades.
- Validação estática dos identificadores reportados: nenhuma das referências antigas permanece nos arquivos C#.
- Build .NET e testes não executados neste ambiente: o comando `dotnet`/SDK não está instalado.

## 4.1.0-preview.7 — 22/12/2026
- Evolução inicial do núcleo NMS óptico e topologia física.

## 4.1.0-preview.6 — 22/12/2026

- Criados assemblies `Netgatewaysaver.Platform.Linux` e `Netgatewaysaver.Platform.MacOS`.
- Linux: consulta Wi-Fi via NetworkManager/nmcli, sockets TCP/UDP e associação PID via `/proc`, segredos via Secret Service e elevação via `geteuid`.
- macOS: consulta Wi-Fi pelo subsistema AirPort, sockets TCP/UDP e processos via `lsof`, segredos via Keychain/Security.framework e elevação via `geteuid`.
- Mantido o provedor Windows e alterado seu target para `net10.0`, permitindo que o host Avalonia multiplataforma referencie os três provedores.
- Adicionado registro automático dos serviços de plataforma no host Avalonia e catálogo de capacidades atualizado.
- Vizinhos IPv4/IPv6 continuam usando comandos nativos selecionados pelo leitor compartilhado; captura utiliza SharpPcap com o backend nativo correspondente.
- Homologação de build e execução nos três sistemas ainda pendente.

# Changelog Netgatewaysaver

## 4.1.0-preview.5 — 22/12/2026

### Correções após revisão do pacote Copia(5)
- Corrigido o acesso à propriedade inexistente `ConexaoLocalExibida.EstadoDoAdaptador`; a ordenação das conexões locais utiliza a propriedade real `State`.
- O retorno da chamada inicial de dimensionamento de `GetExtendedTcpTable` e `GetExtendedUdpTable` agora é verificado, aceitando `ERROR_INSUFFICIENT_BUFFER` (122) como resultado esperado quando o buffer ainda não foi alocado.
- Conversões numéricas do leitor Wi-Fi e formatação do estado TCP usam cultura invariável.
- Preservados os projetos WPF, Core, Avalonia, provedor Windows, serviços, modelos, segurança, testes e documentação.

### Validação
- Estrutura dos seis projetos da solução e XML dos arquivos de projeto verificados.
- Build, restore, testes automatizados e NuGet Audit não executados: este ambiente não possui .NET SDK/MSBuild. A revisão é estática e não certifica compilação.

## 4.1.0-preview.3 — 13/12/2026

### Portabilidade e arquitetura
- Separado o assembly `Netgatewaysaver.Platform.Windows` do Core para DPAPI, Native Wi-Fi, IP Helper e detecção de elevação.
- O Core (`net10.0`) mantém contratos e serviços sem referências diretas a APIs Windows.
- O host WPF permanece funcional como alvo Windows; o host Avalonia é um painel inicial de capacidades, ainda sem equivalência funcional às telas WPF.
- O catálogo não anuncia provedores Windows como ativos no host Avalonia quando não foram registrados.

### Captura e desempenho
- Mantido um único motor de captura SharpPcap; o socket raw IPv4 paralelo continua removido.
- Criado `NormalizadorDeQuadrosCapturados` para Ethernet, Linux Cooked v1/v2, IP bruto, DLT_NULL e DLT_LOOP.
- Ethernet comum segue sem cópia de buffer; quadros que precisam de conversão são normalizados para o decoder existente.
- Validados limites de tamanho, cabeçalhos mínimos, IHL e comprimento IPv4 antes do decoder.
- Metadados de disponibilidade dos endereços físicos seguem até o decoder: Ethernet informa origem/destino; Linux Cooked informa origem quando aplicável; raw/loopback não inventam MAC.
- A interface usa “—” quando o endereço físico não existe na representação capturada, e MAC sintético não é associado ao inventário de hosts.
- O limite de 1 MiB também é aplicado após a inclusão do cabeçalho Ethernet de compatibilidade.
- `Tests/Core` declara agora 18 verificações para formatos de enlace, loopback IPv6, truncamentos, IHL, limites e semântica de MAC. A execução ainda está pendente.
- Agregação por IP/porta permanece IPv4; DLTs 802.11/radiotap, PPP e outros não reconhecidos são recusados explicitamente.

### Segurança e cadeia de fornecimento
- `ProtecaoSegredosAplicacao.Configurar` passa a aceitar somente a primeira configuração do provedor, impedindo substituição em tempo de execução.
- `Directory.Build.props` centraliza Nullable, analisadores, NuGet Audit completo e lock files.
- `NuGet.Config` limita a origem de pacotes e a origem de auditoria a nuget.org.
- Scripts de validação exigem SDK .NET 10.0.405 ou superior dentro da linha 10.0 e verificam avisos NuGet transitivos em WPF, Core, Avalonia e provider Windows.

### Estado de validação
- Estrutura XML/projetos e referências estáticas verificadas.
- Os testes Core foram ampliados, mas não executados nesta estação: não há .NET SDK/MSBuild instalado.
- Restore, build, auditoria transitiva, runtime, captura com Npcap/libpcap/BPF e homologação física permanecem gates obrigatórios.

## 4.1.0-preview.1 — 13/12/2026

### Arquitetura e portabilidade
- Criado projeto `Netgatewaysaver.Core` (`net10.0`) sem dependência WPF.
- Criados contratos de plataforma para segredo, Wi-Fi, portas locais, vizinhos, Nmap, elevação e captura.
- Isolada implementação DPAPI em `Plataformas/Windows`.
- Adicionado provider Windows de Wi-Fi e contratos de leitor; ViewModel principal injeta `ILeitorDeRedesWifi`.
- Adicionada descoberta best-effort da tabela de vizinhos IPv6 em Windows/Linux/macOS.
- Localizador Nmap reconhece caminhos absolutos padrão nos três sistemas.

### Desempenho e robustez
- Scanner TCP opera com pool de trabalhadores limitado.
- Descoberta de hosts limita concorrência e faixa IPv4 em /22.
- Agregador de tráfego limita 4096 IPs e 4096 combinações de porta/protocolo.
- Leitura de tabela de vizinhos aplica timeout, cancelamento e limite da saída incremental.
- Mantidos limites de buffers, quadros, fluxos e amostras no serviço de captura.
- Corrigida duplicação de campo e overloads SNMPv3.

### Código, documentação e tema
- Removidos comentários C# e XAML.
- Renomeados tipos e métodos do domínio para português onde não quebra APIs externas/bindings.
- Atualizado tema para paleta inspirada no Visual Studio Code roxo.
- Adicionados manuais DOCX 05–09 e registros Markdown.

### Limitações
- WPF continua Windows-only; Avalonia não foi implementado.
- Linux/macOS ainda não possuem providers completos para Wi-Fi, segredo, portas/PID e captura homologada.
- Não foi possível executar build, restore, testes de runtime ou NuGet Audit nesta estação sem .NET SDK/MSBuild.
- A versão permanece preview de engenharia, não release de produção.

## 4.0.0-preview.3
- SNMPv3 authPriv, login/RBAC/aprovações, integração de monitoramento/roteamento e hardening Windows.

## 4.1.0-preview.7 — evolução NMS óptico e topologia física
- Adicionados modelos de elementos ópticos, leituras, métricas, canais DWDM e limites por perfil.
- Adicionado analisador de saúde óptica e cálculo de ocupação/capacidade de canais.
- Adicionados modelos de pontos físicos, trechos de fibra, enlaces L1/L2/L3/MPLS e evidências de descoberta.
- Adicionados testes de limites ópticos, ocupação DWDM e conversões THz/nm.
- Documentadas as lacunas de coleta real, MIBs proprietárias, LSDB/LSA, MPLS e comprovação do caminho físico.
- Build/testes não executados: SDK .NET ausente no ambiente desta atualização.

## 4.1.0-preview.9 — correlação OSPF, FDB e rotas IPv4

- Coleta CIDR IPv4 via IP-FORWARD-MIB, com fallback para a tabela IP-MIB legada.
- Métrica OSPF correlacionada por adjacência e interface, sem reutilizar o menor custo global.
- Correlação MAC/FDB até `ifIndex` e `ifName`/`ifDescr` por BRIDGE-MIB e IF-MIB.
- Capacidade nominal da interface associada às adjacências OSPF por `ifHighSpeed`/`ifSpeed`.
- Limite de quatro caminhadas SNMP simultâneas por equipamento.
- Documentação operacional em `Documentacao/ETAPA_09_CORRELACAO_OSPF_FDB_ROTAS.md`.


## 4.1.0-preview.10 — 24/12/2026

### Contingência ISP
- Adicionado simulador somente leitura para falha de enlace OSPF.
- Calcula caminho principal e alternativo após retirar o enlace em ambos os sentidos.
- Estima gargalo pela menor capacidade nominal conhecida no caminho; não interpreta capacidade nominal como banda livre.
- Correlaciona prefixos BGP anunciados por peers diretamente associados aos extremos e procura outros peers com o mesmo prefixo.
- Exibe ressalvas para FIB, convergência, política BGP, identidade dos roteadores e ausência de headroom.
- Execução do cálculo em background a partir de snapshots em memória, sem novas consultas SNMP.
- Adicionados testes automatizados para caminho alternativo, redundância BGP, enlace ausente, direção OSPF e métrica zero.
- Snapshot recebe alerta quando parcial, ausente ou com mais de cinco minutos; simulação é bloqueada durante uma coleta em andamento.

### Segurança e engenharia
- Simulação não envia comandos de configuração nem SNMP SET.
- Acesso protegido por `ConsultarMonitoramento`.
- Documentadas as referências RFC 2328, 4271, 8345, 8346, 8349, 9129, 9403 e 9522, além de NIST SP 800-82 e orientação CISA/FBI/NSA.
- Identificada versão mais recente de Lextm.SharpSnmpLib na galeria NuGet; atualização adiada até restore, auditoria e testes multiplataforma com SDK disponível.
- Build, NuGet Audit e testes runtime não foram executados neste ambiente sem .NET SDK/MSBuild.


## 4.1.0-preview.11 — 24/12/2026

### Camada física e contingência
- Adicionados modelos de portas físicas e conexões ponto a ponto, com slot, placa, ifName/ifIndex, tipo de meio, conector, velocidade, estados e referência a elemento óptico/canal DWDM.
- Conexões registram sentido, origem de evidência, confiança, confirmação, cabo, fibra, circuito, distância e atenuação.
- Correlacionador valida referências e calcula caminho físico sem presumir bidirecionalidade quando o sentido é desconhecido.
- Analisador correlaciona falha de porta com conexões, circuitos, enlaces lógicos e canais DWDM por IDs explícitos.
- Adicionados testes de validação, caminho físico e impacto de falha.

### Integração corporativa
- Contratos independentes de fornecedor para Excel, Power BI, CRM, ERP, ITSM, Data Warehouse e APIs genéricas.
- Exportador de inventário físico CSV UTF-8 com BOM e proteção contra formula injection; operação protegida por RBAC.
- Nenhuma integração SaaS autenticada é declarada como concluída nesta etapa; conectores Microsoft Graph, Power BI REST e CRM dependem de especificação de tenant, OAuth, permissões e produto.

### Homologação
- A execução de restore, build, testes e NuGet Audit permanece pendente do .NET SDK 10.0.405 ou superior.

## 4.1.0-preview.14 — inventário PON, GIS e integração operacional
- Modelos de OLT, portas PON e CTO georreferenciada com validação de coordenadas, capacidade e ocupação.
- Contratos para adaptadores de descoberta de acesso, CRM e mapas; mapeamento de IDs externos, fila e auditoria de sincronização.
- Adaptador Google Maps Routes API com chave externa, HTTPS, field mask, timeout e limite de payload.
- Exportador operacional CSV versionado para inventário, rotas, alarmes, diagnósticos, tráfego, profissionais, clientes, circuitos, OLT/PON e CTO.
- Tela WPF inicial para acesso PON e mapa óptico; mapa ainda ilustrativo, aguardando configuração do provedor e binding de dados.
- Três verificações Core adicionadas; build e execução permanecem pendentes de SDK .NET.


## 4.1.0-preview.16

### Revisão de engenharia e integridade
- Restringido ao assembly de testes o construtor que injeta autorização simulada no serviço de ordens; a API pública de produção exige sessão autenticada e valida correspondência de identidade.
- Restrito ao assembly interno o registro direto de metadados de evidência; o fluxo público passa pelo armazenador que valida extensão, MIME, assinatura, tamanho e SHA-256.
- Medições e evidências agora validam que a execução vinculada pertence à mesma ordem de serviço.
- Validados limites de identificação do instrumento e observações nas medições.
- Eventos de ordem passam a usar o `TimeProvider` injetado, permitindo relógio determinístico nos testes.
- Arquivo temporário da persistência JSON passa a usar nome aleatório e criação exclusiva (`CreateNew`), reduzindo colisão e risco de pré-criação do temporário.
- Adicionado teste de integridade para vínculo cruzado entre ordens e rejeição de valores não finitos.

### Limitações ainda abertas
- Compilação, execução dos testes, auditoria NuGet/SCA e análise dinâmica dependem de ambiente com SDK .NET 10 e acesso ao feed de pacotes.
- Persistência JSON continua sendo modo local/piloto: não fornece transação distribuída, concorrência entre processos, criptografia em repouso, backup gerenciado ou trilha inviolável.
- A interface de operação de campo ainda precisa ser ligada aos serviços e modelos; a existência do núcleo de serviço não significa fluxo visual completo.
- Adaptadores por fabricante, CRM/Excel/Power BI e descoberta real de OLT continuam sujeitos a conectores específicos e homologação.

## 4.1.0-preview.15

- Ordens de serviço de campo com workflow, atribuição, execução, medições, pendências e validação independente.
- Histórico sequencial, repositório JSON local e armazenador de evidências com SHA-256 e limites de segurança.
- Permissões específicas para técnico e contratos de adaptadores multifabricante/protocolos.
- Adaptador SNMPv3 genérico experimental para descoberta básica MIB-II.
- Testes Core adicionais e documentação da etapa 15.
- Limite conhecido: UI ainda não conectada; JSON local não é persistência multiusuário; adaptadores concretos por fabricante ainda precisam ser desenvolvidos e homologados.
