# Preview 39 · Cadastro do NOC e API local

## Abrir no Windows

Extraia o ZIP em uma pasta nova. Feche outras versões do programa. Use o mesmo usuário do Windows que cadastrou os equipamentos. Abra o PowerShell na pasta que contém `Netgatewaysaver.slnx`. Para compilar, instale o SDK .NET 10 compatível com `global.json` e mantenha acesso ao NuGet na primeira restauração.

| Situação | Comando |
|---|---|
| Quero continuar com arquivos locais em uma sessão sem configuração de banco | `.\iniciar-windows.cmd` |
| Vou usar PostgreSQL pela primeira vez e já tenho inventário ou mapa em JSON | `.\iniciar-postgresql.ps1 -Importar` |
| Vou começar com banco vazio, sem arquivos antigos, ou já fiz a importação | `.\iniciar-postgresql.ps1` |
| Quero abrir a interface Avalonia com o mesmo banco | `.\iniciar-postgresql.ps1 -Avalonia` |
| Quero preparar o banco sem abrir o programa nem importar dados | `.\iniciar-postgresql.ps1 -SomentePreparar` |

Para o modo PostgreSQL, abra antes o Docker Desktop com contêineres Linux. O iniciador exige um contexto local do Docker para Windows e a porta 5432 publicada somente em 127.0.0.1. Ele reutiliza o contêiner `ngs-postgres` com a imagem oficial da versão 17. Se precisar criar esse contêiner, solicita a senha de administrador. Guarde-a em local seguro. A senha inicial também faz parte da configuração do contêiner. Restrinja o acesso ao Docker.

A preparação aplica em ordem os quatro scripts SQL de 003 a 006. O script 005 também indexa os eventos da tabela de incidentes, por isso exige o 003. A criação do índice pode demorar em bases grandes. Use uma janela de manutenção ao atualizar uma base ocupada.

O iniciador cria o login `ngs_app` se necessário e concede uso do esquema e permissões de leitura e gravação nas tabelas usadas. A senha gerada fica protegida pelo Windows em `%LOCALAPPDATA%\Netgatewaysaver\Security\ngs_app_5432.dpapi`. Uma conta preexistente sem arquivo local exige a senha na abertura. O iniciador preserva a senha preexistente e não revoga permissões antigas. A conexão do aplicativo usa uma variável temporária na inicialização. Evite registrar variáveis de ambiente em relatórios.

### Confirmar o funcionamento

1. Entre como NOC ou Administrador de Redes. Na primeira abertura pode ser necessário criar o administrador da aplicação. Essa conta é separada do login do PostgreSQL.
2. Em **Mapa e sensores**, confira a indicação de armazenamento no rodapé. O modo completo exibe **Cadastro, incidentes e histórico no PostgreSQL** e o número da revisão do cadastro.
3. Confira a quantidade de equipamentos, pontos, enlaces e sensores. Edite um ponto autorizado, salve e observe a revisão avançar. Reabra com o mesmo comando, sem `-Importar`, e confirme a edição.
4. Para verificar somente as contagens, execute o comando abaixo no PowerShell.

```powershell
docker exec ngs-postgres psql -U postgres -d netgatewaysaver -c "SELECT versao, jsonb_array_length(inventario) AS equipamentos, jsonb_array_length(topologia->'Pontos') AS pontos, jsonb_array_length(topologia->'Enlaces') AS enlaces, jsonb_array_length(topologia->'Sondas') AS sensores FROM ngs.cadastro_noc"
```

### O que é importado

A opção `-Importar` copia `%APPDATA%\Netgatewaysaver\inventory.json` e `%LOCALAPPDATA%\Netgatewaysaver\Dados\noc.json`, quando disponíveis, para uma subpasta de `%LOCALAPPDATA%\Netgatewaysaver\Backups`. O iniciador compara o hash de cada cópia e mostra o caminho. Depois do login, a aplicação lê e valida os originais. O cadastro inclui equipamentos, pontos do mapa, conexões, circuitos indicados nos enlaces, sensores e seus limites. Um único INSERT grava os dois documentos JSONB em `ngs.cadastro_noc`. Um cadastro já existente impede nova importação, inclusive se outra sessão chegar primeiro.

As comunidades e senhas SNMP são protegidas pelo cofre da plataforma. O inventário exige acesso ao cofre do usuário de origem para ler esses segredos. Os demais metadados, como endereço de gerenciamento, usuário SNMP, coordenadas e nomes, continuam acessíveis a quem pode ler o banco. Uma cópia do banco em outra máquina pode exigir a recuperação do cofre. Restrinja também as permissões dos backups.

O modo de importação cobre o cadastro. O histórico JSONL antigo, os incidentes JSON anteriores, os usuários e a fila de notificações continuam nos arquivos originais. Incidentes e leituras que já estavam no PostgreSQL usam as tabelas das Previews 37 e 38. A retenção das leituras no banco continua sendo de 30 dias. O iniciador não exclui tabelas, volumes nem os cadastros locais.

### Configuração manual e retorno ao JSON

| Configuração de processo | Resultado |
|---|---|
| Sem conexão e sem `NGS_CADASTRO` | Cadastro e operação locais |
| Somente `NGS_POSTGRES_CONNECTION_STRING` | Modo compatível com a Preview 38, com cadastro local e incidentes e leituras no banco |
| Conexão e `NGS_CADASTRO=importar` | Inicializa uma base sem cadastro a partir de arquivos existentes e passa a gravar o cadastro no banco |
| Conexão e `NGS_CADASTRO=postgresql` | Usa o cadastro do banco. Só inicializa vazio se não encontrar arquivos locais |

Para banco remoto, a aplicação exige `SSL Mode=VerifyFull`. O iniciador fornecido está restrito ao ambiente local. A conexão com banco indisponível gera erro. Confira a origem dos dados a cada abertura.

Para voltar aos originais, feche o aplicativo e abra uma sessão sem as duas variáveis. Execute `.\iniciar-windows.cmd`. As edições posteriores à importação ficam no PostgreSQL. O retorno ao JSON não sincroniza essas edições. Evite alternar os dois modos durante a operação. A recuperação do banco e a cópia dos arquivos locais são processos separados.

### Diagnóstico

| Sintoma | O que conferir |
|---|---|
| Cadastro já existente | Execute sem `-Importar`. Confira o banco e o volume antes de tentar outra importação. |
| Falha de credencial ou referência | Abra o original com o mesmo usuário. Verifique credenciais SNMP, IDs duplicados, pontos, enlaces e sensores órfãos. |
| Conflito de revisão | Reabra o programa e confira a alteração gravada pela outra sessão antes de editar de novo. |
| Volume já existente sem contêiner | Confira o volume anterior e seu backup. O iniciador interrompe a criação para evitar usar outra base por engano. |
| Contêiner criado anteriormente com configuração diferente | O iniciador espera banco netgatewaysaver e acesso local via psql como postgres. Confira a imagem, a porta e a autenticação. |
| Falta de permissão no banco | Confira o login ngs_app e as concessões do script 006. |
| Erro de execução do PowerShell | Revise o arquivo e a política da sua organização. A execução normal não exige liberar todos os scripts da máquina. |

## API local de leitura

O serviço usa a porta dinâmica do painel em 127.0.0.1. A autorização ocorre na mesma sessão do NOC e exige perfil NOC ou Administrador de Redes com a permissão de consulta correspondente. O bilhete de abertura vence em 60 segundos e só pode ser trocado uma vez. A sessão termina com o aplicativo ou com a perda de autorização. Evite copiar o token da aba ou compartilhá-lo com conectores externos.

| Método e caminho | Dados |
|---|---|
| GET /api/v1/equipamentos | ID, nome, endereço, tipo, fabricante, local e indicador SNMP |
| GET /api/v1/topologia/pontos | Pontos, coordenadas, capacidade e ocupação |
| GET /api/v1/topologia/conexoes | A e B, portas, camada e circuito |
| GET /api/v1/sensores | ID, equipamento, ponto medido, tipo, rótulo e intervalo |
| GET /api/v1/sensores/{id}/leituras | Últimas leituras válidas dentro de 30 dias, em ordem cronológica |
| GET /api/v1/incidentes | ID, título, data de atualização, severidade e estado dos incidentes operacionais |

As listas aceitam `limite` de 1 a 500, com padrão 100, e `deslocamento` de 0 a 100000. A resposta contém `itens`, `limite`, `deslocamento` e `haMais`. A consulta de leituras recebe apenas `limite` e responde com `sensorId`, `limite` e `itens`. O identificador é um UUID com hífens. As respostas não incluem comunidade, usuário nem senhas SNMP do inventário. Os nomes e títulos operacionais podem conter informações internas.

Para conferir a API sem extrair credenciais, abra o mapa com um perfil autorizado. Na aba do painel, a função já usada pela página pode consultar a primeira página pelo console do navegador.

```js
await api('v1/equipamentos?limite=10')
```

Os retornos incluem 400 para parâmetro inválido, 403 para sessão não autorizada, 404 para recurso v1 desconhecido, 405 para POST autenticado válido em v1 e 429 para excesso de chamadas simultâneas. As edições do mapa continuam nos endpoints internos e retornam 409 em conflito de versão. A API corporativa com identidade própria de integrações, OIDC, HTTPS e webhooks fica para outra etapa. Mantenha o painel restrito à máquina local.

## Escala e validação

O cadastro mantém um único conjunto versionado por banco, com dois documentos JSONB. Cada edição atualiza uma coluna e incrementa a revisão, desde que a versão lida ainda seja a atual. As outras sessões devem reabrir para obter alterações. Essa estratégia é adequada para validar a migração local. Permanece o limite de 2.000 equipamentos, 4.096 pontos, 8.192 enlaces e 2.048 sensores. O resumo Desktop considera até os 10.000 incidentes mais recentes no PostgreSQL. O banco ainda exige testes de carga antes de uso em grande escala.

As suítes locais usam os comandos abaixo a partir da raiz.

```powershell
dotnet restore .\Netgatewaysaver.slnx --locked-mode -m:1
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore -m:1
dotnet run --project .\Tests\Netgatewaysaver.Tests.csproj -c Release --no-build
dotnet run --project .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release --no-build
```

O teste de integração é separado. Ele exige `NGS_TEST_POSTGRES` com conexão para um banco descartável vazio em 127.0.0.1, nome iniciado por `ngs_test_`, usuário ngs_app e scripts 003 a 006 já aplicados. Execute `dotnet run --project .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release --no-build -- --postgres`. O teste grava registros descartáveis e não limpa o banco. A tarefa em `.github/workflows/ci-core.yml` prepara um contêiner efêmero específico. Nunca use dados operacionais nesse teste.
