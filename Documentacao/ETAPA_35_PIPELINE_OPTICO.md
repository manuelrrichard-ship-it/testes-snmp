# Preview 35 — Pipeline de ingestão óptica e incidentes

Adicionado `ServicoDeIngestaoEIncidentesOpticos`: recebe leituras reais fornecidas por um coletor, valida janela temporal, identificador e unidade, aplica política específica de cada elemento/métrica, avalia alarmes com histerese, correlaciona inventário e registra incidentes em transições confirmadas.

A operação exige política cadastrada: não inventa limiares ópticos nem dados. Cada leitura retorna sucesso ou falha identificável. Uma falha individual não interrompe as demais leituras do lote; cancelamento solicitado interrompe o lote.

## Limitações importantes

- Serviço ainda precisa ser registrado no host e invocado por um adaptador de coleta óptica real; não há afirmação de integração com UI/NOC.
- A deduplicação do `ProcessadorDeTelemetriaOptica` ocorre antes da persistência do incidente. Se a persistência falhar, repetir o mesmo identificador no mesmo processo será tratado como duplicado. Implementar inbox transacional ou confirmação posterior antes de produção.
- Estado de histerese em memória não é recuperado automaticamente após reinício.
- Ausência de política gera falha explícita, nunca limite arbitrário.
- Não executa comandos de roteamento, SNMP SET, SSH ou NETCONF.
- Inspeção estática apenas; SDK .NET indisponível neste ambiente. Compilação, testes e auditoria NuGet ainda pendentes.
