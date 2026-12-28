# Preview 41 · Sondas, disponibilidade e impacto de rede

## Primeira abertura no Windows

Extraia o ZIP inteiro em uma pasta de trabalho do usuário, por exemplo em Documentos. O pacote contém o código-fonte. Use o SDK .NET 10, o Docker Desktop em execução e o PowerShell na pasta que contém o arquivo Netgatewaysaver.slnx. Feche a versão anterior. Preserve uma cópia do banco e dos arquivos locais antes de atualizar.

| Situação | Comando |
|---|---|
| Cadastro já no PostgreSQL ou instalação vazia | `./iniciar-postgresql.ps1 -ComSonda` |
| Primeira cópia de inventário e mapa em JSON para banco vazio | `./iniciar-postgresql.ps1 -Importar -ComSonda` |
| Incluir monitoramento de serviços do Windows | `./iniciar-postgresql.ps1 -PlanoSonda ./Infraestrutura/Sondas/windows.json` |
| Abrir apenas o aplicativo com PostgreSQL | `./iniciar-postgresql.ps1` |
| Preparar o banco sem abrir a interface | `./iniciar-postgresql.ps1 -SomentePreparar` |

O iniciador compila o programa e, com `-ComSonda`, abre uma segunda janela para a coleta. O modelo local usa PostgreSQL na porta 5432 do próprio computador. Na primeira execução, guarde a senha de administração que o Docker solicitar. A conta da aplicação é separada. A migração 008 cria a tabela de ciclos e as funções de acesso. A opção de importação verifica o backup antes de copiar o cadastro. O histórico anterior dos arquivos locais continua nos próprios arquivos.

Entre como NOC ou Administrador de Redes. Abra o mapa e selecione **Sondas e SLA**. A primeira medição de taxa de interface precisa de um segundo ciclo para mostrar Mbps. Fechar a janela do aplicativo mantém a sonda em execução. Para encerrá-la, use Ctrl+C no console dela. Evite abrir várias cópias da mesma sonda local, pois uma reserva continuará esperando para assumir quando a outra parar.

## Configurar pelo painel

1. Em **Sondas e SLA → Plano de coleta**, abra um JSON existente ou comece pelo modelo local.
2. Mantenha o POP `local` para o iniciador integrado. O nome do nó identifica o processo ativo. Ajuste o intervalo e a quantidade de coletas simultâneas.
3. Marque a descoberta local para acrescentar CPU, memória, tempo ligado, discos fixos e interfaces ativas compatíveis. O botão **Incluir IPs do inventário** copia endereços para a lista de ping e DNS. Revise os endereços. A descoberta usa somente os recursos locais e os destinos cadastrados.
4. Use **＋ Sensor**, escolha o tipo, informe o alvo e aplique os limites. Um sensor pode depender de outro que aparece antes no plano. Se o primeiro estiver fora de operação, seus dependentes ficam suspensos com indicação da causa original.
5. Selecione **Validar e baixar JSON**. O NOC valida a estrutura sem coletar nem instalar o plano. O arquivo fica na pasta de downloads. Aplique-o encerrando a coleta anterior e iniciando a nova com o caminho do arquivo.

```powershell
.\iniciar-sonda.ps1 -Plano "$HOME\Downloads\plano-local.json"
```

Se também vai iniciar o aplicativo, use `-PlanoSonda` no iniciador do PostgreSQL. O nome de uma variável de ambiente é suficiente para referenciar uma credencial. Mantenha senhas, chaves e tokens fora do plano, inclusive das URLs. A configuração do plano é independente dos sensores cadastrados na aba Sensores do desktop.

Para filtrar uma falha, escolha o POP, a situação e o nome ou tipo do sensor. A disponibilidade aparece ao selecionar um POP. O botão **Exportar CSV** salva as linhas exibidas com o filtro aplicado. O **Modo TV** amplia o painel. Use Esc para voltar.

## Tipos de medição da sonda

| Tipo | O que mede |
|---|---|
| `uptime`, `cpu`, `memoria`, `disco` | Tempo ligado em segundos e percentuais de uso. O disco recebe a raiz de um volume fixo. |
| `interface.rx`, `interface.tx` | Mbps calculados pela diferença de contadores. Informe o ID de rede do sistema. |
| `processo`, `servico.windows` | Total de processos pelo nome sem extensão e estado de serviço pelo nome interno. |
| `hyperv`, `vmware` | Estado ligado da VM. A primeira opção usa CIM local no host Hyper-V. A segunda usa a API de energia do vCenter, o ID vm-123 e uma sessão válida indicada por variável de ambiente. A renovação da sessão é externa. |
| `ping`, `perda`, `jitter` | Latência ICMP, perda em cinco tentativas e variação média entre tempos de resposta consecutivos. O sistema precisa permitir ICMP. |
| `tcp`, `dns`, `https` | Tempo de conexão, resolução no resolvedor local e resposta a HEAD com sucesso sem redirecionamento. |
| `certificado` | Dias até o vencimento do certificado de um serviço TLS com validação de identidade. |
| `sip` | Tempo de resposta a OPTIONS por UDP. Requer 200 e o Call-ID correspondente. Não mede voz RTP ou MOS. |
| `postgresql` | Tempo de conexão e execução de SELECT 1. No modelo local, o iniciador fornece NGS_CRED_BANCO. |
| `nuvem.json` | Valor numérico de um GET HTTPS. Use o campo por pontos, como metrics.usage, e uma variável de token Bearer quando necessário. |
| `snmp.v3` | Um OID numérico por medição. Para segredo NGS_CRED_ROTEADOR, defina as variáveis com os sufixos _USUARIO, _AUTH e _PRIV. Contadores brutos não representam Mbps. |

O modelo pop-remoto.json usa exemplos de documentação. Substitua os destinos por ativos autorizados antes de usar. O fator multiplica a leitura antes dos limites. O plano aceita 1 a 256 medições após a descoberta, intervalos de 15 a 3.600 segundos e paralelismo de 1 a 16. A estimativa máxima por plano é de 390 mil leituras diárias. Cada medição tem prazo de 8 segundos dentro do orçamento do ciclo. Use outro ID quando mudar a natureza da medição.

## Operação contínua

| Opção do iniciar-sonda.ps1 | Comportamento |
|---|---|
| `-Verificar` | Confere o plano, incluindo a descoberta no computador da sonda. |
| `-Local` | Coleta uma vez e imprime JSON, sem publicar no banco. Um sensor SQL ainda precisa de sua credencial. |
| `-UmaVez` | Publica um ciclo e gera os arquivos de SLA. Falha se outro nó já estiver ativo. |
| Sem opção de modo | Executa continuamente. |
| `-SemCompilar` | Reutiliza os binários da versão já compilada em Release. |

Para iniciar no logon da conta do Windows, execute **uma vez** `./instalar-sonda.ps1` com o Docker configurado para iniciar. O script registra uma tarefa sem elevação e sem senha na linha de comando. Requer permissão para agendar tarefas e o cofre local da mesma conta ou credenciais disponíveis para o processo. Para desativar, use o Agendador de Tarefas e localize Netgatewaysaver-Sonda seguido do SID. Essa opção depende da sessão do usuário. Ao usar a tarefa, abra o aplicativo sem -ComSonda.

Para Linux, publique o projeto com `dotnet publish Netgatewaysaver.Sonda -c Release -o ./publicacao`. O modelo Infraestrutura/Sondas/netgatewaysaver.service usa o runtime ASP.NET Core 10, a pasta /opt/netgatewaysaver, o usuário de serviço netgatewaysaver e os arquivos /etc/netgatewaysaver/plano.json e /etc/netgatewaysaver/sonda.env. Restrinja o acesso às credenciais. O modelo não instala nem inicia serviços sozinho.

## Sonda remota e nó reserva

O Docker local continua limitado ao computador. Para uma instalação distribuída, use PostgreSQL administrado em uma rede de gestão ou VPN, com certificado válido, regras de origem e contas individuais por POP. Aplique os scripts 003 a 008 em ordem, com a conta administrativa. Para o POP leste, use uma conta de coleta e, se necessário, uma conta separada de leitura.

```sql
CREATE ROLE ngs_pop_leste LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
GRANT ngs_coletor TO ngs_pop_leste;
CREATE ROLE ngs_leitor_leste LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
GRANT ngs_painel TO ngs_leitor_leste;
```

Configure a autenticação de cada conta no servidor. No psql, use o comando interativo `\password ngs_pop_leste` e o equivalente para o leitor. Injete a conexão de cada processo em NGS_SONDA_BANCO. Exemplo de parâmetros sem senha para o coletor.

```text
Host=pg.interno.example;Port=5432;Database=netgatewaysaver;Username=ngs_pop_leste;SSL Mode=VerifyFull;Root Certificate=/etc/netgatewaysaver/ca.crt
```

A conta ngs_app atende o POP reservado local. As contas ngs_pop_<pop> só podem consultar e publicar o próprio POP. A conta ngs_leitor_<pop> recebe apenas leitura do seu POP. Acesso remoto requer o banco já configurado, autenticação e confiança no certificado, além do host e da porta.

Para redundância, execute duas cópias com o mesmo POP, planos equivalentes e nomes de nó diferentes. Uma trava de sessão no PostgreSQL coordena a aquisição. A reserva tenta assumir a cada 5 segundos após a liberação. A detecção de uma conexão interrompida pode demorar mais. Use conexão de sessão direta. Os nós precisam alcançar os mesmos equipamentos. Leitura de CPU local reflete o computador que assumiu. As filas de notificação e os PDFs pertencem a cada nó.

O painel indica perda de contato depois de três intervalos sem ciclo recente. Com a central aberta, o acompanhamento a cada 15 segundos abre um incidente por POP já observado e resolve o incidente ao retomar a coleta, inclusive pela reserva. Uma falha na consulta ao banco aparece como erro de acompanhamento. Enquanto o PostgreSQL estiver indisponível a coleta coordenada pode ter lacunas. Não há cluster do banco, sincronização de filas entre nós ou reenvio integral de amostras desconectadas.

## Impacto e rotas

1. Conecte os pontos na Topologia e cadastre como **Cliente** cada extremidade de assinante que deseja contar.
2. Em **Impacto e rotas**, configure os trechos do mesmo domínio com um nome de rede comum. Informe custo, capacidade, reserva e sentido. Cadastre um grupo de risco igual para fibras no mesmo duto ou estrutura.
3. Se houver leitura confiável de potência ou outro indicador crítico, vincule um sensor da extremidade. O cenário considera falha a leitura crítica recente ou a interface A sem link. A causa física precisa ser confirmada em campo.
4. Para medir a folga, use o ifIndex da ponta A ou um POP com uma medição atual em Mbps. No ifIndex, o cálculo usa a maior taxa entre entrada e saída. Com sonda, escolha a direção que representa o tráfego analisado.
5. Escolha os extremos e a demanda adicional. Para simular uma ruptura, retire um trecho no seletor de cenário. O painel compara a referência sem exclusões com o caminho restante e mostra os pontos e clientes que perderiam alcance. O CSV registra o cenário.

O custo é a soma dos pesos. A folga é o menor valor de capacidade menos reserva e uso no caminho. A recomendação exige folga positiva medida suficiente em cada trecho. Leituras desconhecidas não sustentam uma recomendação. A rota disjunta evita os enlaces e grupos de risco cadastrados do caminho restante. Confira a folga antes de escolhê-la. A análise não prova o trajeto real de pacotes, a convergência BGP/MPLS ou o rompimento de uma fibra. Nenhum comando é enviado aos roteadores.

## Disponibilidade, previsão e arquivos

Os ciclos permanecem no PostgreSQL por 31 dias com limpeza periódica. A visão por POP oferece janelas de 1, 6 e 24 horas. Uma leitura vale até a próxima ou até completar um intervalo. A disponibilidade mede tempo OK dividido pelo tempo em OK ou crítico. A cobertura compara esse tempo medido com a janela inteira. Ausência de dados e bloqueio por dependência ficam fora da disponibilidade. Uma taxa de 100% com cobertura baixa exige cautela.

A estimativa até o máximo usa tendência linear positiva de pelo menos 12 pontos, uma hora, 60% de cobertura, R² de 0,65 e leitura recente. O horizonte máximo é de 30 dias. O cálculo depende dos dados e pode ficar em branco.

A sonda ativa gera PDF e JSON do dia UTC anterior na primeira publicação do dia. Os arquivos ficam em `%LOCALAPPDATA%\Netgatewaysaver\Sondas\<pop>` ou no diretório NGS_SONDA_DADOS seguido do POP. A limpeza do banco não apaga esses arquivos. O primeiro relatório pode indicar ausência de amostras.

## Eventos e integrações opcionais

- **Telegram** usa NGS_TELEGRAM_TOKEN e NGS_TELEGRAM_CHAT. **Webhook HTTPS** usa NGS_WEBHOOK_URL e NGS_WEBHOOK_CHAVE, em Base64 com pelo menos 32 bytes aleatórios. Cada canal tem fila local. Configure apenas destinos autorizados. A execução contínua da sonda notifica mudanças e ignora os alarmes dependentes.
- **Syslog UDP** usa NGS_SYSLOG_BIND e NGS_SYSLOG_SOURCES. **Trap SNMP v1/v2c** usa NGS_TRAP_BIND, NGS_TRAP_SOURCES e NGS_TRAP_COMUNIDADE. A central recebe eventos com IP e porta explícitos, a partir de 1024, e lista de IPs de origem separados por vírgulas. Use uma rede de gestão isolada. A filtragem por IP não autentica os datagramas. Syslog de aviso ou mais grave e traps processados podem gerar incidentes.
- A API de leitura da central mantém a sessão autenticada. Consulte `GET /api/v1/sondas`, `GET /api/v1/sondas/sla?pop=local&horas=24` e `GET /api/v1/impacto?rede=ISP&origem=GUID&destino=GUID&demanda=30`. O parâmetro facultativo `falha` recebe o GUID do enlace. Os ajustes passam pelas rotas internas do NOC com sessão e origem verificadas.

## Consulta pelo celular

O mapa principal continua em loopback. O painel de plantão é outro processo, opcional, com uma tela HTTPS de leitura do POP indicado pelo plano. Use rede privada controlada, preferencialmente a VPN de gestão. Não abra portas na internet. Configure as variáveis abaixo em um processo separado.

| Variável | Valor |
|---|---|
| NGS_PAINEL_BIND | IP privado específico do servidor e porta, por exemplo 10.42.0.5:8443 |
| NGS_PAINEL_SOURCES | IPs privados autorizados, separados por vírgula |
| NGS_PAINEL_PFX e NGS_PAINEL_SENHA | Caminho do certificado com chave privada e senha. O celular precisa confiar no emissor e no nome do servidor. |
| NGS_PAINEL_TOKEN | 32 bytes aleatórios em 64 caracteres hexadecimais, gerados em um gerenciador de segredos |
| NGS_SONDA_BANCO | Conexão da conta ngs_leitor_<pop> correspondente ao plano |

Execute `./iniciar-sonda.ps1 -Painel -Plano ./Infraestrutura/Sondas/pop-remoto.json` após adequar o arquivo. Abra o endereço HTTPS correspondente ao certificado pelo celular e digite a chave. Ela vai no cabeçalho de autorização e permanece na memória da página até a saída. O painel exibe as últimas medições, o SLA e a cobertura de uma hora. Atualiza a cada 15 segundos e permite filtrar pendências. A chave é compartilhada por instância. Para revogá-la, troque o valor e reinicie o painel.

## Escopo que permanece aberto

Esta versão amplia o monitoramento e a operação ISP. Ainda faltam cobertura completa dos sensores e integrações do PRTG, aplicações móveis nativas com push, cluster completo do servidor e do banco, coleta remota com armazenamento durante desconexões, descoberta ampla com modelos por fabricante, autenticação federada no painel móvel, relatórios personalizados com envio programado e validação de equipamentos e redes de produção. As integrações VMware, Hyper-V, voz e nuvem cobrem os casos descritos na tabela.
