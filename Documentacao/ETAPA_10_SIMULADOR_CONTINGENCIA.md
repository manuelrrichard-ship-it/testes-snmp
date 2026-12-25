# Etapa 10 — Simulador inicial de contingência ISP

Versão: 4.1.0-preview.10  
Data: 24/12/2026  
Escopo: simulação local, somente leitura, baseada nos dados SNMP já coletados.

## O que foi implementado

- Serviço `AnalisadorDeContingencia` sem dependência de UI ou de rede.
- Retirada lógica de um enlace OSPF informado pelos dois extremos.
- Cálculo do caminho principal e do caminho alternativo com Dijkstra.
- Retirada de todas as adjacências coletadas entre os dois extremos, nos dois sentidos. O custo de cada direção permanece o custo anunciado pelo roteador de origem; a ferramenta não espelha custo automaticamente.
- Cálculo do custo acumulado e do menor valor de capacidade nominal conhecida no caminho.
- Correlação conservadora de prefixos BGP quando o endereço do peer coincide exatamente com um dos extremos informados.
- Contagem de outros peers que anunciam o mesmo prefixo na coleta atual.
- Alertas explícitos quando a topologia não contém o enlace, quando não há caminho alternativo, quando a capacidade não foi coletada e quando a FIB não foi confirmada.
- Custo OSPF zero ou inválido é excluído do caminho, pois o RFC 2328 exige custo de saída positivo.
- Avisos de snapshot inexistente, coleta parcial e snapshot com mais de cinco minutos.
- Painel na aba Roteamento OSPF/BGP. Os campos de extremo devem receber os valores exatamente como aparecem nas colunas Roteador e Vizinho da tabela de adjacências OSPF. Origem e destino do tráfego são os campos do cálculo Dijkstra.
- Execução do cálculo fora da thread visual, usando cópias dos snapshots coletados. A simulação não dispara consultas SNMP adicionais.
- Testes para caminho alternativo, prefixo BGP redundante, enlace ausente, direcionalidade e custo OSPF zero.

## Limites operacionais importantes

Este módulo é um simulador inicial, não um oráculo de convergência nem uma ferramenta de mudança de configuração.

1. A topologia disponível deriva das adjacências OSPF coletadas por SNMP. Ela não é ainda uma LSDB completa e sincronizada entre todos os roteadores/áreas. O snapshot é marcado como parcial se algum equipamento habilitado não responder e como desatualizado após cinco minutos.
2. A identidade dos nós usa os valores `From` e `To` atualmente produzidos pelo coletor. Endereço de gerenciamento, endereço da interface OSPF e Router ID podem ser diferentes. Antes de usar em produção, precisamos criar uma identidade canônica de roteador (preferencialmente Router ID + inventário) e mapear endereços de interface para esse nó.
3. A correlação BGP atual é deliberadamente exata: compara `PeerAddress` com os extremos do enlace. Se o peer BGP não for diretamente um dos extremos, o prefixo não será atribuído ao enlace. Ausência de resultado não significa ausência de impacto.
4. A contagem de outro peer anunciando o mesmo prefixo não prova que o caminho alternativo será selecionado. Políticas, LOCAL_PREF, AS_PATH, MED, comunidades, next-hop recursivo, route-target/VRF, filtros, graceful restart e estado da sessão podem alterar o resultado.
5. Capacidade apresentada é nominal (ifSpeed/ifHighSpeed) e não capacidade livre. Não há ainda cálculo de headroom, tráfego por direção, QoS, reservas, oversubscription nem engenharia de tráfego.
6. O coletor atual não oferece confirmação universal da FIB em todos os fabricantes. A RIB recebida por SNMP e os atributos BGP não devem ser tratados como prova de encaminhamento efetivo.
7. OSPF pode ter ECMP. Esta primeira versão apresenta um caminho de menor custo, não todos os caminhos de custo igual.
8. O cálculo assume enlace simétrico para remoção da falha. Enlaces assimétricos, circuitos unidirecionais, LAG parcial, SRLG, DWDM e falha de equipamento inteiro exigem modelagem própria.

## Segurança e governança

- A simulação é somente leitura; não envia SNMP SET, CLI, SSH, NETCONF ou RESTCONF.
- Exige permissão `ConsultarMonitoramento` e registra o recurso `roteamento:simulacao-contingencia` na verificação de acesso.
- O resultado inclui ressalvas e não autoriza execução de mudança.
- Para futura automação, exigir aprovação explícita, RBAC, MFA, dupla validação, plano de rollback, janela de mudança, pré-checagens, pós-checagens e trilha de auditoria imutável.
- Não persistir credenciais SNMP/SSH em relatórios ou logs.
- Manter SNMPv3 authPriv, views VACM de leitura mínima, ACL de gerência e rede de gerenciamento segregada; desabilitar SNMPv1/v2c quando o parque permitir.

## Algoritmo e desempenho

- Dijkstra com fila de prioridade: O((V + E) log V) em grafos esparsos.
- O grafo é montado em memória a partir de arrays copiados do último snapshot; não há polling por aresta.
- A simulação remove as arestas correspondentes em ambos os sentidos, caso ambas tenham sido coletadas. O grafo preserva arestas direcionadas e custos por interface de origem, pois os custos OSPF podem ser assimétricos.
- A análise de prefixos agrupa rotas BGP por prefixo e conta peers distintos fora dos extremos.
- O cálculo é executado fora da thread de UI para evitar congelamento visual em topologias maiores.
- Limites de coleta SNMP permanecem separados do cálculo local. Não aumentar concorrência de polling apenas para executar simulações.

## Referências normativas e de engenharia

- RFC 2328 — OSPF Version 2: LSDB, SPF, custos, adjacências e ECMP. O custo de saída é direcional e deve ser positivo.
- RFC 4750 — OSPFv2 MIB (substitui RFC 1850): vizinhos, interfaces, métricas e LSDB via SNMP.
- RFC 4271 — BGP-4: seleção de rotas, atributos e propagação de reachability.
- RFC 8345 — modelo genérico de topologia: nós, links, termination points e camadas.
- RFC 8346 — modelo de topologia Layer 3.
- RFC 8349 — modelo YANG de roteamento e RIB.
- RFC 9129 — modelo YANG operacional/configurável para OSPFv2/v3.
- RFC 9403 — extensões de RIB, incluindo múltiplos next-hops.
- RFC 9522 — princípios de engenharia de tráfego; capacidade e atributos de enlaces precisam ser tratados explicitamente.
- NIST SP 800-82 Rev. 3 — segurança de OT, com ênfase em disponibilidade, confiabilidade e requisitos operacionais.
- CISA/FBI/NSA et al., Enhanced Visibility and Hardening Guidance for Communications Infrastructure (2024).
- CISA KEV — priorização de vulnerabilidades comprovadamente exploradas.

## Auditoria de dependências

O Core fixa `Lextm.SharpSnmpLib` 12.5.9. A página NuGet consultada em 24/12/2026 já lista 12.5.11 como versão posterior. Esta etapa não atualiza automaticamente dependências porque o ambiente de geração não possui SDK .NET para restaurar, executar NuGet Audit e validar a matriz multiplataforma. Próxima ação: avaliar changelog e advisories, atualizar versão e `packages.lock.json` com `dotnet restore`, depois executar build e testes em Windows/Linux/macOS.

## Validação pendente no ambiente do desenvolvedor

- `dotnet restore Netgatewaysaver.slnx --locked-mode`
- `dotnet build Netgatewaysaver.slnx -c Release --no-restore`
- `dotnet run --project Tests/Core/Netgatewaysaver.Core.Tests.csproj -c Release`
- `dotnet test Netgatewaysaver.slnx -c Release`
- Testar com pelo menos dois fabricantes e validar os valores reais de `From`, `To`, Router ID, ifIndex e peer BGP.

## Próximas etapas necessárias para contingência confiável

1. Identidade canônica de roteador e inventário de endereços/Router IDs.
2. Coleta de LSDB/LSA por fabricante ou modelo YANG quando suportado.
3. Coleta explícita da RIB e FIB, distinguindo rota recebida, selecionada e instalada.
4. Modelagem de VRF, ECMP, LAG, VLAN, MPLS/SR, SRLG e camada DWDM.
5. Métricas de tráfego por direção, utilização, erros, descartes, QoS e capacidade reservada.
6. Catálogo de serviços e prefixos críticos, com dependências e SLA.
7. Simulação de falha de nó, enlace, POP, upstream e domínio de risco compartilhado.
8. Relatório de impacto, evidências, confiança dos dados e procedimento NOC de mudança/rollback.
