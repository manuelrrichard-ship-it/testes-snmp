# Revisão técnica — Interfaces, BGP e contingência

**Base analisada:** pacote `testes-snmp.rar`, versão declarada `4.1.0-preview.8`.

## 1. Resultado executivo

A base já possui componentes úteis para um NMS de ISP: inventário, monitoramento SNMP, IF-MIB, SNMPv3, alarmes, descoberta LLDP/CDP, tabela FDB, coleta inicial de rotas, vizinhos BGP/OSPF, atributos BGP e cálculo de caminhos. A principal lacuna não é ausência total de coleta, mas a falta de correlação consistente entre camada física, interface, vizinhança, rota instalada, caminho e serviço.

A aplicação WPF principal já consulta interfaces remotas no `MonitorSnmp`. A tela de navegação **Interfaces** consultava somente adaptadores locais do computador através de `NetworkInterface.GetAllNetworkInterfaces()` em `Services/Interfaces.cs`. A tela **Monitoramento** já mostrava as interfaces SNMP do `SelectedDevice`, mas essa capacidade não estava exposta na aba Interfaces.

## 2. Alterações aplicadas nesta revisão

### 2.1 Aba Interfaces

- Mantida a visão **Computador local**, sem remover a funcionalidade existente.
- Adicionada a visão **Equipamento SNMP** na mesma página.
- A seleção do equipamento utiliza `Devices` e `SelectedDevice`, compartilhando o inventário e o estado já usados na página Monitoramento.
- A tabela remota usa `SelectedInterfaces` e permite selecionar uma interface individual.
- A seleção da porta reutiliza `SelectedInterface`, `InterfaceChart` e `InterfaceChartTitle`; portanto, o gráfico existente passa a estar disponível também nessa aba.
- Ao trocar o equipamento, a seleção da interface anterior é limpa para evitar manter uma porta de outro switch como selecionada.
- A tabela apresenta ifIndex, nome, descrição, estado, velocidade, entrada, saída, utilização e erros.
- A lista depende de o equipamento estar cadastrado, SNMP habilitado e possuir uma amostra válida. Não é uma consulta sob demanda independente: os valores refletem o último ciclo do `MonitorSnmp`, conforme `PollSeconds`.

### 2.2 Tabela BGP

- Aumentada a área vertical reservada às rotas BGP.
- Aplicado o estilo visual compartilhado das tabelas.
- Adicionadas as colunas Equipamento e Seleção.
- Prefixo, peer, next-hop e AS-PATH usam fonte monoespaçada para facilitar leitura e comparação.
- A melhor rota recebe destaque discreto e texto `MELHOR`; as demais aparecem como `Alternativa`.
- LOCAL_PREF e MED permanecem visíveis e ordenáveis.

### 2.3 Legibilidade

- Aumentado o contraste das fontes principais e secundárias.
- Cabeçalhos de tabela agora usam texto mais claro e peso semibold.
- Células receberam foreground explícito e tamanho de fonte consistente.
- Linhas alternadas receberam fundo sutil; a melhor rota BGP tem realce próprio.

### 2.4 Correção de contadores IF-MIB

Em `MonitorSnmp.LerInterfacesAsync`, a coleta passava a considerar contadores de 64 bits quando a caminhada de `ifHCInOctets` retornava dados, mesmo se `ifHCOutOctets` não estivesse disponível. Isso poderia exibir tráfego de saída como zero em agentes com exposição parcial da MIB. Agora o modo HC só é ativado quando as duas colunas estão disponíveis; caso contrário, a coleta usa os contadores de 32 bits para entrada e saída.

## 3. Como consultar Gi0/0/7

1. Cadastre o switch no Inventário, com IP de gerência, porta, versão e credenciais SNMP corretas.
2. Habilite SNMP e aguarde o ciclo de monitoramento.
3. Abra **Interfaces** → **Equipamento SNMP**.
4. Selecione o switch no campo Equipamento do inventário.
5. Localize `GigabitEthernet0/0/7` (ou o nome retornado pelo agente, como `Gi0/0/7`) e selecione a linha.
6. O gráfico inferior apresenta as séries já mantidas pelo monitor para o ifIndex selecionado.

O nome depende do que o equipamento publica em `IF-MIB::ifName`; quando não disponível, o coletor usa `ifDescr`. O ifIndex é a chave estável da interface dentro daquele agente, mas pode mudar após substituição/reconfiguração do equipamento. A identificação persistente deve combinar ID do dispositivo e ifIndex, e não apenas o nome da porta.

## 4. Achados críticos e melhorias necessárias

### 4.1 OSPF: custo atribuído incorretamente

Em `Services/ColetorDeRotas.cs`, os valores de `ospfIfMetricValue` são coletados e o menor custo encontrado é atribuído a **todas** as adjacências OSPF FULL daquele roteador. Isso não representa necessariamente o custo da interface usada por cada vizinho. O Dijkstra pode, portanto, calcular caminhos com custos incorretos.

**Ação necessária:** correlacionar cada vizinho com a interface OSPF local e o respectivo custo. Enquanto essa correlação não estiver implementada e validada por fabricante, o resultado do Dijkstra deve ser identificado como estimativa e não como caminho operacional garantido.

### 4.2 Rota IPv4: tabela legada

`ColetorDeRotas` consulta `IP-MIB::ipRouteTable` (`1.3.6.1.2.1.4.21.1`). É uma visão IPv4 antiga e não é suficiente para representar adequadamente tabelas CIDR modernas, múltiplos caminhos e cenários completos de encaminhamento.

**Ação necessária:** priorizar `IP-FORWARD-MIB::ipCidrRouteTable` ou a tabela de encaminhamento equivalente do fabricante, preservando prefixo, máscara, next-hop, ifIndex, protocolo, tipo, métrica e, quando exposto, identificador de rota/VRF. Planejar IPv6 separadamente.

### 4.3 FDB: número de porta não é necessariamente ifIndex

A coleta `BRIDGE-MIB::dot1dTpFdbTable` apresenta `dot1dTpFdbPort`, que é um índice de porta da bridge. O código o apresenta como `PortIndex`. Não se deve rotular esse valor como porta física sem correlacioná-lo com `dot1dBasePortIfIndex` e depois com `IF-MIB::ifName`.

**Ação necessária:** adicionar a tabela de mapeamento bridge-port → ifIndex → ifName e preservar VLAN/instância quando o equipamento expuser Q-BRIDGE-MIB.

### 4.4 BGP: recebida, melhor e instalada são estados diferentes

A tabela atual usa `BGP4-MIB::bgp4PathAttrTable` e o atributo `bgp4PathAttrBest`. Esse dado é útil, mas não deve ser interpretado isoladamente como prova de que a rota está instalada na RIB/FIB e encaminhando tráfego. O estado do peer, a política, o next-hop recursivo e a tabela de encaminhamento também precisam ser verificados.

**Ação necessária:** correlacionar prefixo e next-hop entre BGP, RIB e FIB; indicar claramente `recebida`, `melhor BGP`, `instalada` e `encaminhamento confirmado` como estados distintos, quando as fontes permitirem.

### 4.5 Limitação de AS_PATH

`DecodeAsPath` interpreta segmentos com ASN de 16 bits. A coleta não mostra um caminho AS4_PATH separado. Em redes com ASN de 4 bytes, a visualização pode ser incompleta ou depender da representação fornecida pelo agente.

**Ação necessária:** implementar leitura de `bgp4PathAttrAS4Path`/MIB equivalente e testes com ASNs acima de 65535; não truncar silenciosamente valores.

### 4.6 SNMPv3 duplicado no Core

A aplicação principal utiliza `Services/ClienteSnmpV3.cs` através de `Services/Snmp.cs`, incluindo SHA-256/384/512 e AES. Entretanto, existe uma segunda abstração em `Netgatewaysaver.Core/Services/Routing/Snmp/SnmpClient.cs` que lança `NotSupportedException` para SNMPv3. O `SnmpCredentials` desse caminho ainda tem comunidade padrão `public`.

Esse caminho não aparece integrado à tela principal, mas é um risco de manutenção: uma futura chamada ao `RoutingCollectionService` falhará em SNMPv3 apesar de a aplicação principal suportá-lo.

**Ação necessária:** unificar a coleta de roteamento em um único contrato que receba credenciais tipadas para v1/v2c/v3, remova a comunidade padrão e tenha testes de integração por versão. Não habilitar esse coletor Core para produção antes disso.

### 4.7 Desempenho da coleta

- `MonitorSnmp` limita a seis consultas concorrentes entre dispositivos, o que evita disparar uma tarefa sem limite para cada equipamento.
- A coleta de interfaces ainda faz várias caminhadas SNMP separadas. Em SNMPv3, cada GET/WALK realiza descoberta de Engine ID; a descoberta repetida adiciona latência e carga.
- `ColetorDeRotas` inicia sete caminhadas paralelas por equipamento. Em inventários grandes, isso pode gerar rajadas de UDP e aumentar carga de CPU/controle nos switches e roteadores.
- Há limites de quantidade de interfaces/linhas, mas a coleta de OIDs completos e a reconstrução de árvores podem consumir memória em inventários grandes.

**Ação necessária:** cache seguro de parâmetros de Engine SNMPv3 por endpoint/Engine ID; agrupar OIDs compatíveis; limitar concorrência por dispositivo e global; definir perfis de coleta (interface rápida, roteamento médio, inventário lento); armazenar snapshots com timestamp e validade; evitar reconstruir estruturas completas quando nada mudou.

### 4.8 Segurança

Pontos positivos identificados:
- autenticação local com PBKDF2-HMAC-SHA-256, salt individual e comparação em tempo constante;
- controle de acesso por função e aprovações com escopo/uso único;
- proteção de segredos por provedores específicos de plataforma;
- SNMPv3 com autenticação SHA-2 e privacidade AES;
- limites de tamanho/quantidade em diversos caminhos de entrada.

Melhorias necessárias:
- priorizar SNMPv3 `authPriv`; tratar v1/v2c como exceção legada com alerta explícito;
- restringir ACLs de gerência por origem e por função, sem expor UDP/161 à Internet;
- proteger também o arquivo local de inventário e trilhas de auditoria com permissões de sistema operacional explícitas;
- evitar registrar credenciais, comunidades, dados USM e conteúdo sensível em mensagens de exceção;
- aplicar rate limit e limites de tempo por dispositivo, além de cancelamento consistente;
- validar que operações de coleta/terminal/exportação continuam passando pelo RBAC no ponto de execução, não apenas na interface.

## 5. Arquitetura recomendada para contingência ISP

A contingência deve ser um módulo de análise, não um botão que muda BGP automaticamente.

### Camadas de dados

1. **Física:** equipamento, slot/porta, ifIndex, ifName, ifAlias, estado, velocidade, erros, descartes, óptica/SFP, potência TX/RX e enlace remoto.
2. **L2:** LLDP/CDP, bridge-port → ifIndex, VLAN, LAG/LACP, STP, MAC/FDB e caminho físico.
3. **IGP:** OSPF neighbor, estado FULL, Router ID, área, interface, custo e LSDB quando suportada.
4. **BGP:** peer, ASN local/remoto, estado, uptime, prefixos recebidos/anunciados, AS_PATH, LOCAL_PREF, MED, communities, next-hop e melhor rota.
5. **RIB/FIB:** rota selecionada, recursão do next-hop, interface de saída, VRF e ECMP.
6. **Serviços:** prefixos críticos, POPs, clientes/serviços associados, capacidade mínima e SLA.

### Cenários que o sistema deve avaliar

- perda de uma porta ou LAG;
- perda de um enlace físico/óptico;
- perda de vizinho OSPF;
- queda de sessão BGP com um upstream;
- perda de um POP ou equipamento de borda;
- indisponibilidade de um next-hop recursivo;
- desvio de tráfego para rota alternativa com capacidade insuficiente.

### Resultado operacional esperado

Para cada evento, apresentar: impacto provável, serviços/prefixos afetados, caminho primário, caminho alternativo, evidências e timestamps, capacidade estimada do caminho alternativo, dependências sem telemetria e grau de confiança. A ferramenta deve distinguir `confirmado`, `provável` e `não verificável` para não transformar falta de dados em falso positivo/negativo.

### Plano de implementação

**Etapa A — confiabilidade da telemetria:** corrigir OSPF cost, FDB mapping, RIB/FIB, AS4_PATH, estado e timestamp dos dados.

**Etapa B — correlação:** relacionar ifIndex/ifName, LLDP/CDP, LAG, vizinhos IGP, peer BGP e next-hop.

**Etapa C — dependências de serviço:** cadastro de prefixos críticos, POPs, clientes e capacidade mínima; associação com rotas e enlaces.

**Etapa D — simulador de falhas:** retirar virtualmente um enlace/peer/equipamento do grafo e recalcular alcance, capacidade e impacto sem alterar os equipamentos reais.

**Etapa E — runbooks:** gerar procedimentos sugeridos para NOC, validação pré/pós-contingência, evidências e trilha de auditoria.

## 6. Validação pendente

A revisão do código e a validação XML das duas telas/temas foram realizadas. O ambiente de análise não possui `dotnet`/MSBuild instalado; portanto, não foi possível executar build, testes automatizados ou auditoria NuGet. Antes de substituir o projeto em uso, executar no Windows com .NET 10 SDK:

```powershell
dotnet restore .\Netgatewaysaver.slnx --locked-mode
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore
dotnet test .\Tests\Netgatewaysaver.Tests.csproj -c Release --no-build
dotnet test .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release --no-build
dotnet list .\Netgatewaysaver.slnx package --vulnerable --include-transitive
```

Também validar com pelo menos um switch Cisco/Huawei/Datacom e um roteador de borda real, comparando ifIndex, nome de porta, counters, BGP best path, rota instalada e estado de encaminhamento com a CLI/NMS do fabricante.
