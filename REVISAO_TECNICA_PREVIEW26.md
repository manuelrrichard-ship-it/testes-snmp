# Revisão técnica — Netgatewaysaver 4.1.0-preview.26

## Escopo desta revisão

Esta versão fortalece dois caminhos operacionais: recepção Syslog TCP/TLS e entrega de notificações. A persistência continua em JSON, sem introduzir banco de dados.

## Syslog TCP/TLS

- Mantém enquadramento RFC 6587 por octet-counting.
- Mantém TLS 1.2/1.3 opcional por configuração, com TLS obrigatório por padrão e certificado de servidor obrigatório.
- Adiciona limite configurável de conexões simultâneas por IP de origem.
- Adiciona tempo máximo de inatividade por quadro/conexão para evitar conexões ociosas ocupando recursos indefinidamente.
- Trata quadros RFC 6587 malformados como entrada inválida, sem deixar falha de protocolo escapar da tarefa do cliente.
- Mantém allowlist explícita de IPs, fila limitada e métricas de mensagens recebidas, inválidas, descartadas e falhas de processamento.

O receptor ainda não implementa framing delimiter-based da RFC 6587, autenticação mTLS, quotas globais por prefixo, nem política de keepalive TCP configurável. O TLS usa certificado de servidor; não valida certificado de cliente.

## Webhook HTTPS e SSRF

- Mantém HTTPS, porta 443, host exato em allowlist, sem userinfo ou fragmento.
- Desativa redirecionamentos e cookies; limita conexões e tempos de conexão/resposta.
- Resolve DNS no momento da conexão e conecta ao IP validado, mantendo o hostname original na camada HTTP/TLS para validação do certificado.
- Rejeita endereços locais, privados, link-local, multicast, reservados e faixas de documentação por padrão.
- A opção `permitirRedesPrivadas` existe para ambientes internos controlados e deve ser habilitada somente com allowlist e DNS sob administração confiável.

A proteção é aplicada por conexão. Operadores devem manter a allowlist de hosts sob controle administrativo, usar DNS confiável e não permitir configuração de destinos por usuários não privilegiados. Não há assinatura HMAC de payload nem autenticação específica de webhook nesta versão.

## Fila persistente de notificações

- Fila JSON com escrita atômica, limite de 100 mil itens e arquivo de até 64 MiB.
- Deduplicação por GUID da notificação.
- Lock de arquivo exclusivo para coordenar instâncias locais que compartilham o mesmo caminho.
- Reserva temporária de itens para evitar despacho concorrente duplicado; reserva expira após dois minutos para recuperação após encerramento inesperado.
- Retentativas com backoff exponencial limitado e jitter; após o limite configurado, o item passa a falha permanente.
- Despachante genérico usando `ICanalDeNotificacao`; o canal implementado nesta versão é webhook HTTPS.

A fila é destinada a implantação local/piloto com armazenamento em disco local. Não é uma fila distribuída, não oferece replicação, nem garante entrega exatamente uma vez. Se o processo cair após o servidor remoto aceitar a notificação e antes de gravar a confirmação local, a entrega poderá ser repetida. O consumidor deve usar o GUID como chave de idempotência quando o destino suportar esse recurso. A limpeza/retention de itens entregues e falhas permanentes ainda precisa de política operacional dedicada.

## Itens ainda pendentes

- SNMP Inform com resposta protocolar ACK e testes de interoperabilidade.
- Receptor SNMPv3 Trap/Inform com USM, autenticação e privacidade, proteção contra replay e sincronização de engine time.
- O adaptador de descoberta SNMPv3 agora executa GET real dos objetos de sistema MIB-II (sysDescr, sysObjectID, sysName e sysUpTime), usando perfil de credenciais fornecido pelo chamador e exigindo o modo authPriv do cliente existente. A identificação de fabricante/modelo ainda não é inferida por sysDescr; falta catálogo de sysObjectID e perfis MIB oficiais por fabricante.
- O orquestrador de descoberta converte falhas por alvo em resultados individuais, sem interromper toda a lista por uma falha de autenticação/protocolo.
- Canal SMTP/e-mail e políticas de roteamento por equipe/severidade.
- Assinatura HMAC de webhook e gestão de segredos fora de configuração em texto claro.
- Descoberta SNMPv3 real está disponível para leitura de identidade MIB-II em alvos explícitos; faltam perfis de coleta por fabricante, descoberta de interfaces/portas e integração com cofre seguro de credenciais. O adaptador simulado continua disponível para testes.
- Integração do resumo NOC com ViewModel/tela desktop.
- Build, restore, testes executados e auditoria NuGet em ambiente com .NET SDK 10.

## Referências técnicas consideradas

- RFC 5424 — The Syslog Protocol.
- RFC 6587 — Transmission of Syslog Messages over TCP.
- RFC 5425 — TLS Transport Mapping for Syslog.
- RFC 3414 — User-based Security Model (USM) for SNMPv3.
- RFC 3826 — AES Privacy Protocol for SNMPv3.
- RFC 7860 — HMAC-SHA-2 Authentication Protocols in USM.
- OWASP SSRF Prevention Cheat Sheet — validação de destino, DNS e restrição de endereços de rede.

Esta revisão não declara conformidade integral com as RFCs listadas; elas orientam o escopo e as lacunas descritas acima.
