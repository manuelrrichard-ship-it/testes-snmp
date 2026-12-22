# Netgatewaysaver — documentação técnica didática (versão de trabalho v4)

> Este guia descreve o código presente nesta versão do repositório. Ele separa o que o programa realmente coleta do que ainda é uma estimativa ou uma evolução futura. A compilação e os testes em equipamentos reais ainda precisam ser executados no Windows com o .NET 8 SDK.

## 1. Visão geral

O Netgatewaysaver é um aplicativo desktop para Windows, escrito em C# com .NET 8 e WPF. A interface é construída em XAML e o padrão de apresentação é MVVM (Model–View–ViewModel).

O objetivo é reunir ferramentas de diagnóstico e operação de redes: descoberta Wi-Fi, monitoramento SNMP, captura e decodificação de quadros, inventário, terminal, Nmap, topologia e análise de roteamento.

## 2. Como as partes se conectam

```mermaid
flowchart TD
    A[MainWindow.xaml / Interface WPF] --> B[MainWindow.xaml.cs / Eventos da tela]
    B --> C[MainViewModel / Estado e comandos]
    C --> D[Models / Dados tipados]
    C --> E[Services / Regras e comunicação]
    E --> F[Equipamentos de rede]
    E --> G[Npcap / Interfaces locais]
    E --> H[Nmap / Processo externo]
    E --> I[Arquivos locais / Inventário]
    D --> A
```

### O papel de cada camada

- **Views (XAML):** desenham telas, tabelas, botões, campos e gráficos. Não devem conter regras de roteamento ou protocolo.
- **Code-behind (`MainWindow.xaml.cs`):** trata eventos específicos do WPF, como limpar um `PasswordBox`, abrir uma caixa de confirmação e iniciar comandos do ViewModel.
- **ViewModels:** guardam o estado exibido e expõem comandos que a interface executa. Não devem implementar codificação BER ou decodificação de pacotes.
- **Models:** representam os dados, por exemplo uma rota, uma interface, um peer BGP ou um equipamento.
- **Services:** executam o trabalho técnico: SNMP, captura, inventário, terminal, Nmap, topologia e algoritmos.

## 3. Mapa das classes relevantes

| Arquivo / classe | Responsabilidade | Como se relaciona |
|---|---|---|
| `MainWindow.xaml` | Layout e navegação das páginas | Faz binding com propriedades e comandos do ViewModel |
| `MainWindow.xaml.cs` | Eventos do WPF e interação com diálogos | Chama métodos do `MainViewModel` |
| `MainViewModel.cs` e arquivos parciais | Estado central, comandos e coordenação das telas | Chama serviços e publica dados para a interface |
| `Models/Routing.cs` | Tipos `RoutingEntry`, `RoutingLink`, `RoutingPath`, `BgpRoute`, `RoutingPeer`, `OidSnapshot`, `OidNode` e resultado de busca | Transporta dados entre coleta, cálculo e tela |
| `Services/Snmp.cs` — `SnmpClient` | Codifica requisições SNMP, envia UDP, interpreta respostas BER e percorre OIDs | Reutilizado pelo coletor de roteamento e monitoramento |
| `Services/RoutingCollector.cs` — `RoutingCollector` | Consulta IP-MIB, OSPF-MIB, BGP4-MIB, ENTITY-MIB e BRIDGE-MIB | Converte respostas SNMP em modelos de roteamento |
| `Services/RoutingEngine.cs` — `RoutingEngine` | Contém Dijkstra e utilitários de IP/MAC | Usado pelo calculador e pela busca |
| `Services/CalculadorCaminhoMinimo.cs` | Fachada com nome explícito para executar o cálculo de menor custo | Delega o algoritmo ao `RoutingEngine`, evitando duplicação |
| `Services/InventoryStore.cs` — `InventoryStore` | Lê e grava o inventário; protege a comunidade com DPAPI | Usado pelo cadastro e pela coleta |
| `Services/TerminalSessions.cs` — `SshSession`, `TelnetSession`, `SerialSession` | Abre sessões SSH, Telnet e console serial | Controlado por `MainViewModel.Terminal` |
| `KnownHosts` | Guarda fingerprints SSH já aprovados | Usado pela sessão SSH para detectar troca de chave |
| `Services/Nmap.cs` — `NmapRunner` | Executa o Nmap sem shell e interpreta a saída XML | Chamado pela página Nmap |

Os nomes históricos em inglês foram mantidos quando já fazem parte da arquitetura existente ou representam termos técnicos consolidados. As novas chamadas de alto nível usam nomes descritivos em português quando isso não cria duplicação ou quebra de compatibilidade.

## 4. Fluxo de coleta de roteamento

```mermaid
sequenceDiagram
    participant Tela as Página Roteamento
    participant VM as MainViewModel.Routing
    participant Coletor as RoutingCollector
    participant SNMP as SnmpClient
    participant Roteador as Equipamento
    Tela->>VM: RefreshRoutingCommand
    VM->>Coletor: CollectAsync(equipamento, token)
    par Consultas SNMP
      Coletor->>SNMP: WalkAsync(IP-MIB)
      Coletor->>SNMP: WalkAsync(OSPF-MIB)
      Coletor->>SNMP: WalkAsync(BGP4-MIB)
      Coletor->>SNMP: WalkAsync(ENTITY-MIB / BRIDGE-MIB)
    end
    SNMP->>Roteador: UDP/161
    Roteador-->>SNMP: Respostas SNMP/BER
    SNMP-->>Coletor: OIDs e valores tipados
    Coletor-->>VM: Rotas, peers, vizinhos, MACs e OIDs
    VM-->>Tela: Atualiza tabelas e árvore OID
```

### Passo a passo

1. O usuário cadastra um equipamento no Inventário e ativa SNMP.
2. A comunidade é mantida em memória durante a execução e protegida com DPAPI quando o inventário é gravado.
3. A página Roteamento seleciona os equipamentos habilitados.
4. `RoutingCollector.CollectAsync` inicia caminhadas nas subárvores OID configuradas.
5. `SnmpClient.WalkAsync` usa GETBULK no SNMPv2c e GETNEXT no SNMPv1.
6. O coletor agrupa as variáveis por índice e monta os modelos tipados.
7. O ViewModel atualiza as tabelas e a árvore de OIDs.

**Importante:** o agente SNMP do equipamento precisa expor as MIBs correspondentes e permitir UDP/161 a partir do computador. Nem todo fabricante implementa todos os objetos.

## 5. O que o módulo de roteamento mede de verdade

### IP-MIB

A coleta usa `ipRouteTable` para ler destinos, máscaras, next-hops, índices de interface e métricas que o agente disponibiliza. Uma rota IP-MIB não é, por si só, uma adjacência física ou uma LSDB OSPF completa.

### OSPF

O código consulta vizinhos e métricas OSPF. O estado `8` representa `Full` na enumeração da OSPF-MIB. A versão atual ainda não reconstrói a LSDB completa nem executa o SPF normativo do OSPF a partir de Router-LSA e Network-LSA.

A associação exata entre cada vizinho e a métrica da interface local pode variar conforme o agente do fabricante. Por isso, os enlaces OSPF exibidos nesta versão devem ser tratados como dados de diagnóstico/estimativa, e não como uma réplica autoritativa da tabela SPF do roteador.

### Dijkstra

`RoutingEngine.Dijkstra` calcula o menor custo em um grafo direcionado com custos não negativos. A implementação desta versão usa `PriorityQueue`, descartando entradas antigas da fila e evitando somas que excedam `long.MaxValue`.

A capacidade em bits por segundo não participa da escolha do caminho. Ela é mostrada separadamente como informação de capacidade conhecida e gargalo estimado entre os enlaces que possuem velocidade informada.

### BGP

A coleta lê sessões e atributos disponíveis na BGP4-MIB, como peer, prefixo, NEXT_HOP, AS_PATH, MED, LOCAL_PREF e indicador de melhor caminho quando exposto pelo equipamento.

Isso representa a visão do roteador consultado. Não é uma cópia da tabela global da Internet, não descobre todos os sistemas autônomos e não substitui coletores de looking glass, BMP ou fontes públicas de roteamento. A decodificação atual do AS_PATH trata segmentos com ASN de 2 bytes; AS4_PATH e a reconstrução completa de caminhos com ASN de 4 bytes ainda precisam ser implementados.

## 6. Como funciona a busca indexada

`MainViewModel.Routing.RebuildSearchIndex` reconstrói um índice em memória a partir de:

- equipamentos e seus endereços;
- interfaces monitoradas;
- rotas IPv4 e next-hops;
- rotas e peers BGP;
- MACs aprendidos na FDB;
- vizinhos CDP/LLDP já conhecidos pela aplicação;
- quadros recentes;
- OIDs e valores coletados, identificados por equipamento.

O índice cria prefixos de termos para permitir localizar registros por começo do texto. Para uma pesquisa por IP, também é executada uma consulta de prefixo: o programa verifica se o endereço procurado pertence a uma rota coletada. No cálculo do destino, as rotas que cobrem o endereço são ordenadas pelo maior prefixo IPv4 (longest-prefix match) antes de selecionar o next-hop candidato.

**Limitação:** o índice é reconstruído a cada pesquisa e vive apenas na memória. Em inventários grandes, a próxima melhoria será manter um índice incremental e persistente, com atualização quando um equipamento ou uma coleta mudar.

## 7. Melhorias de confiabilidade feitas nesta versão

- Dijkstra passou a usar fila de prioridade, em vez de procurar o menor nó percorrendo todo o dicionário a cada iteração.
- O cálculo evita overflow ao somar métricas e ignora capacidades não finitas.
- A validação de máscara IPv4 rejeita máscaras não contíguas, que não representam prefixos CIDR válidos.
- O coletor de roteamento usa o token da própria rodada; uma coleta antiga cancelada não pode substituir o resultado da coleta mais recente.
- As caminhadas SNMP de IP-MIB, OSPF-MIB e BGP4-MIB passaram a usar as raízes de entrada das tabelas; isso permite interpretar corretamente coluna e índice de cada linha.
- O cliente SNMP limita parâmetros de requisição e valida a estrutura BER, o identificador da requisição, a versão e a comunidade da resposta.
- O inventário ganhou limites de tamanho/quantidade, validação de campos e gravação temporária com nome exclusivo.
- Uma chave SSH desconhecida não é mais aceita automaticamente: a interface pede confirmação e a opção padrão é recusar.
- O host SSH/Telnet e o usuário SSH passam por validação básica antes da conexão.
- A caixa de senha do terminal é limpa após a tentativa de conexão.

## 8. Limitações conhecidas e próximas etapas

1. **OSPF completo:** implementar coleta/normalização da LSDB (Router-LSA, Network-LSA e tipos relevantes), cálculo SPF e comparação com a rota instalada no equipamento.
2. **Identidade dos roteadores:** separar endereço de gerência, Router ID OSPF, endereço de vizinho e NEXT_HOP; não assumir que são o mesmo endereço.
3. **BGP moderno:** implementar AS4_PATH/ASN de 4 bytes, IPv6 unicast, múltiplas famílias de endereço, comunidades estendidas e políticas específicas de fabricante.
4. **SNMPv3:** adicionar autenticação e privacidade (authPriv) para reduzir a exposição de credenciais e dados de gerência.
5. **Busca:** índice incremental, persistência e pesquisa por CIDR/longest-prefix-match com estrutura de trie.
6. **Testes automatizados:** criar projeto de testes para BER, parser SNMP, Dijkstra, máscaras, normalização MAC e decodificação de AS_PATH.
7. **Observabilidade:** logs estruturados com correlação por equipamento e rodada de coleta, sem gravar comunidades, senhas ou payloads sensíveis.

## 9. Compilação e validação no Windows

Requisitos: Windows 10/11, .NET 8 SDK e Visual Studio 2022 com a carga de trabalho **Desenvolvimento para desktop com .NET**.

Na pasta que contém `Netgatewaysaver.csproj`:

```powershell
dotnet restore
dotnet build -c Debug
dotnet run
```

Para confirmar a versão do SDK:

```powershell
dotnet --version
```

A compilação precisa ser executada no Windows porque o projeto usa WPF e `net10.0-windows`. Esta documentação não afirma que o build passou: o ambiente de edição usado para esta revisão não possui o .NET SDK.

## 10. Roteiro didático para estudar o projeto

Estude nesta ordem:

1. `Models/Routing.cs`: entenda os dados que a aplicação manipula.
2. `Services/Snmp.cs`: acompanhe como uma consulta vira bytes BER e como a resposta volta a ser um objeto.
3. `Services/RoutingCollector.cs`: veja como OIDs brutos viram rotas e peers.
4. `Services/RoutingEngine.cs`: acompanhe Dijkstra com um grafo pequeno desenhado no papel.
5. `Services/CalculadorCaminhoMinimo.cs`: entenda a fachada e por que ela chama o motor em vez de duplicar o algoritmo.
6. `ViewModels/MainViewModel.Routing.cs`: veja como os comandos coordenam coleta, cálculo e busca.
7. `MainWindow.xaml`: localize os bindings que apresentam os dados na tela.

Ao estudar cada método, responda: quais dados entram, quais validações são feitas, qual serviço é chamado, o que pode falhar e qual resultado volta para a interface.
