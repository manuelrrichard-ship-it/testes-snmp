# Netgatewaysaver 4.1.0-preview.72

- [Novidades e configuração da Preview 72](PREVIEW72.md)
- [Novidades e configuração da Preview 71](PREVIEW71.md)
- [Novidades e configuração da Preview 70](PREVIEW70.md)
- [Novidades e configuração da Preview 69](PREVIEW69.md)
- [Novidades e configuração da Preview 68](PREVIEW68.md)
- [Novidades e configuração da Preview 67](PREVIEW67.md)
- [Novidades e configuração da Preview 66](PREVIEW66.md)
- [Novidades e configuração da Preview 65](PREVIEW65.md)
- [Novidades e configuração da Preview 64](PREVIEW64.md)
- [Novidades e configuração da Preview 63](PREVIEW63.md)
- [Novidades e configuração da Preview 62](PREVIEW62.md)
- [Novidades e configuração da Preview 61](PREVIEW61.md)
- [Novidades e configuração da Preview 60](PREVIEW60.md)
- [Novidades e configuração da Preview 59](PREVIEW59.md)
- [Novidades e configuração da Preview 58](PREVIEW58.md)
- [Novidades e configuração da Preview 57](PREVIEW57.md)
- [Novidades e configuração da Preview 56](PREVIEW56.md)
- [Novidades e configuração da Preview 55](PREVIEW55.md)
- [Novidades e configuração da Preview 54](PREVIEW54.md)
- [Novidades e configuração da Preview 53](PREVIEW53.md)
- [Novidades e configuração da Preview 52](PREVIEW52.md)
- [Novidades e configuração da Preview 51](PREVIEW51.md)
- [Novidades e configuração da Preview 50](PREVIEW50.md)
- [Novidades e configuração da Preview 49](PREVIEW49.md)
- [Novidades e configuração da Preview 48](PREVIEW48.md)
- [Novidades e configuração da Preview 47](PREVIEW47.md)
- [Novidades e configuração da Preview 46](PREVIEW46.md)
- [Novidades e configuração da Preview 45](PREVIEW45.md)
- [Novidades e configuração da Preview 44](PREVIEW44.md)
Veja também o [inventário de sensores e limites desta versão](COBERTURA72.md).

Veja o [guia de operação da Preview 43](PREVIEW43.md) para executar a central sem o cliente aberto.

Veja [as novidades e instruções para Windows](PREVIEW42.md) antes de atualizar.

## Preview 41 no Windows

Com o Docker Desktop em execução e o SDK .NET 10 instalado, abra o PowerShell nesta pasta. Para iniciar o aplicativo e a sonda com PostgreSQL, use o comando abaixo.

```powershell
.\iniciar-postgresql.ps1 -ComSonda
```

Se o cadastro ainda está em JSON e o banco está vazio, acrescente `-Importar` na primeira execução. Se já existe uma sonda ativa para este POP, abra o aplicativo sem `-ComSonda`.

No mapa, entre em **Sondas e SLA → Plano de coleta** para configurar as medições. Em **Impacto e rotas**, vincule os enlaces e simule a perda de uma fibra. Consulte o [guia da Preview 41](Documentacao/ETAPA_41_SONDAS_ISP.md) e a [validação](Documentacao/VALIDACAO_PREVIEW41.md).

## Novidade da Preview 40

A aba **Fluxos** mostra o histórico geral de 1, 6 e 24 horas, o volume por protocolo e as conversas recentes. O receptor UDP é opcional. Consulte o [guia de ativação e API de fluxos](Documentacao/ETAPA_40_FLUXOS_NOC.md) e a [validação da versão](Documentacao/VALIDACAO_PREVIEW40.md).

## Início rápido no Windows com PostgreSQL

Abra o Docker Desktop e o PowerShell na pasta da solução. Use a mesma conta do Windows que cadastrou os equipamentos. Feche as versões anteriores.

| Situação | Comando |
|---|---|
| Tenho cadastro em JSON e quero importá-lo pela primeira vez | `.\iniciar-postgresql.ps1 -Importar` |
| Banco novo sem cadastro local ou importação já feita | `.\iniciar-postgresql.ps1` |
| Quero usar Avalonia com o banco | `.\iniciar-postgresql.ps1 -Avalonia` |

O script prepara o PostgreSQL 17 local, aplica o esquema e usa uma conta de aplicação. Com `-Importar`, cria backup antes de abrir o programa. Entre como NOC ou Administrador de Redes para concluir a importação. Confira a origem dos dados no rodapé do mapa. Os arquivos originais ficam preservados. A importação inclui o inventário, os pontos, os enlaces e as configurações dos sensores. Incidentes e séries históricas dos arquivos locais ficam fora dessa cópia.

Consulte o [guia de banco e API](Documentacao/ETAPA_39_CADASTRO_API.md) da etapa anterior.

## Início com arquivos locais no Windows

1. Extraia a pasta inteira em um diretório novo. Preserve a versão anterior e faça uma cópia dos dados existentes antes de experimentar a prévia. As duas versões usam o mesmo inventário e cofre do usuário do sistema.
2. Instale o SDK .NET 10.0.405 ou uma atualização compatível com global.json. Feche outra instância do Netgatewaysaver. Execute **iniciar-windows.cmd** na raiz. A restauração precisa de acesso ao NuGet se os pacotes ainda não estiverem em cache. O script gera **compilacao-preview41.txt** na pasta do projeto durante a compilação.
3. No Visual Studio, a alternativa é abrir **Netgatewaysaver.slnx**, definir **Netgatewaysaver** como projeto de inicialização e executar com F5.
4. Entre com perfil **NOC** ou **Administrador de Redes**. No primeiro uso, crie o administrador. Em **Inventário**, adicione apenas equipamentos sob sua gestão. Prefira SNMPv3 authPriv de leitura, SHA-256 e AES-128. Use credenciais diferentes para autenticação e privacidade.
5. Clique em **Mapa e sensores → Abrir mapa e sensores**. A janela abre no navegador padrão desta máquina. Mantenha o aplicativo aberto. O painel atualiza a cada cinco segundos e os dispositivos respeitam o intervalo das respectivas coletas.

A entrega contém o código-fonte completo e os arquivos de dependências travadas. As pastas geradas pela compilação, arquivos da IDE, um pacote anterior, o relatório de erros antigo e o gerador PowerShell de coletores antigos ficaram fora. Os manuais anteriores em Documentacao registram a evolução do projeto. Para esta prévia use este guia.

## Outras plataformas

O aplicativo Avalonia usa o mesmo painel, com login e cadastro de equipamento por endereço, inclusive em modo de inventário sem SNMP. O formulário novo oferece SNMPv3 na porta 161. O WPF conserva as demais opções originais de edição do inventário.

~~~sh
dotnet restore Netgatewaysaver.slnx --locked-mode -m:1
dotnet build Netgatewaysaver.slnx -c Release --no-restore -m:1
dotnet run --project Netgatewaysaver.Desktop/Netgatewaysaver.Desktop.csproj -c Release --no-build
~~~

O painel depende de Microsoft.AspNetCore.App 10, incluído no SDK. A interface WPF também usa o Desktop Runtime do Windows. O cofre da plataforma precisa estar acessível. No Linux, verifique o Secret Service, o chaveiro desbloqueado e o comando secret-tool. No macOS, conceda as permissões necessárias ao Keychain. ICMP também depende dos recursos e permissões do sistema operacional.

## Do equipamento ao mapa

- Selecione uma OLT cadastrada e use **Editar ponto**. Informe POP, latitude e longitude WGS 84 em graus decimais. Sem coordenadas o ativo continua na topologia lógica. A contagem de portas ocupadas no cadastro é manual. A tabela de interfaces mostra as respostas do agente.
- **Ativar ruas** pede confirmação antes de requisitar as imagens do OpenStreetMap. O provedor recebe o IP da conexão e a área visualizada. Os metadados dos ativos são desenhados localmente. A atribuição aparece no mapa. Sem internet é possível usar o fundo local e a topologia.
- Para marcar a posição com o mouse, selecione o ativo, clique em **Posicionar** e depois no mapa. Confira as coordenadas e salve.
- Use **+ Ponto** para adicionar infraestrutura passiva, como CTO ou splitter. Para obter telemetria própria de uma OLT, firewall, switch, roteador ou DWDM, cadastre o equipamento no inventário do aplicativo.
- **+ Enlace** associa duas portas e um circuito. O filtro permite separar GPON, DWDM, VLAN, MPLS, BGP, OSPF ou camadas L1 a L3. As linhas cadastradas são segmentos retos entre pontos. O percurso físico do cabo depende de levantamento de campo. Ligações tracejadas dependem de vizinhos LLDP ou CDP correlacionados com um único nome ou IP do inventário. Confirme a identidade quando houver nomes repetidos.
- A classificação de firewall e as ligações manuais vêm do cadastro. Não há inferência de políticas, NAT, sessões ou ACLs do firewall.

## Potências e sensores

Em **+ Sensor**, escolha a fonte de coleta, a métrica, um rótulo que identifique slot, porta ou canal e, para SNMP, o ponto medido. A fonte pode ser uma OLT e o ponto medido uma ONU. Uma caixa passiva não transmite SNMP. Só atribua a leitura ao ponto onde a potência realmente foi medida.

Para RX, TX, potência da ONU, OSNR, BER, estado PON, CPU, memória, disco, temperatura, fonte, ventilador ou outra instância numérica, consulte a MIB do fabricante compatível com o firmware. Informe o OID numérico com o índice completo, o fator e o eventual valor bruto inválido. Uma leitura bruta de −2675 multiplicada por 0,01 produz −26,75 dBm **se a MIB definir centésimos de dBm**. Esse exemplo pertence ao teste automatizado. Não use essa escala em sensores que retornem outra unidade ou potência em watts. A conversão configurável é linear. Não há perfis universais por fabricante.

Os limites opcionais são aplicados após a conversão. Informe os valores em ordem crescente. Por exemplo, se a documentação do seu módulo estabelecer um limite de aviso baixo, use esse valor no campo **Aviso abaixo de**. Os campos críticos têm prioridade. Para alterar o intervalo ou os limiares, use **Sensores → Limites**. Se trocar o OID, crie outro sensor para manter séries distintas.

| Tipo | O que é medido |
| --- | --- |
| Ping | Tempo de ida e volta ICMP em milissegundos |
| Porta TCP | Tempo de estabelecimento da conexão na porta configurada |
| DNS | Tempo de resolução do nome do inventário pelo sistema, inclusive cache local |
| HTTP e HTTPS | Tempo até os cabeçalhos de uma requisição HEAD na raiz do host. Respostas 2xx e 3xx são aceitas, sem seguir redirecionamentos |
| SNMP | Valor numérico da instância configurada. Ausência, erro, sentinela ou tipo incompatível deixam a leitura indisponível |

O motor limita a 12 coletas simultâneas de sensores configurados. Os intervalos variam entre 5 segundos e 24 horas. Falhas acionam novas tentativas com espera progressiva. Três falhas consecutivas geram alarme de ausência de dados. Uma leitura saudável limpa os alarmes de sensor. Leituras simuladas, antigas e de qualidade inválida são rejeitadas. A série exibe até 360 leituras válidas recentes, dentro de 30 dias de calendário UTC. A primeira leitura de um contador de interface estabelece a referência para a taxa seguinte. Uma taxa ausente aparece como traço.

## Tabelas e fluxos

Em **Roteamento e L2**, selecione um ativo IPv4 com SNMP habilitado e clique em **Consultar SNMP**. As tabelas são uma fotografia datada. Use o seletor e o filtro para consultar os peers, prefixos BGP, next hop, MED, LOCAL_PREF, AS path, melhor rota, OIDs, estados OSPF, rotas IPv4, PVID, endereços MAC e segmentos MPLS. O custo OSPF exige adjacência Full e associação inequívoca com a interface. A PVID identifica a VLAN de entrada da porta. A composição completa de trunks, VRFs, BGP multiprotocolo, LSPs ponta a ponta e tabelas proprietárias exige outras MIBs e validação no equipamento. As consultas têm limites de volume, prazo e concorrência. Uma tabela vazia pode indicar ausência de suporte ou de permissão.

Os fluxos são opcionais. Configure no processo do aplicativo **NGS_FLOW_BIND** com um IP local específico e porta UDP a partir de 1024, e **NGS_FLOW_SOURCES** com os IPs permitidos separados por vírgulas. Configure os exportadores para esse mesmo destino. Restrinja a porta no firewall à rede de gerência. A filtragem por origem não autentica o remetente UDP.

| Formato | Recorte implementado |
| --- | --- |
| NetFlow v5 | Registros IPv4 |
| NetFlow v9 e IPFIX | Templates fixos, endereços IPv4 ou IPv6, protocolo e octetos delta. Aguarde o template do exportador. Campos variáveis e templates de opções ficam fora deste recorte |
| sFlow v5 | Amostras de fluxo normais e expandidas com registros de IP amostrado ou cabeçalhos IPv4 ou IPv6, inclusive Ethernet com VLAN |

O histórico conserva até 1.440 minutos com volumes agregados, sem os IPs e portas das conversas. O painel exibe até 100 conversas ordenadas por bytes observados nos últimos 5 minutos. A fila em memória guarda até 10 mil registros. Não extrapola amostras nem calcula faturamento. Os templates são separados por origem, porta, versão e domínio de observação. Expiram após 20 minutos. O receptor é limitado a 1.000 datagramas permitidos por segundo.

## Segurança e operação

A central usa IPv4 de loopback, porta efêmera, verificação do host e origem das gravações. O código de abertura expira em 60 segundos e vale para uma única troca. A autorização fica na sessão da aba e depende da sessão autenticada no aplicativo. Feche a aba e encerre a sessão ao deixar a estação. O navegador recebe os dados operacionais necessários ao painel. Proteja a conta do sistema e os arquivos locais.

O serviço de sensores inicia ao abrir o aplicativo com o perfil autorizado. Não é um serviço independente do sistema. No modo de arquivos locais, as medições válidas ficam em JSONL por sensor e dia. Cadastro, enlaces, coordenadas, incidentes e fila ficam no diretório local de dados do usuário, em Netgatewaysaver/Dados. Esses arquivos contêm informações operacionais sensíveis e não têm criptografia própria. Restrinja as permissões e utilize criptografia de volume. As credenciais SNMP persistidas usam o provedor de segredos da plataforma.

Os incidentes de sensor são correlacionados por identificador e resolvidos com a recuperação. Para habilitar entregas de transição por SMTP STARTTLS, configure antes de abrir o aplicativo as variáveis **NGS_SMTP_HOST**, **NGS_SMTP_PORT** (padrão 587), **NGS_SMTP_FROM**, **NGS_SMTP_TO** (separados por vírgulas), **NGS_SMTP_USER** e **NGS_SMTP_PASSWORD**. Injete a senha por um gerenciador de segredos no processo, sem gravá-la no projeto. A conta deve permitir AUTH PLAIN após STARTTLS. Com SMTP desativado os alarmes e incidentes são locais. Teste as entregas em uma conta de laboratório. O dispatcher mantém uma fila com tentativas e retenção local.

## Conferência

~~~sh
dotnet run --project Tests/Core/Netgatewaysaver.Core.Tests.csproj -c Release --no-build
dotnet run --project Tests/Netgatewaysaver.Tests.csproj -c Release --no-build
~~~

A primeira suíte inclui um agente SNMP local de teste, casos de OSPF e BGP, escala óptica, amostras ausentes e simuladas, fluxos, MPLS, validação de coordenadas, HTTP, TCP, DNS e recuperação dos incidentes. O adaptador multifabricante simulado foi isolado no projeto de testes. A simulação de contingência WPF permanece como recurso analítico identificado.

A homologação de campo continua pendente. Compare cada métrica com a CLI ou NMS do equipamento, teste a queda e recuperação de uma porta de laboratório e confira a persistência após reiniciar. Registre modelo, firmware, MIB, unidade, índice, valores inválidos e os limites do fabricante. Esta versão não cobre todas as funcionalidades do PRTG.

## Referências técnicas

- [BGP4-MIB, RFC 4273](https://www.rfc-editor.org/rfc/rfc4273) e [OSPFv2-MIB, RFC 4750](https://www.rfc-editor.org/rfc/rfc4750)
- [IP-FORWARD-MIB, RFC 4292](https://www.rfc-editor.org/rfc/rfc4292), [Q-BRIDGE-MIB, RFC 4363](https://www.rfc-editor.org/rfc/rfc4363) e [MPLS-LSR-STD-MIB, RFC 3813](https://www.rfc-editor.org/rfc/rfc3813)
- [NetFlow v9, RFC 3954](https://www.rfc-editor.org/rfc/rfc3954), [IPFIX, RFC 7011](https://www.rfc-editor.org/rfc/rfc7011) e [sFlow v5](https://sflow.org/sflow_version_5.txt)
- [Política de mapas do OpenStreetMap](https://operations.osmfoundation.org/policies/tiles/) e [atribuição](https://www.openstreetmap.org/copyright). Leaflet 1.9.4 acompanha o código com licença BSD no diretório Web. Para operação intensiva contrate ou hospede um provedor compatível e ajuste a configuração de imagens.

A pasta **Documentacao/Laboratorio** contém os resultados dos testes e duas capturas feitas com inventário de laboratório. Esses ativos não são pré-carregados no aplicativo.
