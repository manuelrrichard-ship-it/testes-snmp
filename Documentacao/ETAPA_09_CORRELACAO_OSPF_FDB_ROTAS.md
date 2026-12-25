# Etapa 09 — Correlação OSPF, FDB e rotas IPv4

## Objetivo

Preparar a coleta do Netgatewaysaver para que a futura análise de contingência não dependa de métricas globais ou de índices de porta interpretados incorretamente.

## Alterações nesta etapa

### 1. Coleta SNMP limitada

- As caminhadas SNMP da coleta de roteamento passaram a usar um limite de quatro operações simultâneas por equipamento.
- Tabelas opcionais que não são expostas pelo agente podem falhar sem interromper toda a coleta, desde que a falha seja uma `ExcecaoSnmp`.
- Cancelamento e falhas de transporte continuam sendo propagados.

### 2. Rotas IPv4

- A coleta tenta primeiro `ipCidrRouteTable` da IP-FORWARD-MIB.
- O índice CIDR preserva destino, máscara, TOS e next-hop, permitindo distinguir rotas com o mesmo destino e máscaras diferentes.
- Se não houver linhas CIDR válidas, usa `ipRouteTable` como compatibilidade legada.
- A origem da rota é registrada no modelo para que a interface possa distinguir a tabela consultada.

**Limitação conhecida:** `ipCidrRouteTable` foi depreciada pelo RFC 4292 em favor de `inetCidrRouteTable`. Esta etapa mantém a tabela IPv4 CIDR como caminho de compatibilidade. A próxima evolução deve implementar `inetCidrRouteTable`, incluindo IPv6, e adaptadores específicos para as tabelas de RIB/FIB dos fabricantes. Não se deve declarar que uma rota BGP recebida está instalada na FIB apenas porque ela aparece na tabela BGP.

### 3. Métrica OSPF por adjacência

- Removido o uso do menor custo global da tabela de métricas OSPF para todas as adjacências.
- As métricas TOS 0 são lidas individualmente.
- Para interfaces numeradas, o vizinho é associado à interface local pela sub-rede, usando `ipAddrTable` e sua máscara.
- Para interfaces sem endereço, usa-se o `ifIndex` informado pelo índice `ospfNbrAddressLessIndex`.
- Se não for possível identificar uma única interface e uma única métrica consistente, a adjacência não entra no grafo. Isso evita inventar custo ou capacidade. Rotas sem `metric1` informado são preservadas para consulta, mas não são usadas no cálculo de caminho.
- A capacidade é associada ao `ifIndex` por `ifHighSpeed` e, como fallback, `ifSpeed`.

### 4. Correlação FDB com interface física

A coleta passa a montar o vínculo:

`MAC → dot1dTpFdbPort → dot1dBasePortIfIndex → ifName/ifDescr`

O modelo `EntradaMac` mantém o número da Bridge Port original e passa a carregar também `InterfaceIndex` e `InterfaceName`. Assim, o número da porta de bridge não é confundido com o `ifIndex`.

## Padrões e MIBs usados

- OSPF-MIB — RFC 4750: índices de vizinho, índice de interface sem endereço e métrica OSPF por interface.
- BRIDGE-MIB — RFC 4188: `dot1dTpFdbPort` identifica a porta da bridge; `dot1dBasePortIfIndex` converte essa porta para o índice IF-MIB.
- IP-FORWARD-MIB — RFC 4292: tabela CIDR e evolução para `inetCidrRouteTable`.
- IF-MIB — nomes, descrições e velocidades de interface.

## Validação no Windows

Executar a partir da pasta que contém `Netgatewaysaver.slnx`:

```powershell
dotnet --info
dotnet restore .\Netgatewaysaver.slnx --locked-mode
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore
dotnet run --project .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release --no-restore
```

Depois, em um equipamento de laboratório com SNMP de leitura habilitado:

1. Confirmar que a coleta CIDR retorna prefixo, máscara, next-hop, protocolo e ifIndex.
2. Confirmar que, quando CIDR não for suportada, a tabela legada continua funcionando.
3. Comparar o custo OSPF mostrado para cada vizinho com a configuração do roteador.
4. Confirmar que duas adjacências em interfaces com custos diferentes não recebem o mesmo custo por engano.
5. Comparar `Bridge Port`, `ifIndex` e nome da interface com `show mac address-table` e `show interfaces` do fabricante.
6. Verificar que MACs sem porta mapeável aparecem como `Não mapeada`, sem atribuição presumida.
7. Repetir a coleta com SNMPv3 e confirmar que a limitação de quatro caminhadas simultâneas não causa timeout.

## Limitações que permanecem

- Ainda não existe descoberta completa de LSDB/LSA OSPF nem modelagem confiável de todos os tipos de enlace.
- `inetCidrRouteTable` e tabelas específicas de RIB/FIB de Cisco, Huawei e outros fabricantes ainda precisam ser implementadas. A `dot1dTpFdbTable` também não substitui a Q-BRIDGE-MIB em redes VLAN-aware; a próxima etapa deve correlacionar MAC + VLAN + bridge domain.
- `AS4_PATH` ainda precisa de tratamento específico; o decodificador atual de AS_PATH não deve ser considerado completo para ASN de quatro bytes.
- A capacidade coletada é velocidade nominal da interface, não capacidade livre. Para análise de contingência, será necessário comparar capacidade nominal, utilização observada, QoS e oversubscription.
- O grafo atual não representa sozinho VRFs, ECMP, LAGs, túneis, MPLS, DWDM nem dependências de serviços. Essas relações precisam ser adicionadas antes de emitir um parecer de contingência.

## Segurança operacional

A coleta permanece somente leitura. Nenhum SNMP SET, alteração de rota, reset de interface ou mudança de política BGP é executado nesta etapa.
