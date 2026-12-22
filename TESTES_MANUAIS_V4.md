# Testes de validação — Netgatewaysaver v4

## Pré-requisitos

- Windows 10/11 x64.
- .NET SDK 10 (o projeto agora utiliza `net10.0-windows`).
- Npcap instalado para captura.
- Nmap instalado em caminho conhecido.
- Agentes SNMPv1/v2c e SNMPv3 de laboratório ou equipamentos de homologação.

## Compilação e dependências

```powershell
dotnet restore .\Netgatewaysaver.slnx --force-evaluate
dotnet list .\Netgatewaysaver.csproj package --vulnerable --include-transitive
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore
```

## Testes automatizados incluídos

```powershell
dotnet run --project .\Tests\Netgatewaysaver.Tests.csproj -c Release
```

A bateria cobre TLV BER válido, mensagens truncadas, fuzz determinístico de cabeçalhos/OIDs, teto de permissões NOC/Administrador, ausência de escalada de suporte, aprovação de escopo exato, uso único e bloqueio de autoaprovação.

## Login e RBAC

1. Apagar somente o arquivo de teste `%APPDATA%\Netgatewaysaver\Security\users.dat` em uma VM descartável para simular primeiro acesso.
2. Confirmar que o primeiro cadastro cria Administrador de redes sem oferecer seleção de cargo.
3. Criar contas de NOC, Suporte técnico e Suporte de campo.
4. Confirmar cinco falhas de senha e bloqueio temporário.
5. Confirmar expiração de sessão e que conta desativada perde acesso em ação subsequente.
6. Confirmar que NOC/Administrador podem abrir gestão de usuários e fila de aprovação.
7. Confirmar que suporte não aprova nem gerencia usuários.

## Aprovações

1. Suporte solicita operação com justificativa e escopo exatos.
2. NOC aprova; testar operação com escopo idêntico.
3. Repetir operação e confirmar que a aprovação não é reutilizável.
4. Alterar IP, permissão ou escopo e confirmar recusa.
5. Tentar autoaprovação e confirmar recusa.
6. Fechar e reabrir aplicação; confirmar persistência de fila e auditoria DPAPI.
7. Confirmar que o histórico não contém senhas, community strings ou payloads.

## SNMP

1. v1 e v2c: GET, WALK, timeout, community incorreta e ACL.
2. v3: usuário USM, SHA-256/AES-128, credenciais distintas, Engine ID, time-window, REPORT, GET, WALK/GETBULK, OID fora da subárvore, timeout e cancelamento.
3. Repetir em pelo menos um agente de cada fabricante homologado (Huawei, Cisco, Juniper e MikroTik), registrando modelo/firmware.
4. Confirmar que o inventário protege as duas senhas v3 por DPAPI e que senhas vazias ao editar mantêm os valores.

## Terminal

1. SSH com fingerprint previamente confirmado por canal independente.
2. Chave desconhecida: padrão recusa; aceitar apenas após comparar fingerprint.
3. Trocar a chave de host após cadastrada: conexão deve ser recusada.
4. keyboard-interactive com prompt `Password:` e com desafio inesperado; a senha não deve ser enviada ao desafio inesperado.
5. Telnet deve mostrar aviso de texto claro; testar apenas em laboratório/rede de gerência protegida.
6. Desativar a conta durante sessão e confirmar que o próximo envio fecha o terminal.

## Nmap, descoberta e captura

1. Confirmar que Nmap não é localizado via PATH; usar caminho absoluto e `nmap.exe`.
2. Confirmar `ArgumentList`, `UseShellExecute=false` e XML com DTD/resolver desativados.
3. Testar destino privado com suporte/NOC.
4. Testar destino público com NOC/Administrador sem bloqueio e com suporte exigindo aprovação para IP/CIDR exato.
5. Testar endereço multicast/reservado e confirmar recusa.
6. Confirmar que `arp.exe` usa o caminho System do Windows.
7. Capturar tráfego de laboratório, verificar buffers limitados, parada, carga e ausência de persistência indevida de payload.

## Critérios para liberar produção

- Build Release sem erros no SDK suportado.
- NuGet Audit sem vulnerabilidades conhecidas não mitigadas e sem falha de feed ignorada.
- Testes automatizados aprovados.
- Homologação SNMPv3 nos equipamentos e firmwares utilizados pelo ISP.
- Teste de autorização para cada operação protegida e revisão de bypasses.
- Fuzzing prolongado de BER e teste de carga de monitoramento/captura.
- Política corporativa de privilégios, Npcap, ACLs e backup DPAPI aprovada.
