# Preview 68 — fabricantes e sensores físicos

20 tipos distribuídos adicionais: seis escalares MIKROTIK-MIB de saúde (tensão, temperatura ambiente/CPU/placa e ventiladores), tabela de gauge MikroTik com unidade conferida na leitura, seis escalares APC PowerNet (capacidade, temperatura interna, autonomia em min a partir de TimeTicks, troca de bateria 1/2, tensão de entrada e carga de saída), seis XUPS-MIB Eaton (autonomia s, tensão, corrente, carga bateria/saída, frequência), e CISCO-ENTITY-SENSOR-MIB com tipo, escala, precisão, valor e estado operacional. Rejeita valores fora das faixas conservadoras de plausibilidade definidas no catálogo; não são limites operacionais universais. As métricas genéricas criadas via descoberta de perfil usam a escala da MIB e continuam sendo OIDs numéricos; para validação de faixa a cada coleta use os tipos distribuídos especializados.

A interpretação ENTITY-SENSOR padrão foi corrigida: precisão negativa indica dígitos significativos e não multiplicador de dez. Overflow/underflow da faixa de valor RFC3433 são rejeitados. Para Cisco, dBm/dB são suportados nos tipos 14/15 com escala units; não converte mW em dBm sem tipo explicitamente conhecido.

O reconhecimento sysObjectID passa a indicar MikroTik, Ubiquiti e Intelbras pelo PEN. Sugestão automática de OIDs numéricos para MikroTik e Eaton; APC somente em equipamento com UPS no sysDescr e não identificado como Gutor. Não se supõe que todos os modelos ou versões implementam os OIDs. Não há perfil óptico proprietário Datacom/Padtec sem MIB específica do modelo. A biblioteca de MIB e descoberta de índices continua disponível para eles.

## Como usar
Exemplos/fabricantes-rack.sensores.json contém exemplos não executados; ajuste alvo, credencial, índices e limites. Para Cisco ou GaugeTable, descubra o índice com a biblioteca SNMP, confirme entPhysicalName / mtxrGaugeName no equipamento e o sentido RX/TX; não deduza sentido a partir de um índice. Use SNMPv3 leitura/autenticação/privacidade. Identifique o modelo exato antes da criação dos sensores e compare com a CLI do equipamento. Para aplicar alterações no plano distribuído, as autorizações locais continuam exigidas.

## Fontes técnicas
- https://community.cisco.com/t5/networking-knowledge-base/how-to-retrieve-and-interpret-sensor-power-voltage-current-of-a/ta-p/3146796
- https://mibs.observium.org/mib/CISCO-ENTITY-SENSOR-MIB/
- https://www.rfc-editor.org/rfc/rfc3433.html
- https://mibs.observium.org/mib/MIKROTIK-MIB/
- https://mibs.observium.org/mib/PowerNet-MIB/
- https://mibs.observium.org/mib/XUPS-MIB/
- https://www.iana.org/assignments/enterprise-numbers/

Somente verificação estática. Sem alteração de banco, sem teste com roteadores, UPS ou módulos óticos reais.
