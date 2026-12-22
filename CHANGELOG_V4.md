## 4.1.0-preview.8 — correções de integração de APIs internas

- Corrigidas chamadas à `SerieDeslizante`: `Add` foi substituído pelo método existente `Adicionar`.
- Corrigidas chamadas ao `MotorDeAlarmes` para `ContarAtivos`, `ObterTotais` e `LimparDispositivo`.
- Corrigidas chamadas ao `MonitorSnmp` para `ObterSeriesTotais`, `ObterSeriesDeInterfaces` e `ConsultarAgora`.
- Corrigida a chamada ao `AmostradorDeVazao`: `Update` foi substituído por `Atualizar`.
- Corrigida a leitura do adaptador: `InformacoesDaRede.Read` foi substituída por `InformacoesDaRede.Ler`.
- Corrigidos os nomes dos comandos MVVM usados no code-behind para corresponder aos métodos `[RelayCommand]` existentes.
- Não foram criados métodos vazios nem aliases artificiais para mascarar incompatibilidades.
- Validação estática dos identificadores reportados: nenhuma das referências antigas permanece nos arquivos C#.
- Build .NET e testes não executados neste ambiente: o comando `dotnet`/SDK não está instalado.

## 4.1.0-preview.7 — 22/12/2026
- Evolução inicial do núcleo NMS óptico e topologia física.

## 4.1.0-preview.6 — 22/12/2026

- Criados assemblies `Netgatewaysaver.Platform.Linux` e `Netgatewaysaver.Platform.MacOS`.
- Linux: consulta Wi-Fi via NetworkManager/nmcli, sockets TCP/UDP e associação PID via `/proc`, segredos via Secret Service e elevação via `geteuid`.
- macOS: consulta Wi-Fi pelo subsistema AirPort, sockets TCP/UDP e processos via `lsof`, segredos via Keychain/Security.framework e elevação via `geteuid`.
- Mantido o provedor Windows e alterado seu target para `net10.0`, permitindo que o host Avalonia multiplataforma referencie os três provedores.
- Adicionado registro automático dos serviços de plataforma no host Avalonia e catálogo de capacidades atualizado.
- Vizinhos IPv4/IPv6 continuam usando comandos nativos selecionados pelo leitor compartilhado; captura utiliza SharpPcap com o backend nativo correspondente.
- Homologação de build e execução nos três sistemas ainda pendente.

# Changelog Netgatewaysaver

## 4.1.0-preview.5 — 22/12/2026

### Correções após revisão do pacote Copia(5)
- Corrigido o acesso à propriedade inexistente `ConexaoLocalExibida.EstadoDoAdaptador`; a ordenação das conexões locais utiliza a propriedade real `State`.
- O retorno da chamada inicial de dimensionamento de `GetExtendedTcpTable` e `GetExtendedUdpTable` agora é verificado, aceitando `ERROR_INSUFFICIENT_BUFFER` (122) como resultado esperado quando o buffer ainda não foi alocado.
- Conversões numéricas do leitor Wi-Fi e formatação do estado TCP usam cultura invariável.
- Preservados os projetos WPF, Core, Avalonia, provedor Windows, serviços, modelos, segurança, testes e documentação.

### Validação
- Estrutura dos seis projetos da solução e XML dos arquivos de projeto verificados.
- Build, restore, testes automatizados e NuGet Audit não executados: este ambiente não possui .NET SDK/MSBuild. A revisão é estática e não certifica compilação.

## 4.1.0-preview.3 — 13/12/2026

### Portabilidade e arquitetura
- Separado o assembly `Netgatewaysaver.Platform.Windows` do Core para DPAPI, Native Wi-Fi, IP Helper e detecção de elevação.
- O Core (`net10.0`) mantém contratos e serviços sem referências diretas a APIs Windows.
- O host WPF permanece funcional como alvo Windows; o host Avalonia é um painel inicial de capacidades, ainda sem equivalência funcional às telas WPF.
- O catálogo não anuncia provedores Windows como ativos no host Avalonia quando não foram registrados.

### Captura e desempenho
- Mantido um único motor de captura SharpPcap; o socket raw IPv4 paralelo continua removido.
- Criado `NormalizadorDeQuadrosCapturados` para Ethernet, Linux Cooked v1/v2, IP bruto, DLT_NULL e DLT_LOOP.
- Ethernet comum segue sem cópia de buffer; quadros que precisam de conversão são normalizados para o decoder existente.
- Validados limites de tamanho, cabeçalhos mínimos, IHL e comprimento IPv4 antes do decoder.
- Metadados de disponibilidade dos endereços físicos seguem até o decoder: Ethernet informa origem/destino; Linux Cooked informa origem quando aplicável; raw/loopback não inventam MAC.
- A interface usa “—” quando o endereço físico não existe na representação capturada, e MAC sintético não é associado ao inventário de hosts.
- O limite de 1 MiB também é aplicado após a inclusão do cabeçalho Ethernet de compatibilidade.
- `Tests/Core` declara agora 18 verificações para formatos de enlace, loopback IPv6, truncamentos, IHL, limites e semântica de MAC. A execução ainda está pendente.
- Agregação por IP/porta permanece IPv4; DLTs 802.11/radiotap, PPP e outros não reconhecidos são recusados explicitamente.

### Segurança e cadeia de fornecimento
- `ProtecaoSegredosAplicacao.Configurar` passa a aceitar somente a primeira configuração do provedor, impedindo substituição em tempo de execução.
- `Directory.Build.props` centraliza Nullable, analisadores, NuGet Audit completo e lock files.
- `NuGet.Config` limita a origem de pacotes e a origem de auditoria a nuget.org.
- Scripts de validação exigem SDK .NET 10.0.405 ou superior dentro da linha 10.0 e verificam avisos NuGet transitivos em WPF, Core, Avalonia e provider Windows.

### Estado de validação
- Estrutura XML/projetos e referências estáticas verificadas.
- Os testes Core foram ampliados, mas não executados nesta estação: não há .NET SDK/MSBuild instalado.
- Restore, build, auditoria transitiva, runtime, captura com Npcap/libpcap/BPF e homologação física permanecem gates obrigatórios.

## 4.1.0-preview.1 — 13/12/2026

### Arquitetura e portabilidade
- Criado projeto `Netgatewaysaver.Core` (`net10.0`) sem dependência WPF.
- Criados contratos de plataforma para segredo, Wi-Fi, portas locais, vizinhos, Nmap, elevação e captura.
- Isolada implementação DPAPI em `Plataformas/Windows`.
- Adicionado provider Windows de Wi-Fi e contratos de leitor; ViewModel principal injeta `ILeitorDeRedesWifi`.
- Adicionada descoberta best-effort da tabela de vizinhos IPv6 em Windows/Linux/macOS.
- Localizador Nmap reconhece caminhos absolutos padrão nos três sistemas.

### Desempenho e robustez
- Scanner TCP opera com pool de trabalhadores limitado.
- Descoberta de hosts limita concorrência e faixa IPv4 em /22.
- Agregador de tráfego limita 4096 IPs e 4096 combinações de porta/protocolo.
- Leitura de tabela de vizinhos aplica timeout, cancelamento e limite da saída incremental.
- Mantidos limites de buffers, quadros, fluxos e amostras no serviço de captura.
- Corrigida duplicação de campo e overloads SNMPv3.

### Código, documentação e tema
- Removidos comentários C# e XAML.
- Renomeados tipos e métodos do domínio para português onde não quebra APIs externas/bindings.
- Atualizado tema para paleta inspirada no Visual Studio Code roxo.
- Adicionados manuais DOCX 05–09 e registros Markdown.

### Limitações
- WPF continua Windows-only; Avalonia não foi implementado.
- Linux/macOS ainda não possuem providers completos para Wi-Fi, segredo, portas/PID e captura homologada.
- Não foi possível executar build, restore, testes de runtime ou NuGet Audit nesta estação sem .NET SDK/MSBuild.
- A versão permanece preview de engenharia, não release de produção.

## 4.0.0-preview.3
- SNMPv3 authPriv, login/RBAC/aprovações, integração de monitoramento/roteamento e hardening Windows.

## 4.1.0-preview.7 — evolução NMS óptico e topologia física
- Adicionados modelos de elementos ópticos, leituras, métricas, canais DWDM e limites por perfil.
- Adicionado analisador de saúde óptica e cálculo de ocupação/capacidade de canais.
- Adicionados modelos de pontos físicos, trechos de fibra, enlaces L1/L2/L3/MPLS e evidências de descoberta.
- Adicionados testes de limites ópticos, ocupação DWDM e conversões THz/nm.
- Documentadas as lacunas de coleta real, MIBs proprietárias, LSDB/LSA, MPLS e comprovação do caminho físico.
- Build/testes não executados: SDK .NET ausente no ambiente desta atualização.
