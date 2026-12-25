# Preview 11 — correlação física, impacto de porta e base de integrações

## Objetivo

Evoluir a contingência para considerar a camada física e permitir correlacionar uma falha de porta com conexões físicas, circuitos, enlaces lógicos e canais DWDM conhecidos. Preparar contratos de intercâmbio corporativo sem acoplar o Core a um CRM ou serviço SaaS específico.

## O que foi acrescentado

### Inventário de portas

`PortaFisicaInventariada` registra ponto físico pai, fabricante, modelo, ifName, ifIndex, slot, placa, identificação da porta, meio físico, conector, velocidade, estado administrativo/operacional, elemento óptico associado e canal DWDM.

`ConexaoFisicaInventariada` representa a ligação entre duas portas e registra tipo, sentido, origem da evidência, confiança, confirmação, cabo, circuito, fibra, distância e atenuação.

O sentido é explícito. Uma conexão com sentido desconhecido não é tratada como bidirecional. Isso evita inventar continuidade óptica ou física.

### Correlação e contingência física

`CorrelacionadorDeTopologiaFisica` valida referências e encontra caminhos entre portas por menor quantidade de conexões (BFS). O caminho informa cada conexão, evidência, confiança e confirmação. É possível exigir que todos os trechos sejam confirmados. Nesta versão, o BFS não otimiza distância, atenuação, latência ou risco compartilhado.

`AnalisadorDeImpactoFisico` recebe uma porta com falha e correlaciona somente relações cadastradas: conexões diretamente ligadas à porta, identificadores de circuito, enlaces lógicos com o mesmo identificador de circuito e canais DWDM associados ao elemento óptico. Ainda não percorre recursivamente todos os ODFs, emendas e trechos de cabo até o cliente. Não infere rotas, fibras ou serviços ausentes do inventário.

A correlação por identificador de circuito depende de identificadores consistentes entre NMS, inventário físico e camada lógica. Correspondência textual exata é intencional nesta etapa; aliases e normalização serão tratados em catálogo próprio.

### Integrações corporativas

Foram definidos contratos neutros para destinos Excel, Power BI, CRM, ERP, ITSM, Data Warehouse e API genérica. `IConectorCorporativo` padroniza capacidade e envio de lotes. O lote contém nome do conjunto, versão de esquema, formato, conteúdo e SHA-256.

`ExportadorDeInventarioFisico` gera CSV UTF-8 com BOM, delimitador ponto e vírgula e proteção contra injeção de fórmulas em planilhas. A exportação exige a permissão `ExportarDados`.

**Importante:** esta etapa não autentica nem envia dados diretamente ao Microsoft Graph, Power BI ou CRM. Os conectores concretos exigem escolha do produto, tenant/ambiente, modelo de autenticação, escopos OAuth, política de rede e mapeamento de dados. Não serão armazenados tokens em texto puro nem incluídos segredos em logs.

## Regras de engenharia

- Não assumir que ifIndex é estável entre reinicializações ou substituições de placa; manter ifName, identificação do fabricante e histórico de observação.
- Não equiparar estado administrativo/operacional a potência óptica saudável.
- Não usar um limite universal de dBm, OSNR, BER ou Q-factor; os limites dependem de transceptor, taxa, modulação, alcance e perfil óptico.
- Não tratar capacidade nominal como banda livre.
- Não considerar conexão inferida como circuito físico confirmado.
- Preservar a separação entre inventário físico, topologia L2/L3/MPLS e serviços comerciais.
- Usar coleta assíncrona limitada, timeouts, cancelamento, cache com validade e processamento em lote para evitar sobrecarga dos equipamentos e do hardware local.

## Próxima evolução necessária

1. Adaptadores versionados para Huawei, Cisco, Nokia, Juniper e Datacom, usando MIBs, YANG, NETCONF, RESTCONF, APIs e streaming telemetry oficialmente suportados por família/modelo/versão.
2. Descoberta de chassis, slots, placas, portas e transceptores com ENTITY-MIB, IF-MIB, ENTITY-SENSOR-MIB e modelos específicos, preservando OID, escala, unidade e origem.
3. Adaptador de NMS óptico Huawei e equivalentes, com mapeamento de NE, board, port, ODF, direção, lambda, potência TX/RX, OSNR, FEC e alarmes conforme API disponível.
4. Inventário de ODF/DIO, bandejas, fibras, emendas, caixas, rotas de dutos e pares ópticos; suportar fibras A→B e B→A como recursos independentes quando aplicável.
5. Correlacionar caminho físico completo com LAG, VLAN, MPLS, LSP, BGP next-hop, RIB/FIB, VRF e serviço/cliente.
6. Implementar conectores Microsoft Graph/Excel, Power BI REST, CRM e ITSM com OAuth 2.0, menor privilégio, rotação de segredo, trilha de auditoria, retry com backoff e idempotência.
7. Persistência temporal, retenção, trilha de auditoria, RBAC por conjunto de dados e aprovação para exportação de dados sensíveis.

## Referências técnicas de base

- RFC 8345 — A YANG Data Model for Network Topologies.
- RFC 8346 — A YANG Data Model for Layer 3 Topologies.
- RFC 9129 — YANG Data Model for the OSPF Protocol.
- RFC 9403 — A YANG Data Model for RIB Extensions.
- RFC 7950 — The YANG 1.1 Data Modeling Language.
- RFC 6241 — Network Configuration Protocol (NETCONF).
- RFC 8040 — RESTCONF Protocol.
- ITU-T G.694.1 — Spectral grids for WDM applications: DWDM frequency grid.
- ITU-T G.698.2 — Amplified multichannel DWDM applications with single-channel optical interfaces.
- ITU-T G.709/Y.1331 — Interfaces for the optical transport network.
- IEC 60825 — Safety of laser products; observar requisitos aplicáveis ao trabalho com enlaces ópticos.

A aplicabilidade de normas ABNT/Anatel, contratos de compartilhamento de infraestrutura, LGPD e obrigações regulatórias deve ser validada conforme o serviço, a empresa, o contrato e a jurisdição. O software registra evidências e controles, mas não substitui parecer jurídico, projeto óptico ou procedimento de segurança do trabalho.

## Validação

Foram adicionados testes para referências inválidas, caminho físico, sentido, confirmação e impacto de falha de porta. A execução de restore, build, testes e NuGet Audit depende do SDK .NET 10 no ambiente de homologação.

## Documentação de fabricantes para os adaptadores

- Huawei iMaster NCE-T — página oficial de produto: https://e.huawei.com/ua/products/network-analysis/imaster-nce-t
- Huawei suporte técnico — artigos de operação U2000/WDM e medições TDC/RDC: https://info.support.huawei.com/network/ptmngsys/Web/tsrev_transport/en/content/transport/17_edesk_oa_low_gain/edesk_oa_low_gain_edesk003.html
- Cisco Optical Network Controller APIs: https://developer.cisco.com/docs/cisco-onc/
- Cisco Crosswork — adaptador Huawei NCE-T e recursos descobertos: https://www.cisco.com/c/en/us/td/docs/cloud-systems-management/crosswork-hierarchical-controller/adapters/9-0/Huawei_NCET_Adapters.html

A documentação do adaptador Cisco para Huawei NCE-T lista recursos de inventário e topologia óptica, portas físicas/ópticas e métricas Rx/Tx (mínimo, máximo e corrente) para versões e combinações suportadas. Ela é uma referência de mapeamento de dados, não autorização para assumir que qualquer release NCE-T expõe os mesmos endpoints ou campos.
