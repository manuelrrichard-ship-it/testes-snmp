# Preview 55 • Eficiência e índices SNMP

## Agrupamento de consultas

A central NOC e as sondas SNMPv3 agrupam solicitações simultâneas para o mesmo endereço/porta, versão e credencial. A janela de agrupamento é de 35 ms. Cada lote envia até 12 OIDs distintos em um GET e distribui as respostas pelo OID. O mesmo OID solicitado por mais de um sensor no lote é consultado uma vez. Quando o agente indica explicitamente tooBig, o lote é separado em partes menores dentro do prazo geral. SNMPv1 mantém GET individual para preservar a compatibilidade em caso de OID inexistente.

O agendador, os limites, a dependência, os alarmes e o histórico dos sensores continuam individuais. Não são disparadas coletas de canais pausados só por pertencerem ao grupo. O agrupamento não cria cache de medições antigas. O ganho depende de quantas medições coincidem no tempo e do agente. A sonda preserva validação de SNMPv3 e a central preserva os modos anteriores.

## Índices da MIB

Em Importar MIB, selecione um único equipamento SNMP autorizado e, ao lado de um objeto, escolha Ler índices. A central percorre somente a raiz indicada, até 256 instâncias e 12 segundos, e devolve os sufixos numéricos disponíveis. Selecione um índice no próprio formulário ou informe manualmente um índice conhecido. As consultas utilizam a configuração de SNMP já cadastrada no inventário. O resultado pode estar parcial e não representa todas as tabelas do dispositivo. A mesma escolha de índice poderá ser usada em outros equipamentos apenas se a instância também existir neles.

O leitor local de MIBs passou a reconhecer mais aliases numéricos e algumas declarações TEXTUAL-CONVENTION simples. A resolução continua parcial e não equivale a um compilador ASN.1 completo.

O código foi integrado ao coletor e às rotas existentes. Não houve compilação, SNMP WALK em equipamento real ou benchmark de desempenho.
