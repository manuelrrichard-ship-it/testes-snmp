# Relatório de implementação multiplataforma — 4.1.0-preview.6

## Objetivo

Substituir as dependências nativas exclusivas do Windows por provedores equivalentes para Linux e macOS, mantendo os contratos de `Netgatewaysaver.Core`.

## Implementações adicionadas

### Linux — `Netgatewaysaver.Platform.Linux`

- Wi-Fi: NetworkManager por `nmcli`, incluindo SSID, BSSID, sinal, canal, frequência quando exposta pelo NetworkManager, segurança e indicação de rede conectada.
- Portas locais: leitura de `/proc/net/tcp`, `tcp6`, `udp` e `udp6`.
- Associação de sockets a processos: inspeção de `/proc/[pid]/fd` e leitura de `/proc/[pid]/comm`.
- Segredos: Secret Service por `secret-tool`; o material secreto fica no chaveiro da sessão e o arquivo da aplicação guarda uma referência opaca com verificação de contexto.
- Elevação: `geteuid()` via libc.

Dependências e limitações: NetworkManager ativo para Wi-Fi; `libsecret-tools` e um chaveiro Secret Service desbloqueado para segredos. PID/nome de processos de outros usuários pode não estar visível sem permissões adicionais. A varredura de Wi-Fi e a tabela de sockets devem ser validadas nas distribuições suportadas.

### macOS — `Netgatewaysaver.Platform.MacOS`

- Wi-Fi: consulta do subsistema AirPort pelo `system_profiler SPAirPortDataType -json`, com extração de SSID, BSSID, sinal, canal, segurança e modo PHY quando expostos pelo sistema.
- Portas locais: sockets TCP/UDP e processos por `lsof -nP -iTCP -iUDP`.
- Segredos: Keychain por `Security.framework` e tipos de dados de `CoreFoundation`, sem passar o conteúdo do segredo como argumento de processo.
- Elevação: `geteuid()` via `libSystem`.

Dependências e limitações: `system_profiler` e `lsof` fazem parte das ferramentas do sistema; dados de redes próximas e processos podem depender da versão do macOS, permissões de privacidade e privilégios do usuário. O Keychain pode solicitar autorização ao usuário na primeira utilização.

### Integração

- Criados projetos de plataforma independentes para Linux e macOS.
- O projeto Windows passou a direcionar `net10.0`, preservando suas APIs nativas em tempo de execução e permitindo referência pelo host Avalonia multiplataforma.
- O host Avalonia registra o provedor correspondente ao sistema operacional em `RegistroDeProvedoresDaPlataforma`.
- O catálogo de capacidades agora identifica provedores configurados e informa quando dependências ou permissões ainda precisam ser verificadas.
- A leitura de vizinhos IP usa os comandos nativos já selecionados no serviço compartilhado (`arp`, `ip neigh` e `ndp`).
- Captura de pacotes permanece com SharpPcap, dependendo de Npcap, libpcap ou BPF conforme o sistema.

## Limitações ainda existentes

- O host Avalonia continua sendo um painel técnico de capacidades; ele ainda não contém todas as telas e fluxos da aplicação WPF.
- A implementação de Wi-Fi macOS depende da estrutura JSON fornecida pelo `system_profiler`; deve ser comparada com saídas reais de versões macOS suportadas.
- O parser de `lsof` e a leitura de `/proc/net` precisam de testes automatizados com IPv4, IPv6, sockets UDP, listeners e processos sem permissão.
- Captura de pacotes, Nmap, serial, SSH e SNMP dependem de bibliotecas, executáveis, drivers e permissões locais; a presença do provedor não garante disponibilidade operacional.
- Os arquivos de lock NuGet devem ser regenerados com `dotnet restore` no ambiente de integração.

## Validação

Não foi possível executar `dotnet restore`, `dotnet build`, testes ou auditoria NuGet porque o ambiente de edição não contém o .NET SDK/MSBuild. Também não há máquinas Linux e macOS neste ambiente para homologar os comandos e APIs nativos. A versão deve ser considerada implementação integrada para validação, não uma build homologada.

## Matriz mínima de homologação

1. Windows 10/11: varredura Wi-Fi, portas TCP/UDP com PID, DPAPI, elevação e captura Npcap.
2. Ubuntu LTS e Fedora: NetworkManager, Wi-Fi 2,4/5/6 GHz, `/proc/net`, processos com e sem privilégios, Secret Service e libpcap.
3. macOS suportado: redes Wi-Fi próximas e conectada, `lsof`, Keychain com autorização, BPF e captura.
4. Em todos: IPv4/IPv6, ausência de adaptador Wi-Fi, dependência ausente, permissão negada, timeout e cancelamento.
