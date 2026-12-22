# Relatório de integração — 4.0.0-preview.3

## Base e preservação

A fonte de trabalho foi `Netgatewaysaver - Copia(1).rar`, enviado pelo operador. A versão `Netgatewaysaver-v4-preview.zip` do histórico foi usada somente para comparação de três vias e integração dos recursos SNMPv3/RBAC anteriores. Foram preservadas as alterações locais de `System.IO`, a separação `SpeedTestService.CountingContent.cs`, o enum `NetworkInterfaceType.FastEthernet` e SSH.NET 2026.0.1.

## Implementações incluídas

1. SNMPv3 USM `authPriv`, SHA-256/AES-128, cliente #SNMP 12.5.9, GET e WALK/GETBULK com teto de itens, timeout e cancelamento.
2. SNMPv3 integrado ao modelo de inventário, armazenamento DPAPI, teste de equipamento, monitoramento e coleta de roteamento.
3. Login obrigatório e assistente de criação do primeiro Administrador de redes.
4. PBKDF2-HMAC-SHA-256, salt aleatório, bloqueio de tentativas, sessão de oito horas e revalidação de conta.
5. Gestão de usuários por NOC/Administrador.
6. RBAC com NOC/Administrador no teto máximo e suporte com permissões limitadas.
7. Solicitação e aprovação de operação, sem autoaprovação, expiração de 15 minutos, uso único e escopo exato.
8. Persistência DPAPI de aprovações e trilha de auditoria.
9. Autorização nos pontos de execução de inventário, credenciais, terminal, captura, exportação, Nmap, descoberta e varredura.
10. SSH keyboard-interactive não envia senha a prompts desconhecidos; Nmap não usa PATH; `arp.exe` usa caminho absoluto.
11. IPv4 público permitido no cenário ISP; suporte exige aprovação para destino público exato.
12. Test harness de BER/RBAC e NuGet Audit configurado.
13. Target atualizado para `net10.0-windows`; System.IO.Ports e ProtectedData 10.0.16.
14. Quatro manuais DOCX e documentação Markdown separada.

## Validações executadas nesta sessão

- Comparação estrutural com a base enviada.
- XML parse dos XAML, `.csproj` e `.slnx`.
- Verificação de marcadores de conflito, contagem estrutural básica de chaves e handlers XAML.
- Revisão estática de chamadas e assinaturas alteradas.
- Integridade dos ZIPs de entrega.

## Validações não executadas

O ambiente não possui `dotnet`, MSBuild ou Windows. Não foram executados restore, compilação, testes runtime, NuGet Audit real, fuzzing runtime, interface WPF ou comunicação com agentes SNMP. O test harness foi incluído, mas ainda não foi executado.

## Próximos comandos no Windows com .NET 10 SDK

```powershell
dotnet restore .\Netgatewaysaver.slnx --force-evaluate
dotnet list .\Netgatewaysaver.csproj package --vulnerable --include-transitive
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore
dotnet run --project .\Tests\Netgatewaysaver.Tests.csproj -c Release
```

O projeto permanece **preview de validação** até esses comandos passarem, o NuGet Audit ser revisado e o SNMPv3 ser homologado nos modelos/firmwares efetivamente usados pelo ISP.
