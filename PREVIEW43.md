# Central contínua e monitoramento

Esta versão de código-fonte parte da Preview 42 e usa o SDK .NET 10. Faça backup do cadastro e do banco antes de atualizar. Não misture bin e obj de outras versões. Os exemplos pressupõem o PowerShell na pasta extraída e PostgreSQL preparado pelo inicializador local.

## Windows

Para criar o cadastro, abra o aplicativo uma vez com o comando abaixo. Use -Importar somente se for a primeira migração de arquivos locais para uma base vazia. Feche o aplicativo antes de iniciar a central.

```powershell
.\iniciar-postgresql.ps1
```

Para rodar em primeiro plano use dois terminais. No primeiro inicie a central e no segundo abra o cliente.

```powershell
.\iniciar-sonda.ps1 -Plano .\Infraestrutura\Sondas\central.json
```

```powershell
.\iniciar-postgresql.ps1 -CentralExterna
```

Para instalar como serviço, encerre a sonda de console, publique a sonda no Windows e execute o instalador como administrador. Se houver instalação anterior, preserve a pasta de dados e siga PREVIEW42.md para removê-la antes da atualização.

```powershell
dotnet publish .\Netgatewaysaver.Sonda\Netgatewaysaver.Sonda.csproj -c Release
.\instalar-servico-windows.ps1 -Plano .\Infraestrutura\Sondas\central.json
```

O serviço usa a conta ngs_app e o POP local. O usuário do serviço não lê o cofre individual do aplicativo. Em credenciaisSnmp, mapeie cada endereço cadastrado a um nome de variável como NGS_CRED_CORE. Para SNMPv3 defina as variáveis com sufixos _USUARIO, _AUTH e _PRIV antes da instalação. Para v1/v2c a variável base guarda a comunidade. O instalador usa DPAPI e permissões restritas. Sem mapeamento a central ignora os sensores SNMP desse alvo. A interface segue usando as próprias credenciais para consultas manuais.

Em dois hosts use o mesmo banco e nomes de nó distintos. A eleição por conexão PostgreSQL determina quem coleta o cadastro, processa incidentes, acompanha contato dos POPs e recebe fluxos, traps e syslog configurados. Configure os exportadores para os dois destinos. Os nós precisam ter acesso à mesma rede e às mesmas credenciais. O painel consulta os estados publicados a cada cinco segundos. Uma revisão alterada recarrega os sensores. O modo -CentralExterna evita duplicar o motor do cadastro no cliente. A eleição da sonda local é independente da eleição da central. Configure o mesmo plano de coleta para nós intercambiáveis.

A continuidade pressupõe um PostgreSQL acessível. O serviço não inicia o Docker Desktop. Use um banco inicializado no boot ou remoto para funcionar antes do login. As filas de entrega continuam locais e pode haver uma pequena sobreposição na perda de conexão. A redundância não replica o PostgreSQL, o certificado nem os arquivos entre nós.

## API de integração

A API é opcional e fica desativada até configurar NGS_API_BIND com IP privado e porta a partir de 1024 na central, NGS_API_SOURCES com IPs exatos separados por vírgula, NGS_API_PFX com o caminho absoluto do certificado, NGS_API_SENHA e NGS_API_CHAVES com o caminho absoluto da lista privada de chaves. A identidade do serviço precisa de leitura desses arquivos. Guarde os arquivos em diretório protegido, fora da publicação e do Git. Antes de instalar o serviço defina as variáveis necessárias na mesma sessão do PowerShell.

Use HTTPS com validação do certificado e o cabeçalho Authorization com Bearer seguido de uma chave aleatória de 32 bytes em hexadecimal. A lista de chaves é um array JSON de objetos com id, token, perfil e ate (ISO 8601 com fuso). Remova o objeto para revogar a chave. Os perfis de consulta abrangem a instalação inteira. Requisições com Origin são recusadas. A API atende integrações entre servidores.

| Perfil | Rotas |
|---|---|
| leitura | GET /v1/central, /v1/sondas, /v1/incidentes, /v1/politicas?pop=local, /v1/sla?pop=local&dias=30, /v1/historico?sensor=UUID |
| operacao | Leituras e POST /v1/incidentes com id, versao, estado numérico e observacao. Os estados vão de 0 aberto até 4 encerrado e respeitam o fluxo do NOC. |
| administracao | Operações anteriores e POST /v1/politicas com o documento completo da política. GET permite obter a versão anterior. |
| entrada | Apenas POST /v1/entrada com objeto JSON contendo valor numérico. Defina pop e sensor no próprio cadastro da chave. |

Os comandos de política e incidente registram a tentativa em ngs.auditoria_api. O código HTTP 204 confirma a gravação. A entrada personalizada guarda o valor mais recente, a origem e o horário no banco. Configure no plano um sensor externo.push com o mesmo id, unidade e campo contendo a validade em segundos. Quando o envio expira, a leitura passa a Sem dados. O script de origem fica sob gestão do operador.

## Manutenção e plantão

Em Sondas e SLA, abra Configurar na linha de cada sensor. Dias 12345 significam segunda a sexta e 67 representam sábado e domingo. O horário aceita janelas que atravessam a meia-noite. O fuso é um deslocamento fixo em minutos. É possível silenciar apenas alertas ou interromper também a coleta. Pausas de coleta ficam fora da disponibilidade medida e reduzem a cobertura. O atraso e a repetição são em segundos.

Para correio use NGS_SMTP_HOST, NGS_SMTP_PORT, NGS_SMTP_FROM, NGS_SMTP_USER, NGS_SMTP_PASSWORD e NGS_SMTP_TO. Para escalonamento configure NGS_SMTP_ESCALA_TO e o tempo em segundos na política. O plantão recebe o aviso persistente e a recuperação. Os cronômetros de escalonamento reiniciam com o processo. SMTP usa STARTTLS.

## Descoberta por modelo

Em Sensores, escolha Descoberta por modelo e selecione equipamentos do inventário. Marque ping, uptime, estado das interfaces ativas e, quando houver suporte, contadores de 64 bits para RX e TX. A primeira amostra de um contador cria a referência. A taxa só aparece a partir da segunda amostra válida. Verifique o suporte a ifHCInOctets e ifHCOutOctets no agente. Equipamentos sem SNMP recente recebem apenas ping quando selecionado.

A recorrência é opcional. A central consulta apenas os equipamentos selecionados, verifica as interfaces observadas e inclui novos sensores sem apagar os antigos. O primeiro processamento ocorre após um minuto na central externa e os seguintes a cada 15 minutos. O cliente importa revisões consecutivas que acrescentam apenas sensores. Se outra alteração ocorrer em paralelo, reabra o cliente. Selecione lotes de até 256 alvos dentro do limite de 2048 sensores do cadastro. A descoberta não percorre sub-redes desconhecidas.

## Relatórios de disponibilidade

Em Sondas e SLA, abra Plano de coleta, selecione as frequências e defina a hora UTC. Salve e instale o plano revisto. No JSON as opções são relatorios com uma lista contendo dia, semana ou mes e horaRelatorioUtc de 0 a 23. A geração considera o último dia, semana encerrada no domingo ou mês civil completo. Os arquivos CSV e JSON ficam na pasta do POP. Com SMTP configurado, as medições de disponibilidade e cobertura seguem também no corpo do e-mail em blocos de até 20 sensores. O PDF diário da versão anterior permanece disponível. Cada processo registra localmente quais relatórios enfileirou. Uma troca de nó pode repetir o envio. Amostras tardias corrigem o consolidado diário, sem reenviar relatórios já fechados.

## Coletores adicionais

O editor de planos oferece 64 tipos de medição. O NOC tem 40 tipos selecionáveis para o inventário. Há recursos que se sobrepõem entre os dois conjuntos.

- Windows inclui contagem de erros e eventos críticos da última hora em System ou Application, paginação, fila de disco, CPU e memória de VMs Hyper-V. Get-VM requer o módulo Hyper-V e permissões de consulta do serviço.
- Linux inclui processos e descritores em uso. Há medições locais de conexões TCP estabelecidas, memória e threads por nome de processo.
- Arquivos e backups usam NGS_DIRETORIO_MONITORADO com caminho absoluto local definido antes de instalar. No alvo indique o caminho relativo com barras comuns, por exemplo diarios ou diarios/rotina.bak. O sensor backup.idade calcula as horas desde o arquivo não vazio mais recente com o sufixo configurado. Ele não verifica a integridade do backup. A leitura é limitada a 10 mil correspondências e não percorre subpastas.
- PostgreSQL inclui sessões ativas, transações ociosas, deadlocks, rollbacks, bytes temporários e idade da transação mais antiga. Use credencial de monitoramento com visibilidade das estatísticas necessárias. Os totais acumulados podem reiniciar com o reset do servidor.
- HTTPS inclui código HTTP, tamanho de resposta e expressão regular com tempo limitado. O limite das respostas é 1 MiB. O JSON aceita caminhos com índices, por exemplo dados.0.valor.
- Kubernetes lê a prontidão e os reinícios de um pod. Prometheus recebe a URL de consulta instantânea com uma série ou valor escalar. Azure Monitor exige URL de consulta para uma métrica e série, com campo average, minimum, maximum, total ou count. Google Cloud exige uma série numérica em timeSeries. Use URLs HTTPS de confiança, sem segredos nos endereços. Quando necessário, forneça via NGS_CRED_... um token Bearer com acesso de leitura. O operador precisa cuidar da renovação.
- AWS requer gateway próprio que autentique a chamada GetMetricData e retorne MetricDataResults com o ID informado em campo. A sonda não assina solicitações AWS. Métricas de nuvem com mais de 20 minutos são descartadas. A saída de scripts pode ser integrada por externo.push. A API não executa comandos recebidos.

## Escopo de validação

Revisão estática de sintaxe e referências. O código desta versão não foi compilado nem executado. Antes de uso operacional, valide o serviço no Windows, conectividade, permissões SNMP, banco, alternância de nós e integrações externas em laboratório.

## Painéis compartilhados

Em Painéis, crie até 64 visualizações no cadastro compartilhado. Cada uma aceita até 24 sensores do inventário em uma a seis colunas. Reordene os cartões com as setas ou arrastando. A rotação troca de painel a cada 30 segundos. Use Modo TV para o plantão e Esc para sair. As curvas mostram até as últimas 500 leituras do intervalo e indicam os horários de início e fim efetivamente disponíveis. Os gráficos são atualizados em ciclos de um minuto, enquanto o valor atual segue a atualização da central.

O aviso Fora do padrão recente compara a última leitura com a mediana das até 120 anteriores. Ele requer 25 pontos, dispersão não nula e leitura recente. O limiar usa 4,5 vezes o desvio absoluto mediano ajustado. É uma indicação visual sem abertura automática de incidente e sem ajuste por sazonalidade. Retire o sensor de seus painéis antes de excluí-lo.
