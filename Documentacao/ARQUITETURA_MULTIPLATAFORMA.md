# Arquitetura multiplataforma — preview 4.1.0-preview.3

## Estado da implementação

A solução contém `Netgatewaysaver.Core` (`net10.0`), o host WPF Windows (`net10.0-windows`), o host Avalonia (`net10.0`) e o assembly `Netgatewaysaver.Platform.Windows` (`net10.0`) com integrações nativas específicas do Windows. O Core compila os modelos, serviços de protocolo, monitoramento, lógica de inventário e autenticação/RBAC que não dependem diretamente de WPF. O host WPF conserva telas existentes e integrações nativas do Windows. O host Avalonia é uma primeira casca multiplataforma de inspeção de capacidades; ainda não substitui todas as telas WPF nem configura todos os serviços de plataforma.

## Projetos e fronteiras

- `Netgatewaysaver.Core`: Models, Services, autenticação local, RBAC, sessão e contratos neutros. Não referencia WPF nem DPAPI.
- `Netgatewaysaver`: host WPF Windows, bootstrap, telas e ViewModels.
- `Netgatewaysaver.Platform.Windows`: assembly de implementação para DPAPI, Native Wi-Fi, IP Helper API e elevação.
- `Netgatewaysaver.Desktop`: host Avalonia 12.2.1, UI roxa, painel de capacidades do Core. Ainda não é a interface completa.
- `Tests/Core`: testes portáveis para contratos, agregação Ethernet/IPv4 e normalização dos DLTs suportados.
- `Tests`: testes da aplicação WPF e RBAC.

## Contratos de plataforma

- `IProtecaoSegredos`: armazenamento seguro de segredos. `ProtecaoSegredosAplicacao` falha de forma fechada enquanto nenhum provedor for configurado.
- `ILeitorDeRedesWifi`: coleta de redes disponíveis.
- `ILeitorDePortasLocais`: conexões locais e metadados de processo.
- `ILeitorDeVizinhosDeRede`: tabela ARP/NDP.
- `ILocalizadorDeNmap`: localização validada de executável externo.
- `IVerificadorDePermissoesElevadas`: estado de privilégio do sistema operacional.
- `IControladorDeCaptura`: ciclo de vida da captura de pacotes.

O contrato `ILeitorDePortasLocais` já está injetado no ViewModel WPF; a implementação Windows é fornecida pelo assembly `Netgatewaysaver.Platform.Windows`. A existência de um contrato não significa que os providers de todos os sistemas estejam implementados. O catálogo de capacidades distingue disponibilidade, permissão, dependência ausente e implementação pendente.

## Providers por plataforma já isolados

- Windows: `ProtecaoSegredosDpapi`, `VerificadorDeElevacao`, `PortasLocais` via IP Helper API e `LeitorDeRedesWifi` via ManagedNativeWifi.
- Windows/Linux/macOS: SharpPcap é utilizado por um único `GerenciadorDeCaptura`; o backend nativo e permissões variam (Npcap, libpcap/BPF).
- Linux/macOS: providers de Secret Service/Keychain, Wi-Fi nativo e inventário de portas/PID ainda não implementados.
- Descoberta de vizinhos e localização do Nmap usam caminhos condicionais por SO e executáveis absolutos; exigem homologação no ambiente real.

## Otimização aplicada

O segundo capturador baseado em socket raw IPv4/SIO_RCVALL foi removido. Agora o `GerenciadorDeCaptura`/SharpPcap distribui o mesmo quadro ao decoder L2 e ao `AgregadorDeTrafego`, eliminando duas sessões de captura simultâneas. `NormalizadorDeQuadrosCapturados` reconhece Ethernet (DLT 1), Linux Cooked v1 (113), Linux Cooked v2 (276), IP bruto (12), NULL (0) e LOOP (108). Ethernet é encaminhado sem cópia; os demais formatos são convertidos para o formato de entrada do decoder. Em SLL, o endereço MAC de origem só é copiado quando o tipo de hardware é Ethernet e o comprimento do endereço permite; o destino não está presente nesses cabeçalhos e o campo sintético não deve ser tratado como endereço real. O agregador reconhece Ethernet/VLAN e IPv4; só lê portas TCP/UDP no primeiro fragmento. O monitor de tráfego por IP/porta permanece IPv4 nesta fase. A normalização de DLT não significa suporte a todos os protocolos de enlace nem agregação IPv6 completa.

O `ResolvedorDeNomes` usa cache positivo/negativo com TTL, tamanho limitado a 8192 registros, concorrência máxima de seis consultas e timeout cancelável de 1,5 s; falhas DNS deixam de tentar inserir `null` em `ConcurrentDictionary`.

## Pendências por sistema operacional

| Área | Windows | Linux | macOS |
|---|---|---|---|
| Interface | WPF atual | Avalonia inicial; telas completas pendentes | Avalonia inicial; telas completas pendentes |
| Segredos | DPAPI configurada | Secret Service pendente | Keychain SecItem pendente |
| Wi-Fi | ManagedNativeWifi configurado | NetworkManager/D-Bus pendente | CoreWLAN pendente |
| Portas/PID | IP Helper API | `/proc`/`ss` pendente | `lsof`/API nativa pendente |
| Captura | Npcap/SharpPcap, DLTs a homologar | libpcap; DLT 1/113/276/12/0/108 normalizados; permissões e runtime pendentes | BPF/libpcap; DLT 1/12/108 normalizados quando reportados; permissões e runtime pendentes |
| Tabela vizinhos | ARP/NDP best-effort | `ip neigh` best-effort | `arp`/`ndp` best-effort |
| Nmap | caminho absoluto validado | caminho absoluto validado | caminho absoluto validado |
| Serial | COM | ttyUSB/ttyACM | cu.* |
| Protocolos SNMP/SSH/TCP | Core compartilhado | Core compartilhado | Core compartilhado |

## Segurança e execução elevada

A UI nunca deve iniciar como root/admin apenas para capturar ou consultar um recurso. Implementar privilégios mínimos por operação, helper de captura restrito quando necessário, RBAC interno, aprovação escopada e auditoria sem segredo. DPAPI não pode ser copiada para outro SO; a migração deve descriptografar na sessão autenticada do Windows e reproteger em Keychain/Secret Service. O provider de segredos comum começa sem implementação e falha fechado até o host configurar um provider válido.


## Atualização preview 4.1.0-preview.6

Os provedores de Wi-Fi, portas/PID, proteção de segredos e elevação agora possuem implementações por sistema operacional. Consulte `RELATORIO_PORTABILIDADE_PREVIEW6.md` para dependências, limitações e a matriz de homologação. O host Avalonia seleciona o provedor nativo por `RegistroDeProvedoresDaPlataforma`; o WPF permanece Windows-only. A existência de um provedor não significa que o recurso esteja operacional sem dependências e permissões do host.
