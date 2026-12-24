# Revisão de engenharia — Netgatewaysaver 4.1.0-preview.3

**Data de referência:** 13/12/2026  
**Natureza:** revisão estática, integração parcial e pesquisa documental. Não é certificado de build, auditoria independente nem homologação de hardware.

## Estado da solução

A solução mantém o host WPF Windows, extraiu o núcleo para `Netgatewaysaver.Core` (`net10.0`), criou o host inicial Avalonia 12.2.1 (`net10.0`) e separou integrações nativas em `Netgatewaysaver.Platform.Windows` (`net10.0`). Linux/macOS são alvos arquiteturais, mas não estão homologados e ainda não têm paridade funcional com o host Windows.

## Alterações preservadas das etapas anteriores

- SNMPv1/v2c com parser BER local e SNMPv3 USM authPriv via SharpSnmpLib.
- Autenticação PBKDF2, sessões, RBAC, aprovações escopadas e auditoria sem segredos.
- SSH.NET com validação de host key e terminal Telnet legado identificado como não criptografado.
- Nmap iniciado por caminho absoluto e `ArgumentList`; descoberta e scanner TCP com limites.
- Proteção DPAPI atrás de `IProtecaoSegredos`; provider Windows configurado no bootstrap WPF.
- Contratos neutros de Wi-Fi, portas locais, vizinhos, permissões, captura e segredos.
- Código C#/XAML sem comentários; nomes próprios em português quando isso não quebra APIs externas, protocolos ou bindings.

## Alterações desta etapa — preview.3

- Novo assembly `Netgatewaysaver.Platform.Windows` reúne DPAPI, Native Wi-Fi, IP Helper e detecção de elevação.
- `Netgatewaysaver.Core` permanece em `net10.0` e não tem referências diretas a APIs Windows/WPF identificadas na inspeção estática.
- ViewModel WPF recebe `ILeitorDePortasLocais` e `IVerificadorDePermissoesElevadas` por construtor; PID é preservado na conversão do inventário de sockets.
- O catálogo de capacidades diferencia provider configurado de provider ainda não registrado no host Avalonia.
- Captura permanece em uma única implementação SharpPcap. O socket raw IPv4/SIO_RCVALL duplicado não foi encontrado na base atual.
- Criado `NormalizadorDeQuadrosCapturados` para DLT Ethernet (1), Linux Cooked v1 (113), Linux Cooked v2 (276), Raw IP (12), NULL (0) e LOOP (108).
- Ethernet passa pelo caminho sem cópia. Conversões usam buffer independente, limitado; DLT desconhecido é rejeitado.
- Validados tamanho de 1 MiB, cabeçalhos mínimos, versão IP, IHL e comprimento total mínimo IPv4. Disponibilidade de MAC físico é propagada do normalizador ao decoder; a interface mostra “—” quando não capturado, e MAC sintético não é associado ao inventário de hosts. O limite de 1 MiB também é verificado depois do encapsulamento de compatibilidade.
- `Tests/Core` passou a declarar 18 verificações, incluindo DLTs, loopback IPv6, cabeçalhos malformados, limites e semântica de MAC físico. Execução continua pendente.
- `Directory.Build.props` centraliza analisadores, nullable, NuGet Audit e lock files; `NuGet.Config` restringe feed de pacote e auditoria a nuget.org.
- Scripts PowerShell e shell exigem SDK 10.0.405 ou patch posterior dentro da linha .NET 10 e consultam advisories dos projetos relevantes.
- Manual DOCX 11 documenta DLTs, responsabilidades, limites semânticos, desempenho, testes, critérios de aceite e fontes.

## Dependências diretas registradas

- CommunityToolkit.Mvvm 8.4.2
- Lextm.SharpSnmpLib 12.5.9
- ManagedNativeWifi 3.1.0 (assembly Windows)
- SharpPcap 6.3.1
- SSH.NET 2026.0.1
- System.IO.Ports 10.0.16
- System.Security.Cryptography.ProtectedData 10.0.16 (assembly Windows)
- Avalonia 12.2.1

Essas versões são a fotografia da base e devem ser confrontadas novamente com NuGet Audit, OSV/NVD e advisories dos mantenedores no momento do restore/release. A configuração de auditoria não é evidência de que a auditoria foi executada.

## Pesquisa e decisões de segurança

- SDK .NET 10.0.405: versão corrigida para CVE-2026-136567 (NuGet Client / Package Source Mapping). A orientação do advisory inclui atualização de todas as instalações afetadas e limpeza dos caches NuGet após a atualização.
- Runtime .NET 10.0.16: patch de manutenção de dezembro de 2026; runtime e SDK são componentes diferentes e precisam ser mantidos atualizados separadamente.
- SSH.NET 2026.0.1 foi mantido após advisories de 2026 investigados; não foram encontradas chamadas `ScpClient`/`SftpClient` no código analisado. Isso não substitui auditoria transitiva e monitoramento contínuo.
- RFC 10001 / BCP 91 (2026) reforça a necessidade de interoperabilidade DNS IPv4/IPv6. A descoberta de vizinhos e monitoramento precisam preservar endereços de ambas as famílias, ainda que algumas métricas atuais permaneçam IPv4.
- Identificadores DLT e formatos Linux Cooked vêm das definições libpcap/tcpdump, não de RFCs.
- Princípios de NIST SSDF, OWASP ASVS (adaptado a desktop), CISA Secure by Design e KEV são referências de processo; não alegar conformidade certificada.

## Limitações conhecidas

- Não há implementação Linux/macOS para Secret Service, Keychain, Wi-Fi nativo ou portas/PID locais.
- O host Avalonia ainda não possui telas operacionais equivalentes a login, inventário, terminal, monitoramento e ferramentas WPF.
- A captura depende de Npcap (Windows), libpcap (Linux) ou BPF/libpcap (macOS), permissões e suporte real ao DLT reportado.
- DLT 802.11/radiotap, PPP/PPPoE específicos e outros formatos não estão implementados.
- Agregação de tráfego IP/porta continua IPv4; IPv6 não pode ser anunciado como telemetria completa nesta versão.
- O catálogo de capacidades não certifica a disponibilidade de drivers, hardware ou permissões; isso exige verificação em runtime.

## Validação indisponível nesta estação

Não há `dotnet`, MSBuild ou compilador C# disponível no ambiente de edição. Portanto não foram executados `restore`, `build`, testes runtime, NuGet Audit transitivo, benchmark, UI WPF/Avalonia nem captura real. XML de projetos/XAML/solução, referências, comentários e estrutura foram inspecionados estaticamente. Não afirmar que compila ou que está livre de vulnerabilidades até que os gates do `PLANO_VALIDACAO_PORTABILIDADE.md` passem em ambientes reais.

## Referências operacionais

- CVE-2026-136567 / NuGet SDK: https://github.com/dotnet/sdk/security/advisories/GHSA-5rmc-f92p-8qg2
- .NET 10.0.16: https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.16/10.0.16.md
- SSH.NET advisories: https://github.com/sshnet/SSH.NET/security/advisories
- RFC 10001: https://www.rfc-editor.org/rfc/rfc10001.html
- libpcap SLL/DLT: https://github.com/the-tcpdump-group/libpcap/blob/master/pcap/sll.h e https://github.com/the-tcpdump-group/libpcap/blob/master/pcap/dlt.h
- Avalonia 12.2.1: https://github.com/AvaloniaUI/Avalonia/releases/tag/12.2.1
