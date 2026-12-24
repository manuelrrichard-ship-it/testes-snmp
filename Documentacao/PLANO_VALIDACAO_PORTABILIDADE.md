# Plano de validação de portabilidade — preview 4.1.0-preview.3

## Gates antes do release

1. Confirmar `global.json` com SDK .NET 10.0.405+ e runtime/targeting packs atualizados.
2. Executar restore, lock file e NuGet Audit com a origem de auditoria acessível; corrigir todo advisory transitivo aplicável.
3. Build Release de `Netgatewaysaver.Core` em Windows, Linux e macOS (x64 e ARM64 onde suportado).
4. Build Release do host WPF em Windows.
5. Build Release do host Avalonia em Windows/Linux/macOS; testar X11, Wayland opt-in e macOS nativo de acordo com matriz Avalonia 12.2.1.
6. Rodar `Tests/Core` em cada SO: Ethernet sem VLAN, VLAN simples/dupla, Linux Cooked v1/v2, DLT_RAW, DLT_NULL/LOOP IPv4/IPv6, IPv4 com opções, fragmentação, TCP/UDP, IHL inválido, truncamento e limite de tamanho.
7. Rodar testes Windows de RBAC, aprovação exata, uso único, sessão e autoaprovação.
8. Homologar providers de DPAPI, Secret Service, Keychain, Wi-Fi, portas/PID, ARP/NDP, Nmap, serial e captura.
9. Testar captura em Ethernet, VLAN, Linux Cooked v1/v2, raw IP e loopback. DLT 802.11/radiotap, PPP/PPPoE e outros ainda não são normalizados; Wi-Fi monitor mode depende do backend, chipset, driver e permissões e não deve ser anunciado como implementado.
10. Validar cancelamento, limites de saída de processo, timeout DNS, limites de cardinalidade e memória sob carga.
11. Validar SNMPv1/v2c/v3 com agentes reais; validar OSPF/BGP como dados expostos por MIB/CLI, sem alegar implementar os protocolos de roteamento.
12. Validar SSH host-key pinning, KEX/ciphers permitidos, prompt interativo, banner hostil e limites de tamanho. Telnet permanece sem criptografia.
13. Capturar benchmarks de CPU, alocação, GC, latência e memória em x64 e ARM64 com cenários equivalentes e build Release.
14. Gerar SBOM CycloneDX/SPDX, hash, assinatura e relatórios de build, testes e advisories para cada pacote distribuído.

## Comandos base (PowerShell no Windows)

```powershell
dotnet --info
dotnet restore .\Netgatewaysaver.slnx --force-evaluate
dotnet list .\Netgatewaysaver.Core\Netgatewaysaver.Core.csproj package --vulnerable --include-transitive
dotnet list .\Netgatewaysaver.Desktop\Netgatewaysaver.Desktop.csproj package --vulnerable --include-transitive
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore
dotnet run --project .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release
dotnet run --project .\Tests\Netgatewaysaver.Tests.csproj -c Release
dotnet run --project .\Netgatewaysaver.Desktop\Netgatewaysaver.Desktop.csproj -c Release
```

## Comandos base (Linux/macOS)

```bash
dotnet --info
dotnet restore Netgatewaysaver.slnx --force-evaluate
dotnet list Netgatewaysaver.Core/Netgatewaysaver.Core.csproj package --vulnerable --include-transitive
dotnet list Netgatewaysaver.Desktop/Netgatewaysaver.Desktop.csproj package --vulnerable --include-transitive
dotnet list Netgatewaysaver.Platform.Windows/Netgatewaysaver.Platform.Windows.csproj package --vulnerable --include-transitive
dotnet build Netgatewaysaver.Core/Netgatewaysaver.Core.csproj -c Release
dotnet build Netgatewaysaver.Desktop/Netgatewaysaver.Desktop.csproj -c Release
dotnet run --project Tests/Core/Netgatewaysaver.Core.Tests.csproj -c Release
```

## Matriz mínima

| Sistema | UI | Core | Captura | Wi-Fi | Segredos | Ports/PID |
|---|---|---|---|---|---|---|
| Windows 11 x64 | WPF + Avalonia | A validar | Npcap | Native Wi-Fi | DPAPI | IP Helper |
| Ubuntu 25.x x64 | Avalonia | A validar | libpcap | NetworkManager pendente | Secret Service pendente | ss/proc pendente |
| Debian 13 ARM64 | Avalonia | A validar | libpcap | NetworkManager pendente | Secret Service pendente | ss/proc pendente |
| macOS 26 ARM64 | Avalonia | A validar | BPF/libpcap | CoreWLAN pendente | Keychain pendente | lsof/API pendente |

## Estado presente

A estação de edição não possui `dotnet`, MSBuild ou compilador C#. XML de projetos/XAML/solução e verificações estruturais podem ser feitos, mas não substituem restore, build, testes runtime, auditoria NuGet ou homologação com hardware. Linux/macOS são alvos da arquitetura; não declarar certificação destas plataformas até completar todos os gates.
