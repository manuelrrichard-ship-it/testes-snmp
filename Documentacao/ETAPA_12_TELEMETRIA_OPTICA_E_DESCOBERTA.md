# Preview 12 — ingestão e qualidade da telemetria óptica

## Objetivo

Criar uma fronteira de ingestão independente do fabricante para receber leituras ópticas provenientes de SNMP, NMS, NETCONF/RESTCONF ou APIs de controladores. A etapa não presume que um equipamento forneça todas as métricas nem define thresholds universais.

## Implementado

- `LeituraOpticaRecebida`: inclui a leitura original, fonte, ID idempotente da amostra, timestamp de recepção e perfil do equipamento.
- `ProcessadorDeTelemetriaOptica.ValidarLote`: valida IDs, timestamps UTC, finitude, indicador de validade, janela temporal e compatibilidade da unidade com a métrica.
- Deduplicação limitada a 100.000 identificadores recentes para impedir crescimento ilimitado de memória. Ao atingir o limite, IDs mais antigos saem da janela; a idempotência histórica permanente depende de persistência externa.
- `AvaliarAtualidade`: detecta métrica sem amostra, leitura vencida, quantidade de amostras na janela e variação absoluta/percentual. Não interpreta tendência como falha sem perfil e limites de engenharia.
- Testes para unidade incompatível, deduplicação, telemetria desatualizada e tendência de potência RX.

## Integração de descoberta

A próxima camada de adaptadores deve mapear:

- ENTITY-MIB (RFC 6933): chassi, módulos e associação entre componentes físicos e interfaces.
- ENTITY-SENSOR-MIB (RFC 3433): valor de sensor, tipo, escala, precisão, unidade e estado operacional.
- IF-MIB (RFC 2863): interface lógica, ifIndex, ifName, estado e contadores.
- SNMPv3 USM (RFC 3414); quando suportado pelo agente e pela biblioteca, avaliar SNMP sobre TLS/DTLS (RFC 6353).

Não se deve interpretar um sensor genérico de temperatura/tensão como potência óptica. A associação de sensor a transceptor/porta precisa ser demonstrada pelo índice físico, entidade e documentação da MIB do fabricante.

## Integração NMS de transporte

A arquitetura prevê adaptadores versionados para Huawei iMaster NCE-T e Cisco Optical Network Controller. O NCE-T divulga inventário, recursos e saúde de fibra/canal; as APIs T-API do Cisco ONC expõem modelos de topologia, inventário, alarmes e monitoramento de desempenho. Cada versão deve ter esquema validado, autenticação e testes contratuais específicos.

A documentação pública do Cisco Crosswork para o adaptador Huawei NCE-T indica suporte de descoberta de inventário/topologia para versões específicas V100R023C10 e V100R024C10. Isso não deve ser generalizado a qualquer release do NCE-T.

## Segurança e desempenho

- A ingestão não executa SET nem provisionamento.
- Não desabilitar validação TLS; não aceitar certificados inválidos.
- Credenciais ficam fora dos modelos de telemetria e dos logs.
- Aplicar timeout, cancelamento, concorrência limitada, paginação e backoff no adaptador.
- Preservar valor bruto, unidade, escala, OID/path, origem, perfil e timestamp.
- Persistir deduplicação, histórico e auditoria fora da memória do processo em implantação de produção.

## Limitações

Esta etapa ainda não implementa sessão SNMP para ENTITY-SENSOR-MIB, cliente Huawei NCE-T ou Cisco ONC. O processador recebe leituras já normalizadas por um adaptador futuro. A variação temporal é descritiva e não constitui cálculo de OSNR, margem de potência, orçamento óptico ou diagnóstico de falha.

## Referências

- RFC 6933 — Entity MIB (Version 4).
- RFC 3433 — Entity Sensor MIB.
- RFC 2863 — The Interfaces Group MIB.
- RFC 3414 — User-based Security Model for SNMPv3.
- RFC 6353 — TLS Transport Model for SNMP.
- ITU-T G.697 (08/2026) — Optical monitoring for DWDM systems; edição em vigor no catálogo ITU-T consultado.
- Cisco Optical Network Controller API 26.1.1 — REST APIs e T-API/RESTCONF.
- Huawei iMaster NCE-T — documentação de produto e recursos ópticos.

