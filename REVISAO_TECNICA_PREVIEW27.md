# Revisão técnica — Netgatewaysaver 4.1.0-preview.27

## SNMPv2c Inform

- O interpretador aceita PDU InformRequest (`A6`) e normaliza a notificação com `Confirmada=true`.
- A resposta é uma Response-PDU (`A2`) com o mesmo Request-ID, ErrorStatus zero, ErrorIndex zero e a lista original de varbinds.
- A comunidade é validada por comparação em tempo constante antes de gerar a confirmação.
- O receptor envia a confirmação somente depois que o processador aceita/persiste o evento. Se o processamento falhar, não envia ACK, permitindo retransmissão pelo agente.
- Trap v1/v2c continua sem ACK, conforme a semântica do protocolo.
- O codec valida BER, comprimentos canônicos, limites e estrutura antes de produzir a resposta.

## Limites ainda existentes

- A confirmação implementada cobre somente SNMPv2c Inform. SNMPv1 não possui InformRequest.
- O receptor SNMPv3 Trap/Inform com USM ainda não está integrado ao socket. A biblioteca SharpSnmpLib instalada oferece APIs para mensagens e engine, mas a composição de transporte, usuários USM, engine ID/time, autenticação, privacidade e callback precisa ser implementada e testada em interoperabilidade antes de ser declarada funcional.
- A confirmação ainda precisa de teste de interoperabilidade com agentes de fabricantes diferentes e de carga/perda/retransmissão.
- Não há suporte a TLS para SNMP; SNMPv3 authPriv deve ser usado para confidencialidade e integridade quando disponível.

## Referências

- RFC 3416 — Version 2 of the Protocol Operations for SNMP, incluindo InformRequest e Response.
- RFC 3414 — User-based Security Model (USM) for SNMPv3.
- RFC 3826 — AES Cipher Algorithm in the SNMP User-based Security Model.
- RFC 7860 — HMAC-SHA-2 Authentication Protocols in USM.
- SharpSnmpLib 12.5.9 — API pública de mensagens SNMP e suporte a SNMPv3.

Esta revisão não declara conformidade integral com as RFCs. A confirmação SNMPv2c é uma implementação inicial que ainda exige homologação com agentes reais.
