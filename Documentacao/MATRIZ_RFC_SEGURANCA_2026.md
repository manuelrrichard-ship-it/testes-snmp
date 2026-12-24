# Matriz RFC, segurança e vulnerabilidades — 13/12/2026

| Referência | Tema | Aplicação |
|---|---|---|
| RFC 10001 / BCP 91 (ago/2026) | DNS dual-stack; obsoleta RFC 3901 | Não presumir DNS só IPv4; testar resolvers e servidores autoritativos IPv4/IPv6. |
| RFC 8200 / STD 86 | IPv6 | Parsers, endereços e captura IPv6. |
| RFC 4861 | Neighbor Discovery | Distinguir NDP de ARP; validar vizinhos IPv6. |
| RFC 9293 / STD 7 | TCP | Scanner connect, estados e timeouts. |
| RFC 3411 / 3414 | Arquitetura SNMP e USM | SNMPv3, autenticação e segurança. |
| RFC 7860 | HMAC SHA-2 SNMPv3 | Auth SHA-2. |
| RFC 3826 | AES-128-CFB SNMPv3 | Privacidade authPriv. |
| RFC 4271 | BGP-4 | Contexto para exibir visão de agente BGP. |
| RFC 7454 | BGP Operations and Security (BCP) | Filtragem, proteção de sessões e higiene operacional; o app não implementa BGP speaker. |
| RFC 8212 | Default EBGP Route Propagation Behavior (BCP) | Política explícita de import/export em eBGP; relevante para checklist de auditoria. |
| RFC 9234 | BGP Roles e OTC | Prevenção/detecção de route leak em relações provider/customer/peer/RS. |
| RFC 2328 | OSPFv2 | Distinguir MIB de SPF/LSDB completo. |
| RFC 5709 | OSPFv2 HMAC-SHA | Avaliar autenticação criptográfica nos equipamentos. |
| RFC 5340 / 7166 | OSPFv3 e proteção | IPv6 e mecanismos de integridade/autenticação conforme ambiente. |
| RFC 9142 | SSH KEX | Revisar e deprecar algoritmos fracos. |
| RFC 8446 | TLS 1.3 | Integrações HTTPS e segurança de canal. |
| RFC 9325 | BCP TLS/DTLS | Recomendações para configurações e versões TLS modernas, interpretadas junto a atualizações posteriores. |

| RFC 4861 | Neighbor Discovery IPv6 | Separar NDP de ARP e reconhecer anúncios/solicitações. |
| RFC 4862 | IPv6 Stateless Address Autoconfiguration | Diagnósticos de SLAAC e contexto dos endereços IPv6. |

## Segurança de software

- NIST SP 800-218 SSDF 1.1: final. SP 800-218 Rev.1 v1.2 foi localizado como draft, não tratar como final.
- OWASP ASVS 5.0.0: padrão web, adaptar controles úteis para desktop sem alegar conformidade integral.
- CISA Product Security Bad Practices v2 e KEV: checar vulnerabilidades exploradas e riscos de ciclo de vida.
- NuGet Audit: `NuGetAudit=true`, `NuGetAuditMode=all`, nível low; warnings NU1900–NU1905 promovidos a erro. O audit transitivo exige restore.
- .NET 10.0.16 (08/12/2026): CVE-2026-133286 corrige DoS em `System.Security.Cryptography.Cose` (>=10.0.0 <10.0.16; confirmar se pacote é transitivo), CVE-2026-133293 corrige buffer lifetime em sockets assíncronos no Windows, CVSS 8.1.
- .NET SDK 10.0.405 corrige CVE-2026-136567, NuGet Client RCE por bypass de Package Source Mapping em comparações culturalmente sensíveis. `global.json` fixa 10.0.405 com `rollForward=latestFeature`.

## Advisories SSH.NET

SSH.NET 2026.0.1 consta como patch para GHSA-fpgr-j7rx-jw2p (SftpClient allocation) e GHSA-h4g8-5qcx-7ccw (SCP path traversal), ambos publicados 14/11/2026. A base verificada não chama `SftpClient` nem `ScpClient`. Há advisories de agosto de 2026 para parser de banner SSH e `maximum_packet_size=0`; corrigidos na linha 2026.0.0. Manter versão atualizada e repetir audit.

## Atualização de arquitetura 4.1.0-preview.3

- `Netgatewaysaver.Core` (`net10.0`) contém modelos, serviços compartilháveis, autenticação/RBAC e contratos; nenhuma referência direta a WPF, DPAPI, ManagedNativeWifi, IP Helper ou WindowsIdentity foi encontrada no projeto Core.
- `Netgatewaysaver.Platform.Windows` agora é um assembly separado para DPAPI, Native Wi-Fi, IP Helper e elevação. O host WPF referencia esse projeto.
- `Netgatewaysaver.Desktop` usa Avalonia 12.2.1, mas permanece painel inicial de capacidades; não substitui as telas WPF e não registra automaticamente os providers Windows.
- `ProtecaoSegredosAplicacao` falha fechado e só aceita a primeira configuração do provedor durante a execução.
- `GerenciadorDeCaptura` permanece como sessão única SharpPcap. `NormalizadorDeQuadrosCapturados` aceita DLT_EN10MB (1), Linux Cooked v1 (113), Linux Cooked v2 (276), DLT_RAW (12), DLT_NULL (0) e DLT_LOOP (108); Ethernet comum segue sem cópia. Outros DLTs são rejeitados.
- Normalizador valida o tamanho máximo de 1 MiB, cabeçalhos mínimos, versão IP, IHL e comprimento total mínimo IPv4. Os indicadores de disponibilidade dos MACs físicos chegam ao decoder: Ethernet informa origem/destino, Linux Cooked pode informar somente origem e raw/loopback não inventam MAC; a interface mostra “—” e não associa valores sintéticos ao inventário.
- Agregador de fluxos IP/porta continua IPv4; normalizar pacote IPv6 não significa estatísticas IPv6 completas. Wi-Fi 802.11/radiotap, PPP e DLTs não mapeados permanecem pendentes.
- Cache DNS tem TTL positivo/negativo, limite de 8192 registros e seis consultas simultâneas com prazo de 1,5 s.
- `Tests/Core` contém 18 verificações declaradas; não foram executadas nesta estação sem SDK.

## Fontes primárias

- https://www.rfc-editor.org/rfc/rfc10001.html
- https://www.rfc-editor.org/rfc/rfc7454.html
- https://www.rfc-editor.org/rfc/rfc8212.html
- https://www.rfc-editor.org/rfc/rfc9234.html
- https://www.rfc-editor.org/rfc/rfc5709.html
- https://www.rfc-editor.org/rfc/rfc5340.html
- https://www.rfc-editor.org/rfc/rfc7166.html
- https://www.rfc-editor.org/rfc/rfc9325.html
- https://www.rfc-editor.org/rfc/rfc4861.html
- https://www.rfc-editor.org/rfc/rfc4862.html
- https://www.rfc-editor.org/
- https://csrc.nist.gov/pubs/sp/800/218/final
- https://asvs.owasp.org/
- https://www.cisa.gov/known-exploited-vulnerabilities-catalog
- https://www.cisa.gov/resources-tools/resources/product-security-bad-practices
- https://github.com/sshnet/SSH.NET/security/advisories
- https://github.com/sshnet/SSH.NET/releases
- https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages
- https://nvd.nist.gov/vuln/search
- https://osv.dev/
- https://devblogs.microsoft.com/dotnet/dotnet-and-dotnet-framework-december-2026-servicing-updates/
- https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.16/10.0.16.md
- https://github.com/advisories/GHSA-8r59-977p-9r4v
- https://github.com/dotnet/sdk/security/advisories/GHSA-5rmc-f92p-8qg2
- https://github.com/the-tcpdump-group/libpcap/blob/master/pcap/sll.h
- https://github.com/the-tcpdump-group/libpcap/blob/master/pcap/dlt.h
- https://www.tcpdump.org/linktypes.html
- https://github.com/AvaloniaUI/Avalonia/releases/tag/12.2.1
- https://www.nuget.org/packages/ManagedNativeWifi/3.1.0
- https://github.com/dotpcap/sharppcap
