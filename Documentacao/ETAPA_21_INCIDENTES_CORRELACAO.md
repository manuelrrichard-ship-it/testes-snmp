# Preview 21 — Motor de incidentes e correlação de eventos

## Entregue nesta etapa

- Modelo de incidente com chave de correlação, severidade, estado, versão, eventos relacionados e histórico.
- Repositório JSON com gravação por arquivo temporário e substituição atômica.
- Controle otimista de versão no repositório para rejeitar atualizações obsoletas dentro do processo.
- Correlação de eventos Syslog por origem, hostname, aplicação, identificador, facilidade e mensagem normalizada.
- Elevação de severidade quando chega evento correlacionado mais grave.
- Ciclo de vida: Aberto, Reconhecido, EmAtendimento, Resolvido e Encerrado; permite reabrir incidente resolvido.
- Registro de ator, ação, observação e data UTC no histórico.
- Dois novos testes registrados no harness Core.

## Limitações conhecidas

- A correlação atual é determinística e baseada em campos Syslog; não é ainda correlação topológica, de causa-raiz ou de impacto de serviço.
- O serviço usa leitura/listagem JSON antes da gravação. A trava do repositório protege uma instância, mas não oferece coordenação entre processos ou máquinas.
- O ator informado é metadado de aplicação; a autorização deve ser aplicada na camada de API/UI com a sessão autenticada antes de chamar o serviço.
- A severidade é recebida como classificação já avaliada; regras de mapeamento de alarmes de fabricantes e SNMP Notifications serão adicionadas em etapa posterior.
- Não há ainda envio de e-mail, webhook ou SMS nesta etapa.
- Não há garantia de entrega exatamente uma vez entre ingestão, criação de incidente e notificação. A integração futura deverá usar outbox e idempotência.

## Validação

A validação estrutural dos arquivos de projeto e do XML foi executada. O SDK .NET não está disponível neste ambiente; portanto, compilação e execução dos testes não foram confirmadas.
