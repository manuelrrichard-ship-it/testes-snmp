# Revisão de segurança — Netgatewaysaver v4 / integração SNMPv3 e RBAC

**Escopo:** revisão estática do código e implementação das pendências de autenticação, autorização, aprovação, auditoria, SNMPv3 e endurecimento de execução. O cenário considerado é uma estação profissional usada por equipe de ISP/NOC, analistas e administradores autorizados. Captura de tráfego, execução elevada, monitoramento de endereços públicos e acesso a equipamentos são capacidades legítimas nesse cenário; sua existência, isoladamente, não é classificada como vulnerabilidade.

> **ATENÇÃO — ainda não liberar como produção.** As funcionalidades descritas abaixo foram incorporadas ao código-fonte, mas esta execução não dispõe do .NET SDK/MSBuild nem de Windows para compilar WPF, executar os testes ou validar agentes SNMP reais. O bloqueio de produção agora é de validação e aceitação operacional, não uma lista de telas ou módulos ainda ausentes. O projeto foi migrado para `net10.0-windows` e as bibliotecas de sistema foram alinhadas à linha 10.0.16. Ainda é necessário executar o build/testes no SDK 10 e homologar agentes reais.

## 1. Modelo de ameaça e premissas operacionais

- **Operadores autorizados:** Administrador de redes e NOC têm teto máximo de permissões; suporte técnico e suporte de campo têm permissões delimitadas e podem solicitar aprovação por operação.
- **Atores não confiáveis:** conta local comprometida, usuário sem cargo, equipamento remoto comprometido, agente SNMP malformado, servidor SSH malicioso, executável externo substituído e atacante na rede de gerência.
- **Ativos:** credenciais SNMP, credenciais de terminal, inventário, topologia, capturas, fingerprints SSH, decisões de aprovação e disponibilidade da estação.
- **Fronteiras:** login local, ViewModels, serviços, arquivos DPAPI, rede de gerência, terminal remoto, Npcap e executáveis externos.

A aplicação não presume que IP público seja não autorizado. IPv4 unicast público pode ser monitorado/diagnosticado por operador de ISP. Para cargos de suporte, varreduras em destinos públicos exigem aprovação do NOC/Administrador vinculada ao IP/CIDR exato. NOC e Administrador mantêm acesso máximo.

## 2. SNMPv1, v2c e v3

- SNMPv1/v2c continuam disponíveis para compatibilidade com legado. A community trafega sem criptografia; usar ACL no agente, VLAN/rede de gerência segregada e community somente leitura.
- SNMPv3 foi integrado pelo cliente especializado `Services/SnmpV3Client.cs`, usando USM `authPriv`, autenticação HMAC-SHA-256 e privacidade AES-128-CFB. O cliente delega descoberta de Engine ID, localização de chaves e proteção anti-replay à biblioteca #SNMP.
- GET e WALK/GETBULK são encaminhados pelo `SnmpClient` conforme a versão configurada no equipamento. O WALK usa lista limitada para interromper a coleta no teto configurado e `CancellationToken`/timeout. Monitoramento, vizinhos e coleta de roteamento usam o mesmo perfil.
- Credenciais SNMPv3 são separadas em usuário USM, senha de autenticação e senha de privacidade. As duas senhas devem ser diferentes e ter ao menos 8 bytes. O inventário protege community e segredos v3 com DPAPI `CurrentUser`.
- A interface oferece o perfil SHA-256/AES-128. A autorização de MIBs é configurada no agente via VACM; o cliente não provisiona VACM remotamente.

## 3. Login, identidade e sessão

- `LoginWindow` é obrigatória na inicialização; não há usuário/senha padrão.
- No primeiro uso, o assistente cria a primeira conta como Administrador de redes. O cargo não é selecionável no login.
- Senhas: PBKDF2-HMAC-SHA-256, salt aleatório de 16 bytes, hash de 32 bytes e 310.000 iterações; comparação em tempo constante.
- Cinco tentativas inválidas geram bloqueio temporário de 15 minutos. Mensagens de login não revelam se a conta existe.
- Cadastro e desativação de usuários são restritos a NOC/Administrador. A aplicação impede desativar a própria conta e o último administrador ativo.
- Dados de conta são protegidos por DPAPI `CurrentUser`, com gravação temporária e substituição atômica.
- Sessões duram até oito horas e são revalidadas contra o cadastro antes das operações protegidas. Desativação ou mudança de cargo invalida a sessão na próxima ação protegida. Logout encerra a aplicação.

## 4. Matriz RBAC e aprovação

| Permissão | Suporte técnico | Suporte de campo | NOC | Administrador |
|---|---:|---:|---:|---:|
| Consultar monitoramento/inventário/topologia | Sim | Parcial | Sim | Sim |
| Executar diagnóstico | Sim | Sim | Sim | Sim |
| Consultar capturas | Aprovação | Aprovação | Sim | Sim |
| Exportar dados | Aprovação | Aprovação | Sim | Sim |
| Cadastrar/alterar equipamento | Aprovação | Aprovação | Sim | Sim |
| Gerenciar credenciais | Aprovação | Aprovação | Sim | Sim |
| Terminal remoto | Aprovação | Aprovação | Sim | Sim |
| Alterar configuração de rede/alvo público | Aprovação | Aprovação | Sim | Sim |
| Gerenciar usuários/aprovar solicitações | Não | Não | Sim | Sim |

As permissões são avaliadas no contexto de sessão, não apenas por visibilidade de botão. Os pontos de execução incluem cadastro/alteração/remoção de inventário, alteração de credenciais, terminal, captura, exportação, Nmap, descoberta de hosts e varredura de portas.

Aprovações:
- somente NOC/Administrador podem aprovar ou rejeitar;
- solicitante não pode aprovar a própria solicitação;
- justificativa e escopo são obrigatórios;
- validade de 15 minutos;
- uso único e correspondência exata de solicitante, permissão e escopo;
- permissões de gestão de usuários e aprovação não podem ser elevadas por aprovação temporária;
- pedidos, decisões e consumo são persistidos em `approvals.dat`, protegidos por DPAPI, com trilha de auditoria contendo ator, cargo, alvo, operação, resultado e horário.

## 5. Terminal SSH/Telnet/serial

- SSH verifica fingerprint da chave de host. Chave desconhecida exige confirmação explícita, com padrão de recusa; a equipe deve comparar fingerprint por canal independente. Alteração de chave já conhecida é recusada.
- Keyboard-interactive responde somente a um prompt literal de senha reconhecido; desafios desconhecidos recebem resposta vazia e não recebem a senha.
- Host e usuário são validados; PasswordBox é limpo após tentativa de conexão.
- Telnet permanece para legado, com aviso explícito de que usuário, senha e comandos trafegam em texto claro. Não é classificado como bug por existir; deve ser usado somente em rede de gerência controlada ou console fora de banda.
- A sessão terminal revalida a conta ao enviar texto e fecha quando a conta é desativada ou expira.

## 6. Nmap, descoberta e alvos públicos

- Nmap usa `ProcessStartInfo.ArgumentList` e `UseShellExecute=false`; o executável deve ser `nmap.exe` em caminho absoluto. A descoberta não procura mais `nmap.exe` no PATH.
- O processo usa o diretório do executável e não concatena argumentos em shell.
- A leitura XML usa `DtdProcessing.Ignore` e `XmlResolver=null`.
- `arp.exe` é iniciado pelo caminho absoluto do diretório System do Windows, não pelo PATH.
- A política aceita IPv4 unicast, inclusive público. Destinos públicos exigem aprovação exata para cargos de suporte; NOC/Administrador podem operar normalmente. Endereços não especificados, multicast e reservados são recusados.
- DNS é resolvido antes do scanner e o endereço IP resultante é usado na operação, reduzindo re-resolução durante a mesma tarefa.

## 7. Captura, dados e inventário

- Captura Npcap permanece uma função operacional; início é protegido por autorização. Os buffers internos são limitados. Capturas e exports podem conter metadados sensíveis; retenção e compartilhamento devem seguir política do ISP.
- Inventário usa DPAPI `CurrentUser` para segredos e valida tamanho, quantidade de registros e campos. Metadados de equipamento permanecem em JSON.
- Fingerprints SSH não são segredos, mas sua integridade importa; manter o perfil do Windows protegido.
- Não gravar senhas, communities ou payloads em logs. A trilha de auditoria implementada registra metadados de operação, sem segredos.

## 8. Parser BER e testes de robustez

- O parser local v1/v2c mantém limites de comprimentos, offsets, OIDs e varbinds.
- O cliente v3 usa biblioteca mantida, não criptografia USM implementada manualmente.
- Foi adicionado o projeto `Tests/Netgatewaysaver.Tests.csproj`, com testes de TLV válido, truncamento, fuzz determinístico de cabeçalhos/OIDs e testes de RBAC, escopo, uso único e autoaprovação.
- Executar os testes em Windows com `dotnet run --project .\Tests\Netgatewaysaver.Tests.csproj -c Release`. O fuzz determinístico atual é uma bateria inicial, não substitui fuzzing prolongado, corpus de agentes reais e revisão independente.

## 9. Dependências e auditoria NuGet

O projeto usa NuGet Audit em modo `all` e promove NU1901–NU1904 a erros de build. NU1900 (feed de auditoria indisponível) permanece visível como falha de verificação, mas não é confundido com uma vulnerabilidade confirmada. A dependência `System.Management` foi removida por não haver uso no código.

Pacotes diretos mantidos/introduzidos nesta integração:

- CommunityToolkit.Mvvm 8.2.2
- Lextm.SharpSnmpLib 12.5.9
- ManagedNativeWifi 2.7.0
- SharpPcap 6.3.0
- SSH.NET 2026.0.1 (versão do projeto enviado pelo usuário)
- System.IO.Ports 10.0.16
- System.Security.Cryptography.ProtectedData 10.0.16

A análise transitiva real depende de `dotnet restore` e `dotnet list package --vulnerable --include-transitive` em ambiente com feed NuGet acessível. Não afirmar “sem vulnerabilidades” sem essa saída.

## 10. Pendências de aceitação antes de produção

1. Compilar e validar `net10.0-windows` no SDK/runtime suportado.
2. Executar restore, build Release, testes e NuGet Audit no Windows 10/11.
3. Validar SNMPv3 SHA-256/AES-128, Engine ID, time-window, REPORT, GETBULK, timeout e cancelamento em equipamentos/emuladores Huawei, Cisco, Juniper e MikroTik.
4. Executar fuzzing prolongado de BER e testes de carga de WALK/monitoramento/captura.
5. Fazer teste de autorização ponta a ponta para cada comando e cada serviço; confirmar que nenhum caminho alternativo contorna RBAC.
6. Verificar ACL NTFS herdadas de `%APPDATA%\Netgatewaysaver\Security` na imagem corporativa do Windows.
7. Validar Nmap e Npcap com políticas de execução e privilégios adotadas pelo ISP.
8. Decidir se o ISP exige AD/LDAP/SSO. O modo local está implementado; integração de domínio não foi adicionada sem endpoint, política e requisitos de identidade corporativos.

## Conclusão

As pendências de código da integração incremental — login inicial, RBAC, fila de aprovação, persistência de aprovação/auditoria, revalidação de sessão, SNMPv3 e endurecimento dos executáveis — foram incorporadas nesta cópia. O status continua **preview de validação** até build, testes, auditoria transitiva e ensaios com equipamentos reais. Não é correto remover o alerta de produção antes dessas evidências.
