# Recepção de notificações SNMP — arquitetura e segurança

## Estado desta versão

O receptor UDP recebe datagramas, limita o tamanho, permite restringir endereços de origem e encaminha o conteúdo a `IInterpretadorDatagramaSnmp`. O interpretador BER é uma dependência contratual ainda não implementada. Portanto, a recepção de pacotes SNMP reais ainda não está completa.

## Semântica de entrega

SNMPv2-Trap é não confirmado. InformRequest é confirmado e exige resposta apropriada do receptor. O campo `Confirmada` representa a modalidade da notificação, não prova que uma Trap chegou ao destino. O tratamento de Inform e a geração de Response ainda precisam ser implementados no decoder/dispatcher.

## Classificação básica

- `coldStart` (`1.3.6.1.6.3.1.1.5.1`): informativo/estado saudável.
- `warmStart` (`1.3.6.1.6.3.1.1.5.2`): aviso; reinicialização não prova falha crítica.
- `linkDown` (`1.3.6.1.6.3.1.1.5.3`): crítico por padrão, sujeito a correlação e política operacional.
- `linkUp` (`1.3.6.1.6.3.1.1.5.4`): informativo/recuperação.
- `authenticationFailure` (`1.3.6.1.6.3.1.1.5.5`): aviso de segurança.

A severidade final deve considerar topologia, janela de correlação, manutenção programada e impacto do serviço, não apenas o OID.

## Proteção de credenciais

Comunidades SNMPv1/v2c, senhas, chaves localizadas, parâmetros USM e material de autenticação/privacidade SNMPv3 não devem ser incluídos em eventos, logs, métricas, mensagens de erro ou exportações. O modelo de notificação não armazena comunidade nem parâmetros USM. SNMPv3 deve validar autenticação, integridade, privacidade e timeliness conforme USM antes de aceitar a notificação.

## Controles de transporte

- Preferir rede de gerência segregada e ACLs no equipamento e no host.
- Restringir IPs de origem no receptor; a allowlist local é defesa adicional, não substitui firewall.
- Limitar tamanho do datagrama e validar BER, profundidade, comprimentos e número de varbinds antes de alocar objetos.
- Aplicar fila limitada (capacidade configurável, padrão 512), descarte explícito quando cheia e contadores de datagramas recebidos, rejeitados e notificações processadas.
- Não responder a Trap; responder a Inform somente após validação e processamento conforme RFC.
- Não habilitar escuta em `0.0.0.0` por padrão em instalações novas.

## Referências normativas e de engenharia

- RFC 3411: arquitetura SNMP.
- RFC 3413: aplicações SNMP, incluindo notification receiver.
- RFC 3414: USM para SNMPv3.
- RFC 3416: operações SNMPv2, Trap e InformRequest.
- RFC 3418: MIB de gerenciamento SNMP e objetos de notificação.
- RFC 3826: privacidade AES para USM.
- RFC 7860: HMAC-SHA-2 para USM (substitui a RFC 7630, que ficou obsoleta).
- NIST SSDF (SP 800-218): práticas de desenvolvimento seguro.
- OWASP ASVS: requisitos verificáveis para segurança de aplicações.

## Homologação pendente

Antes de produção: implementar decoder BER estrito e USM completo; testes com vetores RFC e fuzzing; validar comportamento com fabricantes e versões reais; testar carga, perda, duplicidade, replay e indisponibilidade; executar restore/build/test, auditoria NuGet e análise estática em CI.

## Controles de repositório

O repositório passa a incluir workflow de CI para restore/build/test do Core, auditoria de dependências vulneráveis, CodeQL, Dependabot para NuGet e GitHub Actions, e `SECURITY.md` para orientar reporte responsável. A execução efetiva desses controles depende de publicar o projeto em um repositório GitHub e habilitar as funcionalidades compatíveis com o plano e a visibilidade do repositório.
