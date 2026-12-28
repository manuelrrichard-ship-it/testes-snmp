# Etapa 20 — ingestão Syslog e regras de eventos

## Objetivo

Adicionar uma base independente de fabricante para receber, interpretar, persistir e classificar eventos de rede, sem exigir equipamentos reais durante o desenvolvimento.

## Implementado

- Parser Syslog RFC 5424: PRI, versão, timestamp com timezone, hostname, aplicação, PID, MSGID, structured data e mensagem.
- Parser Syslog RFC 3164: PRI, timestamp legado, hostname e mensagem. Como o formato legado não informa ano nem timezone de forma confiável, `GeradoEmUtc` permanece nulo; o sistema preserva `RecebidoEmUtc` em UTC.
- Validação do PRI (0–191), UTF-8 estrito, tamanho máximo de datagrama de 8192 bytes, campos estruturados e cabeçalho.
- Modelo normalizado com facilidade, severidade, origem, host, aplicação, mensagem, structured data e marcação de dados simulados.
- Regras configuráveis por severidade máxima, facilidade, hostname e trecho da mensagem; a primeira regra correspondente é aplicada.
- Repositório JSON com deduplicação por ID, gravação em arquivo temporário e substituição atômica, consulta por intervalo e limites de leitura/quantidade.
- Receptor UDP com allowlist obrigatória de IPs de origem, fila limitada, processamento desacoplado e contadores de datagramas, origens bloqueadas, mensagens inválidas, descarte por fila cheia e falhas do consumidor.
- Cinco verificações Core: RFC 5424, RFC 3164, rejeição de entradas inválidas, correspondência de regras e persistência/deduplicação JSON.

## Segurança e operação

- A allowlist reduz a superfície de recebimento, mas não autentica criptograficamente o emissor: endereços UDP podem ser falsificados em determinados cenários. Syslog UDP não oferece confidencialidade nem entrega confiável. Usar apenas em redes de gerenciamento controladas, com ACL/firewall e segmentação.
- Para transporte confiável e protegido, planejar Syslog sobre TLS conforme RFC 5425 e autenticação/identidade de origem; o receptor TLS não faz parte desta etapa.
- A fila tem capacidade limitada. Quando cheia, datagramas são descartados e contabilizados; UDP também pode perder pacotes na rede. O NOC deve monitorar `EventosDescartados` e `EventosInvalidos`.
- O receptor exige allowlist explícita de 1 a 1024 IPs específicos; endereços wildcard não são aceitos. O callback de processamento não deve executar trabalho bloqueante longo. Persistência e regras devem ser chamadas com cancelamento e tratamento de falhas.
- O repositório JSON regrava o arquivo inteiro a cada evento e mantém lock apenas no processo. É adequado à fase de desenvolvimento/laboratório, não a ingestão contínua de alto volume ou múltiplos processos.
- As regras atuais classificam eventos, mas não criam automaticamente incidentes, notificações ou correlação temporal. Isso será uma etapa posterior.
- Não há interface gráfica conectada ao receptor nesta etapa; o serviço pode ser integrado ao host e ao painel de eventos posteriormente.

## Referências

- RFC 5424 — The Syslog Protocol.
- RFC 3164 — The BSD Syslog Protocol (formato legado amplamente utilizado).
- RFC 5425 — Transport Layer Security (TLS) Transport Mapping for Syslog.
- RFC 6587 — Transmission of Syslog Messages over TCP (enquadramento TCP).

As referências orientam a implementação do protocolo; não constituem declaração de conformidade formal nem substituem testes de interoperabilidade com os equipamentos e coletores usados no ambiente.

## Próximas etapas

- Receptor SNMP Trap v1/v2c e integração de traps SNMPv3 por biblioteca compatível.
- Syslog TCP/TLS e enquadramento RFC 6587/RFC 5425.
- Motor de incidentes com deduplicação, janela temporal, correlação, dependências e escalonamento.
- Notificações por e-mail, webhook e integrações corporativas.
- Tela de eventos com filtros, pesquisa, acknowledgement, histórico e RBAC.
