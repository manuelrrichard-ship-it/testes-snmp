# Bibliotecas, dependências NuGet e namespaces importados

## 1. Pacotes NuGet diretos

| Pacote | Versão | Camada / uso |
|---|---:|---|
| CommunityToolkit.Mvvm | 8.2.2 | Apresentação/ViewModels: `ObservableObject`, `[ObservableProperty]`, `[RelayCommand]` e geração de propriedades/comandos. |
| Lextm.SharpSnmpLib | 12.5.9 | Serviços: cliente SNMPv3 USM `authPriv`, mensagens, BER/ASN.1, autenticação e privacidade. |
| ManagedNativeWifi | 2.7.0 | Serviços: consulta de adaptadores e redes Wi-Fi pelo Windows Native Wi-Fi API. |
| SharpPcap | 6.3.0 | Serviços: captura de quadros por Npcap/libpcap. |
| SSH.NET | 2026.0.1 | Serviços: sessões SSH, autenticação e ShellStream. |
| System.IO.Ports | 10.0.16 | Serviços: comunicação serial/console COM. |
| System.Security.Cryptography.ProtectedData | 10.0.16 | Segurança/serviços: DPAPI `CurrentUser` para credenciais e arquivos locais protegidos. |

`System.Management` foi removido porque não há uso do namespace nem de tipos dessa biblioteca no código atual. Não manter dependências sem função identificável.

## 2. Namespaces externos

| Namespace | Arquivos principais | Importância |
|---|---|---|
| `CommunityToolkit.Mvvm.ComponentModel` | ViewModels | Base observável e atributos que geram propriedades notificáveis. |
| `CommunityToolkit.Mvvm.Input` | ViewModels | Atributos que geram comandos WPF a partir de métodos. |
| `Lextm.SharpSnmpLib` | `Services/SnmpV3Client.cs` | Tipos ASN.1/SNMP (`Variable`, `ObjectIdentifier`, `OctetString`). |
| `Lextm.SharpSnmpLib.Messaging` | `Services/SnmpV3Client.cs` | Mensagens GET e GETBULK, transporte e tratamento de respostas. |
| `Lextm.SharpSnmpLib.Security` | `Services/SnmpV3Client.cs` | USM, provedores HMAC-SHA-2 e AES. |
| `ManagedNativeWifi` | `Services/WifiScanner.cs` | Enumeração e dados de redes/adaptadores Wi-Fi. |
| `SharpPcap` | `Services/CaptureManager.cs` | Captura de pacotes e interfaces de captura. |
| `Renci.SshNet` | `Services/TerminalSessions.cs` | Cliente SSH e ShellStream. |
| `Renci.SshNet.Common` | `Services/TerminalSessions.cs` | Tipos de autenticação interativa e eventos SSH. |

## 3. Namespaces internos do projeto

- `Netgatewaysaver.Models`: modelos compartilhados entre serviços e ViewModels; evita transportar objetos de UI para dentro de serviços.
- `Netgatewaysaver.Services`: comunicação, parsing, descoberta, monitoramento, roteamento, terminal, inventário e captura.
- `Netgatewaysaver.Security`: autenticação, sessão, autorização, aprovação, auditoria e janelas de gestão de segurança.
- `Netgatewaysaver.ViewModels`: estado e comandos que alimentam a interface.
- `Netgatewaysaver.Converters`: conversores de dados usados por bindings WPF e controles.

## 4. Namespaces do .NET por responsabilidade

| Família | Exemplos de uso |
|---|---|
| `System.Net`, `System.Net.Sockets`, `System.Net.NetworkInformation` | Endereços IP, DNS, UDP/TCP, interfaces, ping e conectividade. |
| `System.IO`, `System.Text`, `System.Text.Json` | Arquivos, fluxos, codificação, JSON e persistência local. `System.IO` é importado explicitamente em arquivos que usam `File`, `Directory`, `Path` ou `Stream`; não é incluído automaticamente por todos os perfis de `ImplicitUsings`. |
| `System.Security.Cryptography` | PBKDF2, RNG, comparação de hash, limpeza de buffers e DPAPI. |
| `System.Diagnostics` | Stopwatch, Process e execução de ferramentas externas. |
| `System.Buffers.Binary` | Leitura de inteiros em ordem de bytes para decodificação de quadros. |
| `System.Text.RegularExpressions` | Validação e extração de padrões de dados de protocolos/saídas. |
| `System.IO.Ports` | Portas COM e comunicação serial. |
| `System.Windows.*` | WPF: janelas, controles, bindings, Dispatcher, interop e renderização. |
| `System.Xml`, `System.Xml.Linq` | Leitura de XML do Nmap com DTD desabilitado e resolver nulo. |
| `System.Collections.Concurrent`, `System.Collections.ObjectModel` | Estruturas concorrentes e coleções observáveis. |

## 5. Inventário completo de imports por arquivo

O inventário de `using` do código-fonte foi gerado junto desta documentação em `Documentacao/INVENTARIO_USINGS.md`. Ele registra cada namespace e os arquivos que o importam. Usings globais gerados pelo SDK não aparecem necessariamente nos arquivos; por isso o documento também registra a configuração `ImplicitUsings` do `.csproj`.

## 6. Auditoria das dependências

O `.csproj` habilita `NuGetAudit`, `NuGetAuditMode=all` e trata NU1901–NU1904 como erros. Executar no Windows com feed NuGet acessível:

```powershell
dotnet restore .\Netgatewaysaver.slnx --force-evaluate
dotnet list .\Netgatewaysaver.csproj package --vulnerable --include-transitive
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore
```

A auditoria transitiva não pode ser atestada sem a saída desses comandos. O pacote `Lextm.SharpSnmpLib` 12.5.9 foi selecionado como atualização de patch publicada em 07/12/2026; confirmar novamente no restore/audit antes de release.
