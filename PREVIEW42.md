# Netgatewaysaver 4.1.0-preview.42 para Windows

Código-fonte reconstruído a partir da Preview 41. Esta entrega não foi compilada nem executada. Use uma cópia do cadastro e faça backup antes de atualizar a base. Extraia em uma pasta nova. Não copie pastas bin ou obj de outra versão.

## Iniciar com PostgreSQL

Abra a pasta extraída no PowerShell com o SDK .NET 10 instalado e o Docker Desktop em execução. O inicializador aplica também a migração 009. No primeiro uso de um banco vazio, acrescente -Importar se quiser migrar o cadastro JSON existente.

```powershell
.\iniciar-postgresql.ps1 -ComSonda
```

Para compilar a solução manualmente use os comandos abaixo.

```powershell
dotnet restore Netgatewaysaver.slnx --locked-mode
dotnet build Netgatewaysaver.slnx -c Release --no-restore
```

## Serviço do Windows opcional

Prepare o PostgreSQL pelo inicializador e feche a sonda de console. Publique a sonda no Windows e execute o instalador no PowerShell como administrador. A opção padrão usa o plano local e a credencial do banco local do usuário que executa o instalador. Para outro POP, informe -Plano e configure NGS_SONDA_BANCO e as credenciais do plano antes de instalar.

```powershell
dotnet publish .\Netgatewaysaver.Sonda\Netgatewaysaver.Sonda.csproj -c Release
.\instalar-servico-windows.ps1
Get-Service NetgatewaysaverSonda
```

Use .\iniciar-postgresql.ps1 sem -ComSonda quando o serviço estiver ativo. O serviço executa a sonda sob LocalService. Ele não inicializa o Docker Desktop nem a interface gráfica. Para coleta desde o boot, garanta que o PostgreSQL esteja disponível independentemente do login ou use um servidor remoto. O instalador protege os segredos com DPAPI da máquina e restringe o acesso à pasta. Preserve as permissões. Para remover o serviço use -Remover. Os dados ficam em Program Files na pasta NetgatewaysaverSonda. Guarde essa pasta em local protegido antes de reinstalar.

## Recursos e limites

- A última titular de um POP pode coletar durante falhas transitórias do banco. Na primeira execução é necessária uma eleição online. Use nomes de nó distintos e relógios sincronizados. A fila local retém até sete dias ou 128 MiB, descartando primeiro os registros antigos. O reenvio preserva o instante original e ignora amostras próximas das já gravadas por outro nó. Essa heurística não garante exclusão perfeita em partições de rede.
- Em Sondas e SLA, selecione o POP. A política de cada sensor define limites, equipe identificada no aviso, pausa, atraso e repetição. Resumos de 7, 30, 90 e 365 dias usam dias fechados em UTC e mostram a cobertura. O histórico consolidado começa com a nova versão. Dias sem resumo reduzem a cobertura. Os dados brutos são mantidos por 31 dias.
- O plano de coleta aceita métricas locais de Windows, Linux e Docker, consultas fixas ao PostgreSQL, réplicas Kubernetes, desvio NTP e busca de texto HTTPS. O acesso ao mecanismo Docker é opcional e privilegiado. A implantação não concede essa permissão automaticamente. No serviço composto, liste IDs anteriores separados por vírgula e informe o mínimo percentual. Para dois de três use 66,66. Medições incompletas ficam sem dados.
- Em Rede ISP, use nomes como Sul/Curitiba no campo POP. Configure regras de grupo, aplique modelos em lote e arraste os indicadores. Os perfis SNMP adicionais exigem o OID completo e a escala do fabricante. Portas e vizinhos usam a leitura conhecida do equipamento. O painel calcula tendência óptica quando há amostras suficientes.
- Em Contratos, importe uma lista JSON com cliente, contrato, plano e mensalidade. Use o identificador do ponto Cliente. O número de contrato atualiza o vínculo existente. Em Impacto e rotas, configure o suporte físico e simule remoções de pontos e enlaces. A soma é o valor mensal associado aos contratos afetados. A simulação BGP usa um subconjunto dos critérios de seleção.
- Alarmes permite acompanhar incidentes com histórico. As ordens de serviço incluem vínculo de enlace, atribuição ao operador, execução e medições. As ordens ficam no arquivo local ordens-noc.json, inclusive quando o cadastro usa PostgreSQL.
- No painel móvel, NGS_PAINEL_CHAVES pode indicar um arquivo JSON privado contendo uma lista de objetos com id, token aleatório de 64 caracteres hexadecimais e ate em ISO 8601 com fuso. Essa opção substitui NGS_PAINEL_TOKEN. Remova uma chave para revogá-la na próxima consulta. Os avisos dependem de suporte do navegador e da tela aberta.
- Permanecem pendentes a homologação no Windows e em equipamentos reais, o cluster completo da central, a descoberta automática ampla, a cobertura integral dos sensores especializados do PRTG e aplicativos móveis nativos com push em segundo plano.
