# Evolução NMS — inventário físico, transporte óptico e DWDM

## Escopo desta atualização

Esta etapa adiciona ao Core modelos tipados para elementos ópticos, leituras de telemetria, canais DWDM, limites por métrica, pontos físicos, trechos de fibra, enlaces por camada e evidências de descoberta. Também adiciona um analisador independente de fabricante para avaliar limites fornecidos por perfil e calcular a ocupação da capacidade configurada dos canais.

## O que já existe na base preview.6

- Inventário SNMP de dispositivos com endereço, fabricante, tipo, local, número de série, versão/credenciais SNMP e intervalo de coleta.
- Monitor SNMP com disponibilidade, uptime, CPU quando a MIB do equipamento permite, interfaces, tráfego, erros e vizinhanças.
- Coleta de rotas IPv4 pela IP-MIB, peers e atributos BGP pela BGP4-MIB legada, vizinhos OSPF e custos de interface, tabela MAC/FDB e ENTITY-MIB para número de série.
- Modelo de rotas BGP já armazena AS_PATH, MED, LOCAL_PREF e indicação de melhor rota quando a MIB retorna esses campos.
- Topologia lógica baseada em inventário, vizinhanças observadas e fluxos capturados.
- Cálculo de caminho mínimo sobre enlaces já conhecidos.

## Limitações identificadas que não devem ser confundidas com implementação completa

- A coleta OSPF atual não constrói a LSDB nem interpreta todos os tipos de LSA; lê vizinhos e custo de interface. Portanto ainda não oferece mapa completo da área OSPF.
- A coleta BGP atual usa a tabela BGP4-MIB legada e não modela integralmente Adj-RIB-In/Loc-RIB, comunidades, extended communities, multipath, políticas e famílias IPv6/VPN.
- Não há ainda coletor MPLS completo para LDP, LIB/LFIB, LSP, RSVP-TE, SR-MPLS e VPNs.
- A topologia atual não comprova o caminho físico de fibra. LLDP/CDP revelam vizinhança e portas, mas ODF, bandejas, emendas, fibras e circuitos exigem inventário físico ou integração com NMS óptico.
- Os modelos ópticos desta etapa não significam que a telemetria óptica esteja sendo coletada. A coleta depende de MIBs específicas, ENTITY-SENSOR-MIB, interfaces NETCONF/RESTCONF, APIs ou streaming telemetry suportados pelo fabricante e pelo modelo do equipamento.
- Não existem limites universais para RX/TX, OSNR, Q-factor, BER, temperatura ou bias current. Os limites precisam ser configurados por modelo, transceptor, taxa, modulação e perfil óptico.

## Contratos adicionados

### Transporte óptico

`ElementoOpticoInventariado` identifica transceptor, transponder, mux/demux, amplificador, OLT ou outro elemento. `LeituraOptica` registra métrica, valor, unidade, instante UTC, origem, canal e OID opcional. `CanalDwdm` descreve frequência, comprimento de onda, largura, capacidade, modulação e estado. `LimiteDeMetricaOptica` permite limites independentes por perfil.

`AnalisadorDeSaudeOptica` classifica uma leitura com base exclusivamente nos limites fornecidos. Também calcula a capacidade ativa/configurada dos canais e converte frequência (THz) e comprimento de onda (nm).

### Topologia física e lógica

`PontoFisicoDeRede` representa POP, rack, chassi, placa, porta, ODF, bandeja, emenda, caixa ou site. `TrechoDeFibra` registra cabo, fibra, distância, atenuação e circuito. `EnlaceInventariado` registra camada, protocolo, capacidade, VLAN/VRF, evidência, confiança e confirmação. A origem da evidência distingue inventário manual, SNMP, LLDP, CDP, NETCONF, API, NMS óptico, descoberta L2 e inferência.

## Próximas etapas técnicas

1. Criar repositório persistente e migrações para os novos modelos, com histórico temporal de leituras e retenção configurável.
2. Implementar perfis de fabricantes/modelos e catálogo de OIDs com mapeamento de unidade, escala, semântica e capacidade de leitura.
3. Implementar coletores SNMP para IF-MIB, ENTITY-MIB, ENTITY-SENSOR-MIB, optical transport MIBs e MIBs Huawei/Cisco/Nokia/Juniper/Datacom conforme documentação oficial de cada família.
4. Implementar adaptadores NETCONF/RESTCONF/API e streaming telemetry sem acoplar o Core ao fabricante.
5. Implementar descoberta e correlação física: LLDP/CDP + ifIndex/ifName + inventário de patching/ODF + circuitos ópticos; marcar claramente dados inferidos e confirmados.
6. Completar BGP com tabelas modernas e famílias IPv4/IPv6/VPN, e OSPF com LSDB/LSA e cálculo de SPF; implementar MPLS LDP/LIB/LFIB/LSP e RSVP-TE/SR conforme suporte do fabricante.
7. Criar testes com respostas SNMP simuladas e fixtures reais anonimizadas; depois homologar em equipamentos de laboratório.

## Validação desta etapa

Foram adicionados testes automatizados ao projeto `Tests/Core` para limites ópticos, ocupação DWDM e conversão frequência/comprimento de onda. O ambiente de trabalho usado para esta atualização não possui o SDK `dotnet`; portanto não foi possível executar restore, build, testes ou NuGet Audit. A atualização deve ser compilada e testada em ambiente com .NET SDK 10 antes de ser considerada homologada.
