# Plano de interoperabilidade SNMP — Preview 28

## Objetivo

Definir uma matriz reproduzível para validar o cliente SNMPv3, o inventário IF-MIB/LLDP-MIB e o receptor SNMPv3 Trap/Inform incluído nesta prévia. A existência deste plano não significa que os equipamentos tenham sido testados.

## Perfis mínimos

| Família | Protocolo | Perfil inicial | Resultado esperado |
|---|---|---|---|
| Net-SNMP | v3 authPriv | SHA-256/AES | sysObjectID, IF-MIB e LLDP quando habilitado |
| Cisco IOS/IOS-XE | v3 authPriv | SHA-256/AES | Identificação por PEN 9 e IF-MIB |
| Huawei VRP | v3 authPriv | SHA-256/AES | Identificação por PEN 2011 e IF-MIB |
| ZTE | v3 authPriv | SHA-256/AES | Identificação por PEN 3902 e IF-MIB |
| Juniper Junos | v3 authPriv | SHA-256/AES | Identificação por PEN 2636 e IF-MIB |
| MikroTik RouterOS | v3 authPriv | SHA-256/AES | Identificação por PEN 14988 e IF-MIB |
| Nokia | v3 authPriv | SHA-256/AES | Identificação por PEN 94/637/3729/6527/7483 conforme sysObjectID real |
| Datacom DM706C | v3 authPriv | PEN 3709; MIBs do manual DM706C, seção 5.2 | Perfil documentado somente para DM706C; validar firmware e MIBs fornecidos com a unidade |

## Pré-condições de segurança

- Usar VLAN/rede de gerência isolada e ACL permitindo UDP/161 somente a partir do host de gestão.
- Criar usuário SNMPv3 dedicado, privilégio mínimo de leitura e view limitada às MIBs necessárias.
- Usar SHA-256 ou superior e AES; evitar MD5, SHA-1 e DES em novas implantações.
- Credenciais distintas por domínio administrativo e guardadas em cofre, nunca em logs ou repositório.
- Não executar WALK amplo em horário de pico; começar com limite de 128 OIDs, timeout controlado e concorrência baixa.
- Confirmar NTP e consistência de Engine ID/boots/time nos testes SNMPv3.

## Casos de teste do cliente

1. GET de sysDescr, sysObjectID, sysName e sysUpTime.
2. GETBULK de IF-MIB com 10 repetições e limites progressivos.
3. Comparar ifName/ifDescr/ifAlias, ifType, ifMtu, ifPhysAddress e ifAdminStatus/ifOperStatus com CLI do equipamento.
4. Após reboot, verificar se ifIndex mudou; a correlação permanente deve usar atributos de interface e, quando suportado, ENTITY-MIB.
5. Validar ifHighSpeed em portas 10G/25G/40G/100G; ifSpeed não deve ser usado como valor confiável acima de 4,294,967,295 bit/s.
6. Comparar ifHCInOctets/ifHCOutOctets com contadores de interface do equipamento.
7. LLDP: chassis ID, port ID, sysName e porta local devem coincidir com o vizinho conectado.
8. Negar usuário inválido, senha incorreta, algoritmo não suportado e view sem OID autorizado.
9. Simular timeout, perda, REPORT de usuário/engine e agente que retorna `tooBig`.
10. Repetir coleta após reinício do agente e verificar que Counter64 não seja tratado como delta negativo.
11. Validar wrap Counter32 com polling menor que o período de volta; quando o intervalo permitir múltiplas voltas, a taxa deve ser omitida.
12. Validar reset de contador e taxa acima de 125% da velocidade nominal como amostra de qualidade inválida.

## Casos de teste do receptor SNMPv3 (implementação incluída; homologação pendente)

1. Trap authPriv com usuário autorizado, SHA-256/384/512 e AES-128; authNoPriv/noAuthNoPriv devem ser rejeitados.
2. Inform authPriv e Response-PDU autenticada, preservando message ID, request-id, varbinds, engine ID/boots/time e contexto.
3. Usuário desconhecido, digest inválido, mensagem truncada e algoritmo incompatível.
4. Engine boots/time fora da janela de timeliness de 150 segundos devem ser rejeitados.
5. Context name inesperado deve ser rejeitado; contextEngineID deve respeitar o valor fixado no perfil ou wildcard quando não configurado.
6. Reenvio do mesmo Inform deve receber ACK novamente e manter Event ID determinístico, sem duplicar a ocorrência correlacionada.
7. ACL por origem, tamanho máximo, taxa por origem e backpressure da fila.
8. Os testes automatizados usam mensagens authPriv construídas com SharpSnmpLib para validar Trap com SHA-256/384/512 e Inform/ACK com SHA-256 em memória; o teste de retransmissão troca messageID, exige Event ID estável, novo ACK e incidente único. São testes de contrato entre os componentes da aplicação, não testes de interoperabilidade com agentes independentes. Ainda precisam ser executados no CI e complementados por PCAP de agente externo.

## Outros testes de integração

- Syslog TCP: RFC 6587 octet-counting e enquadramento LF, TLS 1.2/1.3, certificado de servidor válido/inválido, mTLS opcional com cadeia de certificado do cliente, timeout, conexões por origem e fila limitada.
- Webhook: hostname fora da allowlist, DNS para loopback/private/link-local/reserved, DNS rebinding, assinatura HMAC alterada, timestamp expirado e deduplicação persistente no consumidor.
- SMTP: servidor simulado deve cobrir STARTTLS ausente, certificado inválido, falha AUTH, respostas multilinha inconsistentes, rejeição de destinatário, timeout e fechamento prematuro. Os testes atuais cobrem validação de configuração, não uma sessão SMTP fim a fim.
- Outbox: retry/backoff, falha permanente, arquivamento, restauração idempotente e reprocessamento explícito.
- NOC: cache de leitura invalidado após escrita externa e resumo agregado por estado/severidade.

## Ferramentas de laboratório

- Net-SNMP `snmpget`, `snmpwalk`, `snmpbulkget`, `snmptrap`, `snmpinform` e `snmptrapd`.
- Agente simulado compatível com SNMPv3 para testes automatizados isolados.
- Captura PCAP para verificar versão, flags, PDU, Request-ID e resposta sem registrar segredos.
- Matriz de firmware, modelo, configuração de view, algoritmos, resultado e data de teste assinada pelo responsável técnico.

## Critérios de aprovação

- Nenhuma credencial ou chave em log/PCAP de evidência compartilhada.
- Resultado de interface e vizinhança comparado com CLI/GUI oficial do equipamento.
- Sem divergência de contadores/unidades/estado operacional.
- ACK Inform verificado em captura e pelo agente de origem.
- Mensagens fora da janela USM rejeitadas e retransmissões idempotentes com ACK repetível validadas.
- Build Release e testes automatizados executados no CI com SDK .NET 10. O harness da Preview 28 registra 90 verificações; elas não foram executadas neste ambiente.
