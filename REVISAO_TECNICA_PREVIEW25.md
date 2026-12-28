# Revisão técnica — Preview 25

## Escopo desta entrega

Esta versão amplia a ingestão de eventos e a operação NOC com Syslog sobre TCP/TLS, envio de webhook HTTPS com allowlist de hostname, orquestração de descoberta com concorrência limitada, adaptador simulado e resumo operacional de incidentes.

## Referências técnicas

- RFC 5424: formato de mensagem Syslog.
- RFC 6587: transporte Syslog sobre TCP. Nesta versão foi implementado o enquadramento octet-counting; o enquadramento por delimitador não é aceito.
- RFC 5425: transporte Syslog sobre TLS. O receptor usa TLS 1.2/1.3 e exige certificado de servidor quando TLS está habilitado.
- RFC 3414, RFC 3826 e RFC 7860: referências para o futuro receptor SNMPv3 USM. O cliente SNMPv3 existente não equivale a um receptor de Trap/Inform SNMPv3.
- OWASP SSRF Prevention Cheat Sheet: destino webhook limitado a HTTPS e hostname explicitamente autorizado; redirecionamentos automáticos desabilitados.

## Controles implementados

- Allowlist explícita de IPs para o listener TCP/TLS.
- Fila limitada e limite de conexões simultâneas derivado da capacidade configurada.
- Limite de tamanho por mensagem e leitura de quadro com tamanho declarado.
- Cancelamento cooperativo e métricas de mensagens inválidas, descartadas e falhas de processamento.
- Webhook somente HTTPS, host autorizado, sem redirecionamento automático, sem cookies e com timeout.
- Descoberta limitada a 4096 alvos, concorrência configurável, timeout por alvo e rejeição de endereços duplicados.
- Marcação explícita de dados simulados.

## Limitações conhecidas

- O receptor Syslog TCP/TLS implementa enquadramento RFC 6587 octet-counting, não o modo delimiter-based.
- O receptor TLS não exige certificado de cliente (mTLS); a restrição de origem é por allowlist IP. mTLS pode ser acrescentado quando houver gestão de certificados de cliente.
- O adaptador de descoberta incluído é simulado. Não executa varredura ICMP, SNMP, SSH ou APIs de fabricantes.
- O webhook é o primeiro canal de notificação; SMTP/e-mail, retry com backoff, fila persistente e assinatura HMAC ainda não estão implementados.
- Não foi implementado ACK SNMP Inform. O interpretador rejeita Inform enquanto não existir resposta protocolar correta.
- Não foi implementado receptor SNMPv3 Trap/Inform com USM. Não reutilizar o cliente SNMPv3 como se fosse um receptor.
- O resumo NOC agrega incidentes persistidos; não é ainda um painel gráfico integrado ao shell desktop.
- O JSON continua adequado ao modo local/piloto com um escritor coordenado por processo; não é armazenamento distribuído multi-host.

## Validação

Foram adicionados quatro testes ao harness Core para descoberta simulada, duplicidade de alvos, política HTTPS do webhook e validação de configuração do listener TCP/TLS. O total registrado no harness Core passa a 65. A execução, compilação, restore e auditoria NuGet dependem do SDK .NET 10 e devem ocorrer no ambiente de desenvolvimento antes de homologação.
