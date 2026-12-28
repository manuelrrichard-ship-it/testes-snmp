# Etapa 18 — contratos normalizados e laboratório multifabricante

## Objetivo

Preparar o núcleo para receber equipamentos e fontes reais sem acoplar a aplicação a MIBs, YANG models, APIs ou nomenclaturas específicas de um fabricante. A validação física dos adaptadores será feita posteriormente no laboratório do usuário.

## Contratos adicionados

`Models/TelemetriaDeEquipamentos.cs` define estruturas normalizadas para:

- métricas e unidades;
- interfaces e contadores;
- rotas IPv4/IPv6, next-hop, protocolo, métrica, AS-PATH e LOCAL_PREF;
- canais ópticos, frequência, comprimento de onda, potência Tx/Rx, OSNR e BER;
- alarmes e ciclo de vida.

Cada registro carrega timestamp e origem. Os consumidores devem preservar esses metadados e não tratar uma ausência de amostra como valor zero. A disponibilidade de FIB, QoS, capacidade livre e limiares ópticos depende da fonte e precisa ser informada como desconhecida quando não for fornecida.

## Interfaces de capacidade

`IAdaptadoresDeColeta.cs` separa a coleta por domínio. Um adaptador pode implementar apenas as capacidades que seu modelo/protocolo suporta. Isso evita contratos monolíticos e evita declarar suporte inexistente.

## Execução controlada

`ExecutorDeColetasMultifabricante` seleciona o adaptador pelo resultado de `Reconhece`, aplica limite de concorrência, timeout ligado ao cancelamento do chamador e libera o slot mesmo em caso de exceção. O limite padrão é 16 coletas simultâneas e pode ser ajustado por configuração. Não substitui limites por site, equipamento ou protocolo, que devem ser adicionados ao agendador de polling.

## Laboratório sintético

`AdaptadorSimuladoMultifabricante` entrega exemplos de interfaces, métricas, rotas IPv4/IPv6, canais DWDM e alarmes. Todos os resultados carregam o identificador `simulador.multifabricante.v1` e avisos explícitos de simulação. Os valores são fixtures didáticas, não representam medições, thresholds ou comportamento de nenhum fabricante.

O simulador serve para exercitar telas, transformações, correlação, alarmes e relatórios sem hardware. Ele não substitui os adaptadores reais nem valida compatibilidade de firmware.

## JSON e evolução futura

O armazenamento JSON existente permanece. Nenhum SQL foi adicionado. Quando necessário, os cenários do laboratório poderão ser carregados de arquivos JSON versionados, com validação de schema e limites de tamanho. O simulador desta etapa é determinístico nos valores e usa o timestamp do contexto para facilitar testes repetíveis.

## Limitações conhecidas

- O adaptador genérico SNMPv3 continua experimental e consulta um conjunto restrito de objetos; não equivale a suporte homologado para todos os fabricantes.
- Ainda não há implementações específicas Huawei, Cisco, ZTE, Nokia, Juniper, MikroTik ou Datacom para todas as capacidades.
- A camada de normalização não calcula por conta própria LOCAL_PREF efetivo, caminho físico de fibra, capacidade livre ou limites universais de potência.
- A coleta real deve implementar validação TLS, gestão de credenciais, allowlists, rate limits, paginação, limites de payload, retries com backoff/jitter e logging sem segredos.
- O executor limita concorrência global por instância; ainda falta o agendador central com cotas por POP, dispositivo, protocolo e prioridade.
- Os dois novos testes foram registrados no harness, mas não executados neste ambiente por ausência do SDK .NET.

## Próximas etapas

1. Agendador de polling adaptativo, cotas por site e backoff/jitter.
2. Motor de cenários JSON para simular falha de interface, equipamento, POP, canal DWDM e peer BGP.
3. Correlação normalizada entre inventário físico, topologia lógica, serviços e alarmes.
4. Painéis e ViewModels ligados aos contratos normalizados.
5. Conectores corporativos por interfaces desacopladas, mantendo exportação CSV como fallback.
6. Endurecimento de autenticação, autorização, auditoria e gestão de segredos.
