# Arquitetura de software e decisões de programação

## 1. Organização em camadas

| Camada | Responsabilidade | Exemplos |
|---|---|---|
| Apresentação WPF | Janelas, controles, eventos e bindings | `MainWindow`, `LoginWindow`, `AprovacoesWindow` |
| ViewModels | Estado da interface, comandos e coordenação | `MainViewModel.*` |
| Modelos | Dados de domínio e resultados | `InventoryDevice`, `DeviceSnapshot`, `RoutingEntry` |
| Serviços | Comunicação, coleta, cálculo e persistência | `SnmpClient`, `SnmpMonitor`, `RoutingCollector`, `CaptureManager` |
| Segurança | Identidade, cargos, autorização e auditoria | `AutenticadorLocal`, `ControleDeAcesso`, `GerenciadorDeAprovacoes` |
| Bibliotecas externas | Implementações especializadas de protocolos e APIs do sistema | #SNMP, SSH.NET, SharpPcap, ManagedNativeWifi |

## 2. MVVM e classes parciais

A interface WPF usa MVVM para separar apresentação e lógica. `MainViewModel` é dividido em arquivos parciais por domínio (Monitoring, Network, Routing, Terminal, Tools, Nmap, Inspector e Topology). `partial` é usado para dividir uma mesma classe entre arquivos sem criar instâncias ou hierarquias artificiais. A divisão facilita localizar responsabilidades, mas não elimina o acoplamento interno; por isso os serviços continuam responsáveis por operações de domínio reutilizáveis.

## 3. Composição, interfaces e classes abstratas

A composição é o padrão preferido: o ViewModel coordena serviços concretos, e cada serviço concentra uma responsabilidade. Interfaces são usadas quando existe contrato substituível, como `ITerminalSession`, que permite ao fluxo de terminal trabalhar com SSH, Telnet e serial sem conhecer a implementação concreta.

Classes abstratas só devem ser introduzidas quando várias especializações compartilham estado e comportamento invariável. Não se deve criar uma classe abstrata apenas para reduzir linhas ou centralizar métodos sem comportamento comum. A classe abstrata não é lenta por si; o custo de chamadas virtuais é normalmente irrelevante diante de rede, I/O, parsing e alocação. O risco principal de abstração excessiva é arquitetural: navegação difícil, dependências implícitas e hierarquias rígidas.

## 4. Assincronismo

`async/await` é empregado principalmente em operações de I/O que aguardam rede, sockets, DNS, SSH, HTTP, processos externos ou leitura de fluxos. Enquanto a operação aguarda, a thread da interface pode continuar responsiva. `CancellationToken` permite interromper tarefas quando o operador cancela ou a janela encerra.

Não se usa `async` como decoração de métodos puramente matemáticos ou operações pequenas em memória. Cálculos de Dijkstra, formatação e transformação de dados permanecem síncronos quando são curtos. Para loops de captura e polling, concorrência e limites são explícitos; a interface recebe atualizações pelo Dispatcher.

## 5. Segurança como camada transversal

A autenticação ocorre antes de abrir `MainWindow`. `SessaoAplicacao` centraliza a sessão atual e revalida a conta antes de operações protegidas. `ControleDeAcesso` avalia cargo e permissão. `GerenciadorDeAprovacoes` persiste solicitações, decisões e auditoria. A interface não é a única barreira: comandos e serviços de operação também validam permissões.

## 6. Fluxos principais

### Monitoramento

`MainViewModel` → `SnmpMonitor` → `SnmpClient` → (SNMPv1/v2c: BER local; SNMPv3: `SnmpV3Client` / #SNMP) → `InventoryStore` para persistência das credenciais.

### Roteamento

`MainViewModel.Routing` → `RoutingCollector` → `SnmpClient` → tabelas de MIB → modelos de rota, peers BGP e adjacências OSPF → `RoutingEngine` / `CalculadorCaminhoMinimo`.

### Terminal

`MainViewModel.Terminal` → `ITerminalSession` → `SshSession`, `TelnetSession` ou `SerialSession`. O fluxo de SSH valida fingerprint e não responde a prompts keyboard-interactive desconhecidos.

### Captura

`MainViewModel.Network` → `CaptureManager` → SharpPcap/Npcap → `FrameDecoder` / `PacketDissector` → modelos e controles WPF. A captura tem buffers limitados e exige autorização no início.

### Aprovação

Login → `SessaoAplicacao` → `ControleDeAcesso`. Suporte envia solicitação com permissão, justificativa e escopo; NOC/Administrador aprova ou rejeita; a aprovação é consumida uma única vez na operação com o mesmo escopo.

## 7. Limites atuais

A arquitetura local de identidade não inclui AD/LDAP/SSO. O código precisa ser validado em Windows; integração com agentes reais, carga de captura e política corporativa de privilégios não pode ser simulada apenas por análise estática. A versão atual utiliza `net10.0-windows`; build e homologação no SDK 10 ainda são necessários.
