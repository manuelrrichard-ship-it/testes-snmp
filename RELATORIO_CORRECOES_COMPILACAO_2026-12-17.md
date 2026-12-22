# Relatório de revisão e correções — Netgatewaysaver 4.1.0-preview.3

Data: 17/12/2026
Base analisada: `Netgatewaysaver-4.1.0-preview.3-Multiplataforma.zip` recuperada da Library.

## Resumo executivo

A análise estática encontrou dois defeitos concretos que explicam erros de membros inexistentes e incompatibilidade entre contratos e implementações, além de uma configuração de destino que não identificava explicitamente o projeto de plataforma como Windows. As correções foram aplicadas nesta cópia de trabalho.

**Limitação de validação:** este ambiente não possui `dotnet` nem MSBuild. Portanto, não foi possível executar restore, compilação, testes automatizados ou NuGet Audit. Esta entrega é uma correção estática, ainda dependente de build no Visual Studio.

## Defeitos encontrados e corrigidos

### 1. Contrato de leitura Wi-Fi incompatível com o ViewModel

- Arquivo: `Netgatewaysaver.Core/Contratos/ContratosDePlataforma.cs`
- Antes: `ILeitorDeRedesWifi.ConsultarAsync` retornava `IReadOnlyList<RedeWifiDisponivel>`.
- O ViewModel `ModeloDeVisaoPrincipal` passava o resultado para `Mesclar`, que recebe `IReadOnlyList<EstadoDaRedeWifi>`.
- A implementação Windows ainda fazia uma conversão explícita para `RedeWifiDisponivel`, criando dois modelos concorrentes para a mesma leitura.
- Correção: o contrato passou a retornar `IReadOnlyList<EstadoDaRedeWifi>`, que já é o modelo consumido pelo ViewModel; a conversão redundante e o record `RedeWifiDisponivel` foram removidos.

### 2. Propriedade inexistente na API ManagedNativeWifi

- Arquivo: `Plataformas/Windows/LeitorDeRedesWifiWindows.cs`
- Antes: acesso a `bss.SignalStrength`.
- O projeto referencia ManagedNativeWifi 3.1.0. A partir da linha 3.0.1, a biblioteca renomeou a propriedade `SignalStrength` de `BssNetworkPack` para `Rssi`.
- Correção: leitura agora utiliza `bss.Rssi`.
- Evidência: release notes da versão 3.1.0 no NuGet e documentação da biblioteca.

### 3. Target framework do provedor Windows

- Arquivo: `Netgatewaysaver.Platform.Windows/Netgatewaysaver.Platform.Windows.csproj`
- Antes: `net10.0`, apesar de o assembly conter integração com Windows Identity, DPAPI, Native Wi-Fi e IP Helper API.
- Correção: destino alterado para `net10.0-windows` e `EnableWindowsTargeting=true`. Isso torna explícita a fronteira de plataforma e reduz ambiguidades de análise de APIs específicas do Windows.

## Bibliotecas verificadas

| Biblioteca | Versão declarada | Verificação |
|---|---:|---|
| CommunityToolkit.Mvvm | 8.4.2 | Pacote e versão publicados no NuGet |
| Lextm.SharpSnmpLib | 12.5.9 | Pacote publicado; compatível com .NET 8 ou superior |
| SharpPcap | 6.3.1 | Pacote publicado; declara suporte a Windows, Linux e macOS |
| SSH.NET | 2026.0.1 | Pacote publicado; compatível com .NET 8 ou superior |
| ManagedNativeWifi | 3.1.0 | Pacote publicado; API `BssNetworkPack.Rssi` confirmada nas notas de versão |
| Avalonia | 12.2.1 | Pacote publicado e compatível com .NET 8 ou superior |
| System.IO.Ports | 10.0.16 | Mantido; requer validação de restore/runtime |
| ProtectedData | 10.0.16 | Mantido no provedor Windows |

## Itens que ainda exigem compilação real

1. Restore completo da solução e validação de todas as versões transitivas.
2. Build Release dos cinco projetos da solução.
3. Execução dos testes `Tests/Core` e `Tests`.
4. Verificação de APIs SharpPcap, SharpSnmpLib, SSH.NET e Avalonia contra as assemblies efetivamente restauradas.
5. Teste de inicialização do WPF e do host Avalonia.
6. Teste de Wi-Fi em Windows 11, incluindo permissão de localização quando exigida pelo sistema.
7. Testes de captura com Npcap instalado e permissões normais/elevadas.

## Comandos para validar no Windows com Visual Studio/.NET 10 SDK

```powershell
dotnet --info
dotnet restore .\Netgatewaysaver.slnx --force-evaluate
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore
dotnet run --project .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release
dotnet run --project .\Tests\Netgatewaysaver.Tests.csproj -c Release
dotnet list .\Netgatewaysaver.slnx package --vulnerable --include-transitive
```

Se houver erros restantes, enviar o conteúdo completo da janela **Lista de Erros** e a saída de **Build** do Visual Studio, incluindo códigos `CSxxxx`, `NUxxxx` e `NETSDKxxxx`.
