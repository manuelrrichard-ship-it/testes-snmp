# Registro de decisões de engenharia — 13/12/2026 (preview.3)

| ID | Decisão | Razão | Estado |
|---|---|---|---|
| ARQ-01 | .NET 10 LTS, runtime 10.0.16+ e SDK 10.0.405+ | Base suportada e SDK com correção de CVE do cliente NuGet | Aplicado |
| ARQ-02 | Extrair `Netgatewaysaver.Core` em `net10.0` | Isolar models, serviços de protocolos, monitoramento, autenticação/RBAC sem dependência WPF | Aplicado na estrutura; build pendente |
| ARQ-03 | Preservar host WPF Windows | Não interromper versão operacional já existente | Aplicado |
| ARQ-04 | Criar contratos neutros de plataforma | Inverter dependências e facilitar providers por SO | Aplicado parcialmente |
| ARQ-05 | Introduzir host Avalonia 12.2.1 | UI única para Windows/Linux/macOS sem prender Core ao WPF | Esqueleto inicial aplicado; telas completas pendentes |
| ARQ-06 | Isolar DPAPI, Native Wi-Fi, IP Helper e elevação no host Windows | Evitar P/Invoke Windows dentro do Core | Aplicado |
| SEC-01 | Provider de segredos fail-closed | Impedir gravação/uso quando a plataforma não configurou seu key store | Aplicado |
| PERF-01 | Unificar captura em SharpPcap | Eliminar socket raw IPv4 paralelo e duplicação de CPU/captura | Aplicado; runtime pendente |
| PERF-02 | Limitar cardinalidade IP/porta | Evitar crescimento sem limite sob tráfego volumoso/hostil | Aplicado |
| PERF-03 | Cache DNS positivo/negativo com TTL e limites | Corrigir cache `null`, limitar concorrência e cancelar timeout | Aplicado; runtime pendente |
| PERF-04 | Parser Ethernet com VLAN/IPv4 limitado | Evitar leitura fora de limites e coletar tráfego numa sessão | Aplicado; fuzz/runtime pendente |
| SEC-02 | Manter SSH.NET 2026.0.1 | Versão posterior a advisories de 2026 investigados | Aplicado; NuGet Audit transitivo pendente |
| SEC-03 | Auditar dependências diretas e transitivas em restore | Advisory pode entrar transitivamente e mudar | Configurado; execução pendente |
| COD-01 | Traduzir tipos/métodos próprios quando seguro | Melhorar leitura pt-BR sem renomear APIs externas | Aplicado parcialmente |
| COD-02 | Não manter comentários em C#/XAML | Responsabilidades e decisões ficam nos DOCX/Markdown | Aplicado |
| DOC-01 | Tema roxo Visual Studio Code | Identidade visual consistente | Aplicado no host Avalonia e manuais |

| ARQ-07 | Criar assembly `Netgatewaysaver.Platform.Windows` separado | Evitar compilar provedores nativos do Windows dentro do host multiplataforma/Core | Aplicado; build pendente |
| CAP-01 | Normalizar DLTs comuns para a entrada Ethernet existente | Reutilizar decodificador e manter suporte explícito a SLL v1/v2, raw IP e loopback | Aplicado; captura real pendente |
| CAP-02 | Rejeitar DLTs não reconhecidos e limitar quadros a 1 MiB | Falhar fechado e evitar parsing de formatos desconhecidos ou entradas excessivas | Aplicado; fuzz/runtime pendente |
| CAP-03 | Não inventar endereços MAC ausentes em cabeçalhos cooked/raw | DLT cooked/raw não fornece necessariamente destino Ethernet real | Aplicado; metadados L2 continuam limitados |
| TEST-01 | Adicionar fixtures de DLT e cabeçalhos IP malformados | Cobrir normalização, truncamento, loopback IPv6, IHL e limites | Implementado; execução pendente |

## Decisões deliberadamente adiadas

1. Não implementar armazenamento Linux/macOS com chamadas de shell que exponham segredos em argumentos de processo. O provider precisa usar Secret Service/Keychain por APIs nativas e definir semântica assíncrona sem bloquear o login.
2. Não migrar todas as telas WPF de uma vez; o host Avalonia inicial mostra capacidades detectadas.
3. Não declarar captura IPv6/DLT universal: o agregador de tráfego contabiliza IPv4 e os decoders ainda têm limites por tipo de enlace.
4. Não executar toda a UI como root/admin; privilégios elevados devem ficar numa operação auxiliar limitada.
