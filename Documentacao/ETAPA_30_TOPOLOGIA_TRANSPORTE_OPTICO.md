# Etapa 30 — topologia de transporte óptico

## Objetivo

Representar a hierarquia de transporte óptico sem acoplar o núcleo a um fabricante. A etapa complementa o inventário de elementos, a telemetria DWDM e os alarmes já existentes.

## Camadas modeladas

- **OTSn:** seção de transporte óptico.
- **OMSn:** seção de multiplexação óptica.
- **OCh:** canal óptico, associado opcionalmente a identificador, frequência central, largura de canal e capacidade.
- **OTUk:** unidade de transporte óptico.
- **ODUk:** unidade de dados ópticos.

O vínculo hierárquico representa encapsulamento/contensão dentro do mesmo equipamento. O relacionamento físico entre equipamentos é representado por `EnlaceDeTransporteOptico`, evitando criar uma falsa hierarquia entre nós distintos.

## Validações

O `ValidadorDeTopologiaOptica` verifica identificadores, referências, sequência de camadas, ciclos, timestamps UTC e valores numéricos finitos e positivos. Enlaces validam extremidades distintas, distância e atenuação não negativas. Campos de frequência e capacidade são opcionais: o sistema não presume grade espectral, modulação, FEC ou capacidade a partir apenas da frequência.

## Integração multifabricante

Os adaptadores Huawei, Nokia, Cisco, Ciena, ZTE e outros deverão converter seus dados de MIB, YANG, NETCONF, RESTCONF ou API proprietária para os contratos normalizados. A identificação do canal e a interpretação dos OIDs devem ser específicas por modelo e firmware. Esta etapa não inclui OIDs proprietários nem afirma homologação real.

## Próximas evoluções

1. Vincular OCh a canais DWDM existentes e a leituras ópticas com identidade temporal.
2. Relacionar enlaces ópticos ao mapa físico e ao motor de impacto/incidentes.
3. Criar adaptadores por fabricante/modelo/firmware, com capacidades explícitas e testes com dados gravados.
4. Acrescentar persistência JSON versionada e consultas por equipamento, camada e circuito, com limites de retenção.
5. Validar interoperabilidade em laboratório e registrar evidências antes de declarar suporte.

## Limites desta etapa

Não há coleta proprietária nova, cálculo de OSNR/FEC, descoberta automática de topologia, nem persistência de topologia implementada nesta etapa. Os contratos estão prontos para receber essas integrações sem simular dados reais.
