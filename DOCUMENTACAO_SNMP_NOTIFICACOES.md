# Recepção de notificações SNMP

## Escopo desta versão

O `InterpretadorDatagramaSnmpV1V2c` interpreta mensagens SNMPv1 Trap e SNMPv2c Trap recebidas pelo receptor UDP. O interpretador valida a estrutura BER, a versão, a comunidade configurada, o tipo de PDU, os comprimentos, os OIDs e os limites dos varbinds antes de produzir o modelo interno `NotificacaoSnmp`.

A comunidade é utilizada exclusivamente durante a validação em memória. Ela não integra o modelo de notificação, o evento normalizado ou o histórico de incidentes.

## Configuração

A aplicação deve fornecer ao interpretador uma coleção explícita de comunidades autorizadas. Não configure comunidades padrão em código-fonte, arquivos versionados, exemplos de produção ou logs. Em produção, obtenha o segredo de um mecanismo protegido do sistema operacional ou de um cofre de segredos e limite sua distribuição aos processos que realmente recebem notificações.

O receptor UDP deve escutar somente na interface de gerenciamento planejada. Configure também `OrigensPermitidas` com os endereços dos agentes autorizados. Uma lista vazia não restringe a origem e deve ser usada apenas em laboratório isolado.

## Regras de interpretação

- SNMPv1 usa versão `0` e PDU Trap `A4`.
- SNMPv2c usa versão `1` e PDU Trap `A7`.
- Trap v2c exige os dois primeiros varbinds na ordem definida pelo protocolo: `sysUpTime.0` como `TimeTicks` e `snmpTrapOID.0` como `ObjectIdentifier`.
- Trap v1 deriva o OID de notificação dos campos `generic-trap`, `specific-trap` e `enterprise`.
- O modelo marca Trap como não confirmado. Trap UDP não possui confirmação de entrega.
- `InformRequest` não é aceito nesta implementação. Seu suporte exige resposta protocolar, controle de duplicidade e política de reenvio.
- SNMPv3 não é aceito por este interpretador. Não há decodificação USM, autenticação, privacidade ou proteção contra replay nesta versão.

## Segurança e operação

SNMPv1 e SNMPv2c transportam a comunidade sem proteção criptográfica. O uso deve ficar restrito a uma rede de gerenciamento isolada, com ACLs nos equipamentos, filtragem de origem e controles de acesso na infraestrutura. Para redes não confiáveis, adote SNMPv3 com autenticação e privacidade, após homologar algoritmos e interoperabilidade nos fabricantes envolvidos.

O parser impõe tamanho máximo de datagrama, rejeita comprimentos BER indefinidos ou não canônicos, limita varbinds e campos, verifica comprimentos de tipos numéricos, preserva valores `Opaque` como bytes representados em hexadecimal quando necessário e exige consumo integral das estruturas. Falhas de interpretação e comunidades inválidas são contabilizadas como datagramas rejeitados pelo receptor.

A fila de recepção é limitada. Sob saturação, o receptor descarta o datagrama e incrementa o contador de rejeições; a operação deve monitorar esse contador para identificar perda de notificações e ajustar capacidade, taxa de processamento ou política de coleta.

## Referências normativas

- RFC 1157 — Simple Network Management Protocol (SNMPv1): https://www.rfc-editor.org/rfc/rfc1157
- RFC 3416 — Version 2 of the Protocol Operations for SNMP: https://www.rfc-editor.org/rfc/rfc3416
- RFC 3417 — Transport Mappings for SNMP: https://www.rfc-editor.org/rfc/rfc3417
- RFC 3584 — Coexistence between SNMP versions: https://www.rfc-editor.org/rfc/rfc3584
- RFC 3414 — User-based Security Model (USM) for SNMPv3: https://www.rfc-editor.org/rfc/rfc3414
- RFC 3826 — AES Cipher Algorithm in the SNMP User-based Security Model: https://www.rfc-editor.org/rfc/rfc3826
- RFC 7860 — HMAC-SHA-2 Authentication Protocols in USM: https://www.rfc-editor.org/rfc/rfc7860

## Estado de validação

Os testes de vetor fixo para Trap v1/v2c, comunidade não autorizada e pacote truncado estão registrados no projeto. Eles ainda precisam ser executados em ambiente com SDK .NET 10, seguidos por testes de integração UDP, fuzzing do parser, análise de dependências e homologação com agentes de fabricantes distintos.
