# Revisão técnica — Netgatewaysaver 4.1.0-preview.28

## Escopo desta prévia

Esta versão avança a operação de notificações, inventário SNMP e painel NOC. A solução continua multiplataforma e usa persistência JSON, sem introduzir banco de dados.

## Implementações adicionadas

### Webhook HTTPS assinado

- Assinatura HMAC-SHA-256 do corpo JSON efetivamente transmitido.
- Canonicalização: `timestamp_unix.event_id_guid.key_id.corpo_json`.
- Cabeçalhos `X-NGS-Event-Id`, `X-NGS-Timestamp`, `X-NGS-Key-Id` e `X-NGS-Signature`.
- Segredo mínimo de 256 bits e comparação em tempo constante na validação local.
- Janela de validade configurável até dez minutos.
- Segredo mantido em memória mutável e zerado ao descartar o assinador.
- O canal exige assinador; não há envio silencioso sem assinatura.

O consumidor do webhook deve selecionar a chave pelo identificador, validar assinatura e timestamp, e persistir os IDs de eventos já processados. A janela temporal sozinha não impede replay dentro da janela. O assinador local valida a assinatura e a janela, mas a deduplicação persistente no sistema destinatário continua sendo responsabilidade da integração. O canal resolve o hostname no momento da conexão, rejeita resultados privados/locais/reservados por padrão e conecta diretamente a um IP validado, mantendo a validação TLS para o hostname. A exceção `permitirRedesPrivadas` só deve ser habilitada em destinos internos controlados, com allowlist e revisão de risco. O armazenamento de segredos deve ser fornecido pelo cofre da plataforma; não salvar chaves no JSON de configuração.

### SMTP com STARTTLS obrigatório

- Transporte TCP com STARTTLS obrigatório; TLS 1.2 ou 1.3.
- Validação padrão do certificado remoto pelo SslStream.
- Autenticação SMTP AUTH PLAIN somente após TLS; buffers temporários de credenciais são zerados após a autenticação.
- Limite de destinatários, validação de endereços ASCII e timeout cancelável.
- Cabeçalho Subject codificado em UTF-8; corpo codificado em Base64 com linhas de 76 caracteres para evitar dependência de 8BITMIME e dot-stuffing manual.
- Sem anexos e sem suporte SMTPUTF8/OAuth2 neste canal.
- O canal não implementa fila própria; utiliza a fila persistente compartilhada.

As credenciais devem ser obtidas de um cofre externo no momento da composição do canal. A classe recebe credenciais em memória e não deve ser serializada em configuração JSON. O despachante persiste apenas o tipo da exceção e uma descrição genérica da falha, evitando armazenar mensagens de exceção que possam conter endpoints, tokens ou detalhes sensíveis.

### Roteamento de notificações

- Rotas por severidade e origem.
- Fan-out paralelo com limite de rotas configurado em até 100.
- Falhas parciais retornam AggregateException para retentativa na fila.
- O mesmo Event ID deve ser usado como chave de idempotência nos consumidores, pois uma rota que entregou antes de outra falhar pode receber nova tentativa.
- Ausência de rota correspondente é erro, não sucesso silencioso.

### Retenção e recuperação da fila JSON

- Arquivamento de itens terminais (entregues ou falha permanente) após prazo configurável.
- Arquivos JSON imutáveis por lote, escritos em arquivo temporário e renomeados atomicamente.
- Remoção da fila ativa somente depois de o arquivo de arquivo ser persistido.
- Serviço periódico de retenção, padrão de 90 dias e ciclo de 24 horas; o desktop inicia o scheduler automaticamente e cancela/aguarda sua parada ao encerrar. Hosts externos devem iniciá-lo explicitamente.
- Reserva interrompida pode ser liberada sem incrementar tentativas.
- Arquivo restaurado é validado item a item, deduplicado por ID e só pode conter estados terminais; reprocessamento é uma ação explícita que reseta tentativas.
- Reservas antigas retornam a pendente após expiração do lease.

Limite operacional: a fila ativa ainda reescreve o JSON completo por mutação; consultas sem alteração não regravam o arquivo. O arquivo ativo tem limite de 64 MiB e 100 mil itens; cada lote de arquivo tem até 500 itens para limitar memória e tamanho de gravação. As reservas têm lease de dois minutos e token de fencing: um despachante antigo não pode confirmar uma entrega depois que a reserva foi retomada por outro. Os conectores incluídos usam timeouts inferiores ao lease padrão; conectores externos mais lentos devem respeitar essa janela ou exigir extensão de lease. Para volume elevado ou vários hosts, será necessário particionamento/segmentação JSON e coordenação distribuída; a implementação atual foi desenhada para single-host/local filesystem com lock de arquivo; coordenação multi-processo ainda não foi submetida a teste de estresse e não há fila distribuída/multi-host.

### Catálogo de fabricantes e perfis MIB

- Catálogo de raízes PEN consultadas na IANA: Cisco 9, Huawei 2011, ZTE 3902, Juniper 2636, MikroTik 14988, Nokia 94, 637, 3729, 6527 e 7483, Alcatel-Lucent Enterprise 6486.
- `sysObjectID` classifica o fabricante pela raiz enterprise; não determina sozinho o modelo, versão ou feature set.
- Perfis de coleta comum: SNMPv2-MIB, IF-MIB e LLDP-MIB.
- Datacom foi incluído com a raiz enterprise 3709, que a IANA registra para Teracom Telematica Ltda.; a documentação oficial do DM706C identifica a subárvore de produto Datacom. Para o modelo DM706C, o manual consultado documenta `MIB-II (RFC 1213)`, `DATACOM-SMI`, `DATACOM-REG`, `DATACOM-AGENT-MIB`, `DATACOM-STMUX-MIB`, `DATACOM-MULTIINTERFACE-MIB` e `DATCOM-MUX-TRAPS-MIB`. Essa lista não deve ser generalizada para outros modelos ou firmwares sem consultar o manual e os arquivos MIB correspondentes. A raiz PEN identifica uma organização, não um modelo.

### Inventário IF-MIB e LLDP-MIB por SNMPv3

- GETBULK/WALK de IF-MIB e IF-MIB extension table.
- Coleta de ifName, ifDescr, ifAlias, ifType, ifMtu, ifPhysAddress, ifAdminStatus, ifOperStatus, ifSpeed, ifHighSpeed, ifLastChange, ifHCInOctets, ifHCOutOctets, ifCounterDiscontinuityTime e contadores de erro.
- ifHighSpeed é convertido de Mbit/s para bit/s para interfaces acima do limite de ifSpeed; ifSpeed saturado sem ifHighSpeed é marcado como não confiável.
- LLDP remoto é agregado por índice de linha, preservando os tipos (subtipos) e valores de chassis ID e port ID, nome/descrição do sistema, descrição da porta e porta local.
- Limites explícitos de interfaces e linhas LLDP para conter memória e tráfego. O receptor UDP exige allowlist explícita de origens e aplica token bucket por origem, com burst e quantidade máxima de origens monitoradas configuráveis.
- A ausência de LLDP é reportada como aviso, não como falha de coleta de interfaces.

Limitações: LLDP descreve vizinhança de camada 2, não substitui mapeamento físico de fibra, circuito óptico, patch panel ou topologia L3. `ifIndex` não deve ser tratado como identificador físico permanente: alguns agentes podem reatribuir índices após reboot; a identidade de longo prazo deve combinar ifName, ifAlias, endereço físico e ENTITY-MIB quando disponível. A associação de interfaces a serviços, VLANs, LAGs, subinterfaces e circuitos depende de coletores adicionais e perfis por fabricante.

### Painel NOC

- A tela desktop consulta o serviço `ServicoDeResumoNoc` a cada dez segundos.
- Mostra incidentes abertos, críticos, em atendimento e simulados.
- Lê `LocalApplicationData/Netgatewaysaver/Dados/incidentes.json`.
- O painel não coleta eventos nem cria incidentes; apenas apresenta o repositório local configurado. O pipeline de ingestão precisa usar o mesmo caminho para os dados aparecerem.

### Receptor SNMPv3 Trap/Inform

- Interpretador SNMPv3 integrado ao receptor UDP multiversão.
- USM via `MessageFactory` e `UserRegistry` do SharpSnmpLib.
- Exige authPriv; suporta HMAC-SHA-2 SHA-256/384/512 e AES-128. Usuário, contexto e passphrases são convertidos explicitamente em ASCII imprimível; valores OCTET STRING são lidos dos bytes brutos e decodificados como ASCII quando imprimíveis, ou apresentados em hexadecimal quando binários. Evita-se o construtor padrão `OctetString(string)`, que usa UTF-16 e causaria incompatibilidade com agentes SNMP que esperam octetos ASCII.
- Perfis de origem explícitos e um registro USM isolado por IP, evitando colisão de nomes de usuário entre equipamentos. A criação do perfil Trap usa os dados retornados pela sincronização autenticada; o perfil Inform usa o Engine ID local.
- Validação de digest, usuário, Engine ID, PDU e varbinds obrigatórios.
- Validação de timeliness com janela de 150 segundos conforme RFC 3414; Trap usa `Stopwatch` monotônico após sincronização autenticada, evitando saltos do relógio civil.
- Trap exige sincronização autenticada inicial de Engine ID/boots/time, obtida por `ClienteSnmpV3.ObterSincronizacaoDeEngineAsync`.
- Inform exige Engine ID local, boots/time do motor local e gera Response-PDU SNMPv3 autenticada/criptografada somente depois de o pipeline de processamento aceitar a notificação. IDs de eventos SNMP são derivados por SHA-256 do datagrama para permitir idempotência de retransmissões.
- Motor local mantém Engine ID em JSON e incrementa engineBoots a cada inicialização; engineTime é monotônico durante o processo.
- A fábrica `FabricaDeReceptorDeNotificacoesSnmp` compõe v1/v2c/v3 em um receptor UDP.

O Engine ID local é construído segundo o formato administrativo do RFC 3411: PEN atribuído à organização nos quatro primeiros octetos (bit mais significativo marcado), octeto de formato 5 e oito octetos aleatórios. O PEN deve pertencer à organização que opera o Netgatewaysaver; não se deve reutilizar o PEN de Cisco, Huawei, Datacom ou outro fabricante. O arquivo de estado é protegido por um lock exclusivo mantido durante toda a vida do motor; a aplicação não deve iniciar dois receptores usando o mesmo arquivo de estado. `ReceptorSnmpPreparado` deve ser descartado (`using`/`await using`) ao encerrar o receptor. O identificador `8000000006` do RFC 5343 é o valor especial de `contextEngineID` e não é usado como `snmpEngineID` autoritativo.

Limitações: somente AES-128; um perfil por IP de origem e um tipo de notificação (Trap ou Inform) por perfil; não envia Report-PDU para usuário/engine desconhecido; reinicialização do equipamento remoto exige nova sincronização do perfil Trap; não há cluster ativo/ativo com estado de engine compartilhado. O receptor rejeita authNoPriv/noAuthNoPriv deliberadamente. As APIs recebem credenciais em memória; o cofre de segredos ainda não está integrado. A implementação precisa de testes de interoperabilidade e captura PCAP antes de homologação. O projeto referencia SharpSnmpLib 12.5.9; a compatibilidade de API e runtime precisa ser confirmada com restore, build e testes usando a versão efetivamente referenciada.

## Pendências explícitas

1. Executar interoperabilidade com dispositivos/firmwares Huawei, Cisco, ZTE, Nokia, Juniper, MikroTik e Datacom. Os testes desta prévia são testes de contrato/estrutura; não são homologação de hardware.
2. OIDs proprietários e MIBs de DWDM/OTN, GPON/XGS-PON, BGP, OSPF, fontes, ventiladores e alarmes por SKU/firmware.
3. Parser semântico completo de LLDP e associação de vizinhos a portas físicas/serviços; a coleta atual fornece vizinhos L2, não um mapa de fibra.
4. Cofre de segredos integrado ao SMTP e às credenciais SNMPv3; as APIs atuais recebem credenciais por injeção.
5. Auditoria e monitoramento da entrega SMTP/webhook, métricas de latência e dead-letter operacional no painel.
6. Substituir o cliente SMTP mínimo por biblioteca especializada antes de ampliar o canal. MailKit 5.2.0 está disponível e oferece suporte a autenticação SASL/OAuth2 e MIME, mas precisa ser avaliado com restore/auditoria e testes; não foi adicionada nesta prévia para evitar dependência nova sem validar o lock file. O canal atual é deliberadamente limitado: SMTP AUTH PLAIN apenas após STARTTLS, endereços ASCII, sem SMTPUTF8, OAuth2, anexos ou negociação completa de extensões SMTP.

## Referências técnicas consultadas

- RFC 3411 — SNMP Management Framework: https://www.rfc-editor.org/rfc/rfc3411
- RFC 3413 — SNMP Applications e Notification Receiver: https://www.rfc-editor.org/rfc/rfc3413
- RFC 3414 — USM, autenticação, privacidade e timeliness: https://www.rfc-editor.org/rfc/rfc3414
- RFC 3826 — AES Privacy Protocol for USM: https://www.rfc-editor.org/rfc/rfc3826
- RFC 7860 — HMAC-SHA-2 para USM: https://www.rfc-editor.org/rfc/rfc7860
- RFC 3416 — SNMPv2 Protocol Operations e InformRequest/Response: https://www.rfc-editor.org/rfc/rfc3416
- RFC 3418 — SNMP MIB, sysObjectID e sysUpTime: https://www.rfc-editor.org/rfc/rfc3418
- RFC 5424 — Syslog Protocol: https://www.rfc-editor.org/rfc/rfc5424
- RFC 6587 — Transmission of Syslog Messages over TCP (octet-counting e non-transparent framing): https://www.rfc-editor.org/rfc/rfc6587
- RFC 5425 — TLS Transport Mapping for Syslog: https://www.rfc-editor.org/rfc/rfc5425
- RFC 2863 — IF-MIB: https://www.rfc-editor.org/rfc/rfc2863
- IEEE 802.1AB-2026 — LLDP/Connectivity Discovery: https://standards.ieee.org/ieee/802.1AB/11787/
- RFC 9371 e IANA PEN registry: https://www.rfc-editor.org/rfc/rfc9371 e https://www.iana.org/assignments/enterprise-numbers/
- RFC 5321 — SMTP: https://www.rfc-editor.org/rfc/rfc5321
- RFC 3207 — SMTP STARTTLS: https://www.rfc-editor.org/rfc/rfc3207
- RFC 4616 — SASL PLAIN: https://www.rfc-editor.org/rfc/rfc4616
- RFC 4954 — SMTP Service Extension for Authentication: https://www.rfc-editor.org/rfc/rfc4954
- RFC 5322 — Internet Message Format: https://www.rfc-editor.org/rfc/rfc5322
- OWASP Webhook Security Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Webhook_Security_Cheat_Sheet.html
- OWASP SSRF Prevention Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html
- OWASP Secrets Management Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Secrets_Management_Cheat_Sheet.html
- Cisco IOS XE 17 SNMP Configuration Guide (engine ID, traps/informs e comportamento de IF-MIB): https://www.cisco.com/c/en/us/td/docs/switches/lan/c9000/mgmt/management-configuration-guide/snmp-configuration.html
- Huawei SNMP/MIB overview: https://info.support.huawei.com/info-finder/encyclopedia/en/SNMP.html
- Huawei Digital Power SNMP Card User Manual, edição 08 (25-Nov-2026): https://info.support.huawei.com/Energy/info/en_US/dataCenter/docView/EDOC1100207210
- Juniper — MIBs suportadas por Junos/Junos OS Evolved: https://www.juniper.net/documentation/us/en/software/junos/network-mgmt/topics/topic-map/snmp-mibs-supported-by-junos-os-and-junos-os-evolved.html
- Nokia SR Linux 26.10 SNMP/MIB: https://documentation.nokia.com/srlinux/26-10/books/system-mgmt/snmp.html
- Nokia SR OS 26.10 SNMP: https://documentation.nokia.com/sr/26-10/7x50-shared/system-management/snmp.html
- MikroTik RouterOS SNMP: https://manual.mikrotik.com/docs/diagnostics-monitoring-and-troubleshooting/snmp/
- Manual oficial Datacom DM706C, documento 204.0026.07, seção 5.2 (módulos MIB do modelo): https://datacom.com.br/uploads/product/file/1fcf720e601bf858898fd89ac509a081.pdf
- IANA PEN registry, registro 3709 para Teracom Telematica Ltda.: https://www.iana.org/assignments/enterprise-numbers/
- RFC 5343 — SNMP Context EngineID Discovery: https://www.rfc-editor.org/rfc/rfc5343
- NuGet Gallery — SharpSnmpLib 12.5.11 (publicada em 16/12/2026; atualização não aplicada nesta prévia): https://www.nuget.org/packages/Lextm.SharpSnmpLib/12.5.11
- NuGet Gallery — MailKit 5.2.0 (publicada em 22/12/2026; avaliação para substituição do SMTP mínimo): https://www.nuget.org/packages/MailKit/5.2.0
- Datacom DMG20 MIB overview: https://datacom.com.br/uploads/product/file/e44f40c6809a598b050813d0af5f7db3.pdf

## Verificação desta entrega

- 90 verificações registradas no harness, incluindo testes estruturais de Trap SNMPv3 com SHA-256, SHA-384 e SHA-512; não foram executadas nesta máquina.
- O ambiente de trabalho não possui SDK .NET disponível; build, restore, análise de vulnerabilidades NuGet e execução Avalonia não foram possíveis.
- O pacote ZIP foi verificado estruturalmente após geração.
- Não declarar produção/homologação até compilar, executar testes automatizados e testar com agentes reais/simuladores compatíveis.


## Continuidade — Preview 29

A partir desta revisão foi corrigida uma regressão temporal no `CalculadorDeTaxaDeInterface`: leituras repetidas ou atrasadas não podem regredir o baseline. Um intervalo maior que a janela máxima descarta o delta, registra aviso e atualiza o baseline para a coleta válida mais recente. O teste `Calculador ignora amostras repetidas e atrasadas sem regredir o baseline` cobre a sequência. A execução automatizada permanece pendente de ambiente com .NET 10 SDK.
