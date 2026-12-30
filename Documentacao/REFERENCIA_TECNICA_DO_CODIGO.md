# Netgatewaysaver — Referência técnica do código

**Referência do produto:** 4.1.0-preview.127  
**Público:** desenvolvedores, integradores, administradores e profissionais de engenharia de software e redes.

Este documento descreve a organização do código, as responsabilidades dos componentes e a justificativa técnica das escolhas identificáveis na arquitetura do produto. As justificativas são apresentadas como propriedades e compromissos da solução, não como relato da sua criação. O catálogo é organizado por subsistemas, com os principais pontos de extensão e leitura; não é uma reprodução linha a linha de todas as classes.

## 1. Estrutura da solução e dependências

A solução utiliza C# e .NET 10. Os componentes são distribuídos em projetos com responsabilidades distintas, reunidos em `Netgatewaysaver.slnx`. O cliente móvel possui seu próprio arquivo de projeto.

| Projeto / diretório | Responsabilidade e justificativa |
|---|---|
| `Netgatewaysaver.csproj` | Host Windows WPF, janelas de operação, controles gráficos e view models. WPF atende às necessidades de interface desktop Windows, sem obrigar toda a lógica a dependências visuais. |
| `Netgatewaysaver.Core/` | Biblioteca .NET independente de WPF; reúne contratos de plataforma, coletores de roteamento e arquivos compartilhados de `Models/`, `Services/` e segurança por inclusão explícita no projeto. Isso centraliza os modelos e evita compilar duplicadamente os mesmos tipos no host. |
| `Netgatewaysaver.Desktop/` | Host Avalonia com registro de provedores Windows, Linux e macOS; separa apresentação multiplataforma de lógica de domínio. A disponibilidade de módulos não deve ser presumida equivalente à do host WPF. |
| `Netgatewaysaver.Platform.Windows/`, `Netgatewaysaver.Platform.Linux/`, `Netgatewaysaver.Platform.MacOS/` | Projetos de integração nativa que usam os arquivos em `Plataformas/`. Encapsulam particularidades de cada SO, inclusive capacidades e armazenamento protegido. |
| `Netgatewaysaver.Noc/` | Serviços, cadastro, painel web, sensores, análise de topologia, engenharia e notificações operacionais; mantém as regras do NOC separadas das janelas. |
| `Netgatewaysaver.PostgreSql/` | Implementações de persistência compartilhada via Npgsql. Evita misturar SQL e consultas operacionais com componentes de apresentação. |
| `Netgatewaysaver.Sonda/` | Executável de coleta, serviços contínuos, API operacional, planos, cofre remoto e integração com central. Possibilita funcionamento sem interface aberta. |
| `Netgatewaysaver.Movel/` | Cliente de plantão .NET MAUI (Android; iOS quando o ambiente suporta). Separa interação móvel da hospedagem das rotinas pesadas de coleta. |
| `Tests/` | Projetos de testes e cenários de verificação. Permitem exercitar contratos, parsers e cálculos separadamente dos equipamentos reais. |
| `Infraestrutura/` e `Exemplos/` | Esquemas de banco, configuração de serviços e modelos para parametrização. Mantêm infraestrutura e instalação fora das classes de domínio. |

```mermaid
flowchart TD
    W["Host WPF"] --> C["Core"]
    D["Host Avalonia"] --> C
    W --> N["NOC"]
    D --> N
    S["Sonda"] --> N
    N --> C
    N --> P["PostgreSql"]
    P --> C
    W --> PW["Platform.Windows"]
    D --> PW
    D --> PL["Platform.Linux"]
    D --> PM["Platform.MacOS"]
    PW --> C
    PL --> C
    PM --> C
    M["App móvel"] -. "API operacional" .-> S
```

Setas contínuas resumem dependências de projeto relevantes; a seta pontilhada indica comunicação operacional. O grafo não pressupõe implantação conjunta de todos os executáveis.

## 2. Convenções e escolhas de engenharia de software

| Escolha | Razão técnica | Compromisso e limite |
|---|---|---|
| C# e .NET 10 | Tipagem estática, runtime gerenciado, bibliotecas de rede e execução assíncrona adequadas a serviços e aplicações desktop. | Exige SDK/runtime compatível e dependências nativas quando o protocolo ou host precisa delas. |
| MVVM e data binding | Separar estado de tela, comandos e apresentação de serviços de domínio; permitir atualização sem reimplementar lógica em eventos de interface. | Nem toda janela é exclusivamente MVVM: existem pontos de coordenação e janelas WPF com code-behind. |
| Contratos e adaptadores | Isolar acesso a protocolos, fabricantes, armazenamento e SO; permitir substituição por implementação compatível. | Uma interface declarada não demonstra que todos os adaptadores de mercado estão disponíveis. |
| Modelos tipados, enums e records | Expressar identidades, estados, resultados e permissões em estruturas explícitas. | Campos opcionais devem preservar desconhecido; não preencher lacunas com valores arbitrários. |
| Async/await e CancellationToken | Não bloquear a UI durante I/O e permitir término de consultas e serviços. | Cancelamento não substitui timeout nem controla sozinho a carga; dependências externas precisam respeitar os limites. |
| Paralelismo controlado e filas | Aproveitar I/O concorrente sem consultas ilimitadas; desacoplar geração e entrega de dados. | Saturação, backlog, falha de disco e retries exigem monitoração e política de retenção. |
| JSON local e PostgreSQL | Persistência simples em instalações individuais e transações/consultas compartilhadas em implantação distribuída. | Há diferenças de concorrência, desempenho e manutenção; não presumir equivalência total entre modos. |
| UTC e unidades explícitas | Comparar leituras distribuídas, evitar ambiguidades de fuso e sustentar cálculos de taxa e tendência. | Requer relógios sincronizados e semântica de unidade correta no agente. |
| Nomenclatura em português no domínio | Tornar a leitura acessível às equipes locais, mantendo nomes técnicos reconhecíveis de protocolos. | Alguns tipos e APIs de integração utilizam inglês por convenção ou contrato externo. |
| Leituras físicas e lógicas separadas | Associar sintomas à infraestrutura sem inferir que uma relação cadastrada é fato observado. | Exige cadastro consistente, fonte de dados e limites de inferência. |
| Dependências rastreáveis e análise estática | Controlar resolução de pacotes e riscos de dependências nos projetos que adotam os respectivos controles MSBuild/NuGet. | Não garante ausência de vulnerabilidades nem substitui revisão de segurança e testes. |

A [ISO/IEC/IEEE 42010:2022](https://www.iso.org/standard/74393.html) inspira a descrição por perspectivas e responsabilidades; a [ISO/IEC 25010:2023](https://www.iso.org/standard/25010) orienta a avaliação de atributos do produto; a [ISO/IEC/IEEE 12207](https://www.iso.org/standard/90219.html) fornece referência conceitual sobre engenharia de software ao longo do ciclo de vida. A documentação não afirma atendimento formal a todos os requisitos dessas normas.

## 3. Entrada e apresentação

| Arquivo / subsistema | Responsabilidade |
|---|---|
| `App.xaml.cs`, `JanelaDeLogin.xaml.cs` | Inicializar o host Windows e conduzir a entrada autenticada. |
| `JanelaPrincipal.xaml.cs` e `ViewModels/ModeloDeVisaoPrincipal*.cs` | Organizar comandos e estados de monitoramento, inspeção, rede, topologia, roteamento, terminal e ferramentas. A divisão em classes parciais concentra o estado de apresentação sem exigir um único arquivo monolítico. |
| `Controls/` e `Converters/` | Visualização de séries, espectro e topologia, e conversão de valores para apresentação. |
| `Netgatewaysaver.Desktop/RegistroDeProvedoresDaPlataforma.cs` | Selecionar capacidades da plataforma para o host Avalonia. |
| `Netgatewaysaver.Noc/CentralNoc.cs` e `Netgatewaysaver.Noc/Web/` | Hospedar a aplicação operacional e expor a interface web associada aos serviços do NOC. |
| `Netgatewaysaver.Movel/OperacaoPlantao.cs` e `Netgatewaysaver.Sonda/PainelMovel.cs` | Organizar acesso e experiência de plantão nos canais suportados. |
| `JanelaDeCftv.cs`, `JanelaDePerfisCftv.cs`, `VideoVlcLocal.cs` | Consulta de dispositivos/perfis ONVIF, verificação de conectividade e integração com reprodução local compatível. |

**Decisão:** componentes de UI coordenam as ações humanas, mas resultados de protocolo e regras de domínio devem permanecer nos serviços. Os controles de autorização relevantes precisam ser aplicados também na operação/serviço, e não apenas na visibilidade de um botão.

## 4. Aquisição de dados e sensores

### 4.1 Contratos e execução

```mermaid
flowchart LR
    A["Configuração/catálogo"] --> B["Agendamento"]
    B --> C["Coletor por protocolo"]
    C --> D["Amostra e qualidade"]
    D --> E["Avaliação de limite"]
    D --> F["Repositório histórico"]
    E --> G["Estado e eventos"]
    F --> H["Análise e relatórios"]
```

- `Models/CatalogoDeSensores.cs` e `Services/Sensores/CatalogoDeSensores.cs`: representam definições e catálogo. O tipo do sensor e sua unidade tornam avaliação e apresentação reusáveis.
- `Services/Sensores/AgendadorDeSensores.cs`: organiza execuções periódicas e tratamento de falhas. A separação do agendador da aquisição permite políticas de frequência e recuperação independentes do protocolo.
- `Services/Sensores/ServicoDeExecucaoDeSensores.cs`: contém `IColetorDeAmostrasDeSensor` e o serviço que coordena coleta, avaliação e atualização de estado.
- `Services/Sensores/AvaliadorDeLimitesDeSensor.cs`: avalia medidas conforme os limites configurados; o limiar pertence à definição operacional, não ao componente gráfico.
- `Services/Sensores/IRepositorioDeHistoricoDeSensores.cs`: contrato para gravar e consultar histórico, com implementações JSON e PostgreSQL.
- `Netgatewaysaver.Noc/ColetorDeSensores.cs`, `SensoresPadronizados.cs`, `ModelosSnmp.cs`, `PerfisDeFabricante.cs`: conectam catálogo e interpretação de sensores às capacidades/configurações dos ativos.
- `Netgatewaysaver.Noc/FormulaDeSensor.cs`: cálculo de medidas derivadas. O valor resultante deve ser associado à unidade e origem; dependências inválidas não devem ser interpretadas como zero.

**Invariantes importantes:** amostra sem valor e amostra zero não são iguais; taxa derivada necessita duas leituras coerentes; limite exige unidade correspondente; coleta e cálculo não devem introduzir dados simulados como dados operacionais. Adaptadores de simulação têm uso de laboratório/teste e não demonstram interoperabilidade com ativos.

### 4.2 Protocolos e fabricantes

| Componente | Decisão e benefício |
|---|---|
| `Services/Snmp.cs`, `Services/ClienteSnmpV3.cs`, `Services/MonitorSnmp.cs` | Organizar aquisição de objetos SNMP e monitoramento; separar tratamento de mensagens, credenciais e estado. |
| `Netgatewaysaver.Core/Services/Routing/Snmp/` | Usar contrato `ISnmpClient`, credenciais e fábrica para desacoplar o transporte dos coletores de roteamento. |
| `Netgatewaysaver.Core/Services/Routing/Contracts/`, `Bases/`, `Vendors/`, `Models/` | Contratos BGP, OSPF, FIB e MPLS, bases de leitura e modelos específicos/normalizados. A estrutura contempla coletores Cisco, Huawei, Juniper, Nokia e Datacom; a disponibilidade depende das MIBs efetivas. |
| `Services/Descoberta/`, `Services/DescobridorDeHosts.cs`, `Netgatewaysaver.Noc/DescobertaDeRede.cs` | Separar descoberta e identificação de ativos da coleta de métricas de serviços. |
| `Netgatewaysaver.Noc/AgrupadorSnmp.cs`, `IndicesDeMib.cs`, `BibliotecaSnmp.cs` | Trabalhar com agrupamento e indexação de objetos; preservar chaves de tabelas e semântica de MIB. |
| `Netgatewaysaver.Sonda/ColetorDeServicos.cs`, `ColetorDeProtocolos.cs`, `ColetorPadronizado.cs`, `ColetorDeSistema.cs` | Avaliar serviços e recursos por famílias de coletores, sem inserir cada protocolo diretamente no agendador. |
| `ColetorModbus.cs`, `ColetorMqtt.cs`, `ColetorOpcUa.cs` (Sonda) | Integrar telemetria industrial; OPC UA dispõe de componente Python auxiliar em `OpcUa/`. A disponibilidade exige dependências e serviços compatíveis. |
| `ColetorHpe.cs`, `ColetorQnap.cs`, `ColetorSynology.cs`, `ColetorSlaCisco.cs` (Sonda) | Encapsular particularidades de infraestrutura e métricas especializadas de fabricantes. |
| `NuvemAutenticada.cs`, `ColetorCorporativo.cs`, `ServicosAutenticados.cs`, `TransacaoDeEmail.cs` (Sonda) | Monitorar serviços e transações dependentes de autenticação, com configuração e autorização próprias. |

Ver referências de SNMP, IPFIX, DNS, protocolos industriais e IEEE no [manual de arquitetura](ARQUITETURA_E_ENGENHARIA_DE_REDES.md).

### 4.3 Captura, inspeção e fluxos

`Services/GerenciadorDeCaptura.cs` coordena a aquisição. `NormalizadorDeQuadrosCapturados.cs` abstrai formatos de enlace de captura e `DecodificadorDeQuadros.cs` / `DecodificadorDePacotes.cs` interpretam dados de rede. A normalização existe para que a análise interna trabalhe com uma representação consistente; metadados sintéticos de enlace não devem ser confundidos com cabeçalhos originais.

`Services/AgregacaoETrafego.cs` organiza informação de tráfego. No NOC, `ReceptorDeFluxos.cs`, `Fluxos.cs`, `ArquivoDeFluxos.cs`, `SerieDeFluxos.cs` e `FluxosDaCentral.cs` tratam recepção, representação e histórico. Fluxos exportados e captura de pacotes são fontes diferentes: agregação não permite reconstruir automaticamente todo o tráfego original. Referência: [RFC 7011](https://www.rfc-editor.org/info/rfc7011).

## 5. Inventário, dependências e engenharia de backbone

| Arquivos principais (NOC, salvo indicação) | Função e motivação |
|---|---|
| `CadastroNoc.cs`, `DadosNoc.cs`, `InventarioDeRacks.cs`, `InventarioDeChassi.cs`, `InventarioIpam.cs` | Representar ativos e recursos cadastrados. Identidades estáveis evitam depender exclusivamente de nomes ou endereços mutáveis. |
| `TopologiaIntegrada.cs`, `Services/ConstrutorDeTopologia.cs`, `Services/CorrelacionadorDeTopologiaFisica.cs` | Relacionar inventário e evidências observadas mantendo a distinção entre topologia física e lógica. |
| `EngenhariaDeCamadaDois.cs`, `EngenhariaDeVlan.cs`, `TabelasDeRede.cs` | Interpretar STP, LAG, FDB e VLAN. As tabelas preservam índices de portas e vínculos de agregação. |
| `InventarioMpls.cs`, `CorrelacaoBgpMpls.cs` | Consultar segmentos MPLS, túneis, VRFs e prefixos BGP, correlacionando next-hop com inventário e adjacências. Correspondência é candidatura, não evidência de LSP instalado. |
| `Services/CalculadorCaminhoMinimo.cs`, `Services/AnalisadorDeContingencia.cs` | Calcular caminhos e impacto de falhas hipotéticas em grafo de roteamento. Separar algoritmo da UI favorece regras consistentes. |
| `AnaliseDeTransporte.cs`, `AuditoriaDeRedundancia.cs`, `ContingenciaDePrefixo.cs` | Avaliar capacidade e grupos de risco, considerar dependências compartilhadas e caminhos alternativos. |
| `SimuladorDeBackbone.cs` | Simular N-1/N-2 a partir da leitura de prefixo e estados de enlaces, evitando alterações reais. |
| `PainelDeBackbone.cs` | Agregar resumos de consultas BGP/MPLS, cadeias de suporte, grupos SRLG e canais ópticos associados. |
| `LeitorBgpLs.cs` (raiz) | Decodificar mensagens UPDATE BGP-LS offline e diferenciar anúncios/retiradas e atributos. |
| `LeitorNetconfDeEngenharia.cs`, `JanelaDeEngenhariaTe.cs` (raiz) | Consultar modelos YANG de SR-MPLS, PCEP e topologia, com separação entre consulta e alteração. |
| `RegistroDePlanosBackbone.cs`, `TransacaoNetconf.cs`, `JanelaDeMudancasNetconf.cs` | Associar cenário calculado à mudança assistida e executar operações NETCONF autorizadas, sem gerar configuração BGP automaticamente a partir de alarmes. |

### 5.1 Algoritmos, observabilidade e limites

`CorrelacaoBgpMpls.ConsultarAsync` obtém uma `LeituraDePrefixo` que contém rotas, atributos e avisos. O caminho de contingência usa um retrato de estado e exige evidências de vizinhança/next-hop coerentes; o grafo registra custo, capacidade, reserva e suporte. `AnaliseDeTransporte` classifica enlaces, propaga dependências e calcula caminhos candidatos. Caminhos com margem incerta não equivalem a caminhos aprovados. A avaliação é de engenharia externa e não uma implementação do algoritmo completo de decisão do BGP.

`SimuladorDeBackbone.Calcular` aplica falhas ao modelo sem alterar o equipamento. A análise considera os recursos explicitamente enumerados e limites de tamanho do cenário. A abordagem evita que uma consulta aberta cresça sem controle e separa avaliação consultiva da operação de configuração.

`RegistroDeLeiturasBackbone` guarda resumos limitados em memória por equipamento; `PainelDeBackbone.Consultar` lê o retrato cadastral e as evidências, distinguindo leituras recentes, antigas e ausentes. A margem de uma cadeia deriva da menor margem demonstrada dos seus recursos; a ausência de uma medida necessária resulta em capacidade não demonstrada. Associações por circuito não comprovam conectividade física. O painel não força consulta indiscriminada a todos os ativos.

`LeitorBgpLs.Decodificar` trabalha com o formato binário de mensagens BGP UPDATE aceito pelo importador, não PCAP/MRT genérico; não estabelece uma sessão BGP. `LeitorNetconfDeEngenharia.ConsultarAsync` lê modelos YANG suportados pelo agente; não participa de sessões PCEP nem configura SR automaticamente. Isso protege a distinção entre representação de topologia, protocolo de distribuição e controle de encaminhamento.

## 6. Telemetria óptica e correlação de impacto

| Componentes | Responsabilidade |
|---|---|
| `Models/TelemetriaOptica.cs`, `TransporteOptico.cs`, `TopologiaOptica.cs`, `InventarioPON.cs` | Representar grandezas, elementos, relações e inventário óptico. |
| `Services/ProcessadorDeTelemetriaOptica.cs`, `AnalisadorDeSaudeOptica.cs` | Validar lote, atualidade e condição das métricas; não usar grandezas incompatíveis para inferir degradação. |
| `Services/AvaliadorDeAlarmesOpticos.cs` | Avaliar políticas de alarme com estado e condições temporais; histerese reduz comutação repetitiva perto de limites. |
| `Services/ValidadorDeTopologiaOptica.cs`, `ValidarInventarioPon.cs`, `CorrelacionadorDeImpactoOptico.cs`, `AnalisadorDeImpactoFisico.cs` | Verificar relações cadastradas e associar falhas ópticas a recursos dependentes. |
| `Netgatewaysaver.Noc/CanaisOpticos.cs`, `ContingenciaOpticaPreventiva.cs` | Associar canal/circuito e avaliar evidência persistente de degradação, com consulta opcional do impacto hipotético em backbone. |
| `ConectorNmsOptico.cs`, `JanelaDeNmsOptico.cs` | Fronteira de integração e apresentação de recursos ópticos no host Windows. |

A configuração de alarmes por perfil permite acomodar tecnologias, unidades e transceptores diferentes. A análise preventiva exige consistência temporal e associação cadastrada ao recurso de suporte; não declara que um circuito necessariamente falhará nem inicia alteração automática.

## 7. Eventos, notificações e análise histórica

- `Services/Eventos/ReceptorSyslogUdp.cs` e `ReceptorSyslogTcpTls.cs`, `InterpretadorSyslog.cs`: separar transporte do processamento de mensagem e normalização. Referências [RFC 5424](https://www.rfc-editor.org/info/rfc5424) e [RFC 5425](https://www.rfc-editor.org/info/rfc5425).
- `Services/Eventos/ReceptorDeNotificacoesSnmpUdp.cs`, `InterpretadorDatagramaSnmpMultiversao.cs`, `NormalizadorDeNotificacoesSnmp.cs`: tratar notificações recebidas conforme versão/protocolo e convertê-las para modelos de eventos.
- `Services/Eventos/AvaliadorDeRegrasDeEvento.cs`, `ServicoDeIncidentes.cs`, `IntegradorDeIncidentesOpticos.cs` e `PropagadorDeImpactoOptico.cs`: transformar evidências elegíveis em estado de incidente e relacionar o impacto com dependências; manter identidade do evento e do incidente.
- `Services/Notificacoes/RoteadorDeNotificacoes.cs`, `FilaPersistenteDeNotificacoes.cs`, `DespachanteDeNotificacoes.cs`: separar elegibilidade, armazenamento e tentativa de envio, permitindo tolerar indisponibilidade temporária. Deduplicação e retentativas não equivalem a entrega exatamente uma vez.
- `CanalSmtpSeguro.cs`, `CanalWebhookHttps.cs`, `AssinadorHmacDeWebhook.cs` (Notificacoes): transportes e assinatura separados para adequar autenticação e proteção ao destino. HMAC verifica integridade/autenticidade com segredo compartilhado; TLS protege o transporte.
- `Netgatewaysaver.Noc/HistoricoDiario.cs`, `EngenhariaPreditiva.cs`, `PrevisaoSazonal.cs`: tratar série temporal e previsão. Agregação e tendência ajudam dimensionamento, mas extrapolação requer cobertura, janela e verificação de erro.
- `Netgatewaysaver.Noc/RelatoriosConfiguraveis.cs`, `RelatorioPdfConfiguravel.cs` e `Netgatewaysaver.Sonda/AgendaDeRelatorios.cs`, `EnvioDeRelatorios.cs`, `ExportacaoDeRelatorio.cs`, `RelatorioDeSla.cs`, `RelatorioEntrePops.cs`: separar coleta, agregação, formatação e distribuição do relatório operacional.
- `Services/Campo/`, `Services/Integracoes/`, `Services/ExportadorOperacionalCompleto.cs`: organizar ordem de serviço, evidências, adaptadores e exportação. Interfaces de integração descrevem fronteiras; não garantem conexão com todo produto de terceiro.

## 8. Sonda e central distribuída

| Classe/arquivo | Justificativa |
|---|---|
| `Netgatewaysaver.Noc/PlanoDeColeta.cs` | Modelo do plano: configuração de sensores e execução sem depender de estado visual. |
| `Netgatewaysaver.Sonda/Program.cs` | Ponto de entrada e seleção do modo de operação (verificação, local, serviço ou central, conforme configuração). |
| `MotorDeColeta.cs` | Processar medições do plano com controle de concorrência, cancelamento e estados separados para sucesso, falha e ausência de informação. |
| `ServicoDePop.cs`, `CentralContinua.cs` | Coordenar ciclo de vida da sonda e da central. Permitem executar monitoramento independente do cliente gráfico. |
| `FilaDeCiclos.cs` | Manter ciclos pendentes de entrega e confirmação; reduzir perda durante desconexão momentânea. |
| `BancosDaSonda.cs`, `PlanosDistribuidos.cs` | Abstrair acesso a banco, sinalização de nós, revisão de planos e restauração. Revisões ajudam a evitar ambiguidades entre configuração publicada e aplicada. |
| `ApiDeOperacao.cs`, `AdministracaoDeSensor.cs`, `EdicaoDePlano.cs` | Expor operações e validação de escopos/planos. A autoridade de operação deve ser limitada ao perfil autenticado. |
| `GatilhosDePop.cs`, `AgendaEntrePops.cs`, `QualidadeUdp.cs`, `QualidadeRtp.cs`, `QualidadeRtcp.cs` | Relacionar medidas e eventos entre pontos de observação, respeitando as condições de medição. |

Arquivos desta tabela sem prefixo pertencem ao diretório `Netgatewaysaver.Sonda/`. A separação entre coleta local e central auxilia a escala, mas introduz requisitos adicionais: relógios coerentes, comunicação autenticada, filas finitas, consistência do cadastro, tratamento de duplicidade e recuperação de conexão.

## 9. Persistência e configuração

`RepositorioDeConfiguracoes.cs` e `Services/Armazenamento/CaminhosDeDadosDaPlataforma.cs` concentram configuração local e escolha de caminhos compatíveis com cada plataforma. `Services/Sensores/RepositorioJsonDeHistoricoDeSensores.cs` e repositórios JSON de eventos e incidentes oferecem persistência local. Sincronização de acesso a arquivos é distinta de transações entre vários processos; cópias de segurança e política de retenção continuam necessárias.

Em `Netgatewaysaver.PostgreSql/`, os repositórios de cadastro, incidentes, sensores, fluxos e sondas isolam persistência relacional. `Infraestrutura/PostgreSQL/` contém os esquemas e scripts associados a histórico, cadastro, permissões, continuidade, central, planos e relatórios. A separação por repositório reduz acoplamento de SQL às regras de domínio e permite evolução do armazenamento.

O modo PostgreSQL permite consolidação distribuída, enquanto o modo JSON evita uma dependência operacional de banco para funções locais compatíveis. Não se deve usar banco sem provisionar as tabelas e autorizações previstas. Não armazenar credenciais de banco, comunidades ou detalhes de rede de produção em arquivos públicos.

## 10. Segurança, identidades e mudança de configuração

| Componente | Responsabilidade e motivação |
|---|---|
| `Security/AutenticacaoLocal.cs` | Autenticação local com derivação de senha PBKDF2-HMAC-SHA256, salt individual e comparação de tempo fixo. Armazenar verificadores em vez de senhas em claro reduz exposição em caso de acesso ao armazenamento. |
| `Security/ControleDeAcesso.cs`, `Security/SessaoAplicacao.cs` | Representar papéis e permissões, estado da sessão e aprovações vinculadas ao contexto de operação. Na política local, NOC e Administrador de Redes têm permissões amplas; suporte possui perfil restrito e aprovações nas operações aplicáveis. |
| `Netgatewaysaver.Core/Security/ProtecaoSegredosAplicacao.cs`, `Plataformas/*/ProtecaoSegredos*.cs` | Abstrair proteção de segredos por plataforma (DPAPI, Secret Service e Keychain, conforme disponibilidade). Isso evita amarrar a biblioteca comum a uma única API nativa. |
| `Netgatewaysaver.Sonda/IdentidadeLdap.cs`, `IdentidadeFederada.cs`, `IdentidadeSaml.cs`, `IdentidadeCorporativa.cs`, `SamlCriptografia.cs` | Organizar fontes de identidade corporativas e federadas; autenticação externa não elimina controles de autorização locais. |
| `Netgatewaysaver.Sonda/ArquivoDeChaves.cs`, `CofreRemoto.cs` | Gerenciar fronteiras de credenciais e material protegido em operação distribuída. |
| `Services/Eventos/MotorDeSegurancaSnmpV3.cs`, `PerfilDeRecepcaoSnmpV3.cs` | Tratar o contexto de segurança de notificações SNMPv3 separadamente da normalização do evento. |
| `TransacaoNetconf.cs`, `RegistroDePlanosBackbone.cs` (NOC) | Separar plano identificado de uma mudança efetiva; negociação de capacidades, validação da configuração candidata, confirmação e tentativa de reversão conforme condições do dispositivo. |

A mudança assistida deve conter autorização, revisão de configuração, verificação independente e plano de retorno. NETCONF permite operações transacionais conforme as capacidades anunciadas. Uma resposta incerta não comprova sucesso nem rollback: a condição operacional deve ser verificada antes de nova ação. A validação XML/YANG não demonstra que a política desejada é semanticamente segura.

Referências de segurança aplicáveis: [RFC 8018](https://www.rfc-editor.org/info/rfc8018) (PBKDF2), [RFC 3414](https://www.rfc-editor.org/info/rfc3414) (SNMPv3 USM), [RFC 2104](https://www.rfc-editor.org/info/rfc2104) (HMAC), [RFC 6241](https://www.rfc-editor.org/info/rfc6241) (NETCONF), [RFC 8446](https://www.rfc-editor.org/info/rfc8446) (TLS) e [OpenID Connect Core](https://openid.net/specs/openid-connect-core-1_0.html) (federação de identidade). As escolhas de segurança são controles arquiteturais, não uma declaração de invulnerabilidade.

## 11. Bibliotecas e dependências externas

| Biblioteca / tecnologia | Papel |
|---|---|
| CommunityToolkit.Mvvm | Apoio aos modelos de visão e comandos observáveis. |
| Lextm.SharpSnmpLib | Operações e representação de mensagens SNMP. |
| SharpPcap | Captura de pacotes via recursos do sistema. Requer mecanismo nativo compatível, como Npcap/libpcap, conforme o host. |
| SSH.NET | Comunicação SSH, incluindo recursos de gerenciamento associados. |
| Npgsql | Provedor .NET para PostgreSQL. |
| Avalonia e Avalonia.Themes.Fluent | Apresentação desktop multiplataforma. |
| ManagedNativeWifi | Acesso a funcionalidades Wi-Fi do Windows. |
| ASP.NET Core | Hospedagem de serviços e endpoints do NOC/Sonda. |
| .NET MAUI | Estrutura do cliente móvel. |
| Leaflet | Apresentação geográfica web; fontes de mapas e respectivas condições de uso precisam ser respeitadas. |
| System.IO.Ports e APIs de serviços do SO | Acesso serial e hospedagem/integração com o ambiente nativo. |

As versões efetivas e condições de carregamento são determinadas pelos arquivos `.csproj`, arquivos de lock de pacote quando presentes e configuração de cada host; para Python OPC UA, consultar `Netgatewaysaver.Sonda/OpcUa/requirements.txt`. Manter os avisos de licenciamento das dependências distribuídas. Referências de plataforma: [documentação .NET](https://learn.microsoft.com/dotnet/), [WPF](https://learn.microsoft.com/dotnet/desktop/wpf/), [Avalonia](https://docs.avaloniaui.net/), [Npgsql](https://www.npgsql.org/doc/) e [PostgreSQL](https://www.postgresql.org/docs/).

## 12. Uso, extensão e verificação

### Abrir e executar

Com SDK .NET 10 e dependências adequadas, o host WPF é executado em Windows:

```powershell
dotnet run --project .\Netgatewaysaver.csproj
```

Para o host Avalonia:

```powershell
dotnet run --project .\Netgatewaysaver.Desktop\Netgatewaysaver.Desktop.csproj
```

Os recursos próprios de cada SO dependem dos provedores e permissões disponíveis. Para conferir a configuração de uma sonda antes de operá-la, o executável aceita um caminho de plano JSON e a opção `--verificar`:

```powershell
dotnet run --project .\Netgatewaysaver.Sonda\Netgatewaysaver.Sonda.csproj -- .\Infraestrutura\Sondas\local.json --verificar
```

Essa opção verifica o plano de coleta; não confirma conectividade ou compatibilidade com todos os ativos. Os modos distribuídos requerem infraestrutura de banco e configuração própria. Os projetos móveis requerem workloads e ferramentas Android/iOS pertinentes; não fazem parte da solução principal.

### Extensão de funcionalidades

Para implementar um sensor ou integração: definir contrato e unidade, selecionar a fonte autorizada, encapsular diferenças do protocolo/fabricante num coletor, converter a resposta para modelo normalizado, representar falhas explicitamente e configurar intervalo e limites. Para um novo tipo de persistência, implementar o contrato do repositório e manter equivalência de semântica (identidade, unidade, timestamps e condições de erro). Para um novo host, utilizar os contratos de plataforma ao invés de acoplar chamadas nativas ao Core.

### Critérios de aceitação técnica

Os projetos `Tests/Netgatewaysaver.Tests.csproj` e `Tests/Core/Netgatewaysaver.Core.Tests.csproj` contêm rotinas de verificação. A aceitação operacional exige, além disso, ensaios com equipamentos, agentes e versões de firmware reais. Os critérios incluem interpretação correta de MIB/índice, preservação de unidades/instantes, ausência de falsos estados saudáveis, limites de consulta, segurança de credenciais, isolamento de permissões, recuperação de armazenamento e coerência de simulações. Alterações de rede exigem homologação separada e procedimento de retorno.

**Documentação complementar:** [Arquitetura e engenharia de redes](ARQUITETURA_E_ENGENHARIA_DE_REDES.md), [Guia de uso](GUIA_DE_USO.md) e [Configuração e segurança](CONFIGURACAO_E_SEGURANCA.md).
