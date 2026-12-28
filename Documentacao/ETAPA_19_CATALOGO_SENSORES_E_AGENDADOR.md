# Etapa 19 — catálogo de sensores e agendador

## Objetivo

Ampliar a cobertura funcional inspirada no PRTG sem acoplar o núcleo a fabricantes ou exigir equipamentos reais durante o desenvolvimento.

## Entregas

- Catálogo de sensores para disponibilidade, interfaces, sistema, hardware, serviços, roteamento, fluxos, QoS, óptica, GPON, energia e ambiente.
- Definições com identificador estável, categoria, unidade, intervalo padrão, protocolos e template.
- Avaliador de limites por canal.
- Persistência JSON de histórico, com gravação temporária e substituição atômica, deduplicação e consulta por intervalo.
- Agendador com concorrência limitada, prevenção de sobreposição e backoff exponencial.

## Limites conhecidos

O catálogo descreve capacidades e pontos de integração. Não significa que todos os coletores estejam implementados. NetFlow/IPFIX/sFlow/jFlow precisam de receptores e decodificadores específicos; WMI/WinRM, serviços, banco de dados, certificados e QoS precisam de coletores próprios; métricas SNMP/NETCONF/RESTCONF/gNMI dependem de adaptadores e suporte do equipamento.

O agendador atual é uma biblioteca de execução, ainda não um serviço hospedado conectado à interface ou ao inventário. O histórico JSON utiliza regravação do arquivo e não é apropriado para ingestão de alta frequência em larga escala. Planejar retenção, agregação e segmentação de arquivos antes do uso prolongado.

## Próxima etapa

Conectar o catálogo ao inventário e à interface de monitoramento, criar templates por classe de equipamento, implementar coletores de disponibilidade/serviços e receptores de fluxo, e integrar eventos e notificações.
