# Implementação — SNMPv3, autenticação e RBAC

## Estado nesta revisão

A integração foi aplicada sobre o código enviado pelo usuário, preservando a implementação BER reforçada, os imports explícitos `System.IO`, a divisão de `SpeedTestService.CountingContent.cs`, a correção `FastEthernet` e a versão SSH.NET `2026.0.1`.

## SNMPv3

- `Lextm.SharpSnmpLib` 12.5.9 foi adicionada ao projeto.
- `Services/SnmpV3Client.cs` implementa o cliente USM usando a biblioteca: autenticação HMAC-SHA-256 e privacidade AES-128-CFB (`authPriv`). Há opções internas para SHA-384 e SHA-512; a tela usa SHA-256/AES-128 como perfil padrão. WALK/GETBULK utiliza lista limitada, timeout e token de cancelamento.
- `Services/Snmp.cs` mantém o parser BER próprio para v1/v2c e despacha v3 ao cliente especializado por overloads que recebem `InventoryDevice`.
- `SnmpMonitor`, `RoutingCollector`, coleta de CPU, IF-MIB, LLDP/CDP e teste manual usam a configuração SNMP do equipamento.
- `Models/Monitoring.cs` contém usuário USM e senhas separadas.
- `InventoryStore` protege community e senhas v3 com DPAPI `CurrentUser`.
- A tela de inventário permite selecionar v1, v2c ou v3. Ao editar, campos de senha vazios preservam as credenciais já gravadas.

## Autenticação local

- `LoginWindow` é exibida antes da janela principal.
- Primeiro acesso cria somente a primeira conta Administrador de redes.
- PBKDF2-HMAC-SHA-256, 310.000 iterações, salt aleatório de 16 bytes e hash de 32 bytes.
- Bloqueio temporário de 15 minutos após cinco falhas.
- Sessões de oito horas, revalidadas com o cadastro persistido.
- Gestão de usuários em `GerenciamentoUsuariosWindow`, restrita a NOC/Administrador.

## RBAC e aprovações

- `ControleDeAcesso` define permissões máximas por cargo.
- Administrador de redes e NOC têm acesso máximo.
- Suporte técnico e de campo têm consulta/diagnóstico delimitados; operações privilegiadas exigem aprovação.
- `AprovacoesWindow` apresenta formulário de solicitação para suporte e fila de decisão para NOC/Administrador.
- Aprovação não permite autoaprovação, dura 15 minutos, é de uso único e corresponde ao usuário, permissão e escopo exatos.
- `approvals.dat` é protegido com DPAPI e persiste solicitações, decisões e trilha de auditoria.
- `SessaoAplicacao` revalida conta e sessão. Os pontos de execução protegidos incluem inventário, credenciais, terminal, captura, exportação, Nmap, descoberta e varredura de portas.

## Segurança adicional

- SSH keyboard-interactive responde apenas a um prompt literal `Password:` e não envia senha a desafios desconhecidos.
- Nmap exige caminho absoluto para `nmap.exe`, não procura no PATH e continua usando `ArgumentList`.
- `arp.exe` é chamado pelo caminho absoluto do diretório System do Windows.
- Alvos públicos IPv4 são aceitos para uso ISP. Suporte precisa de aprovação para o IP/CIDR público exato; NOC/Administrador não sofrem bloqueio por serem públicos.
- Testes de BER e RBAC foram adicionados em `Tests/Netgatewaysaver.Tests.csproj`.

## Compatibilidade e aceitação

O projeto foi migrado para `net10.0-windows` e as bibliotecas `System.IO.Ports` e `ProtectedData` foram alinhadas à versão 10.0.16. Esta execução não possui .NET SDK/MSBuild e não executou build, testes nem auditoria NuGet real. A documentação de segurança detalha os testes de aceitação pendentes.
