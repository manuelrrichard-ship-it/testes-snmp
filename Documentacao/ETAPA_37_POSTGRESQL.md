# Preview 37 — PostgreSQL opcional para incidentes do NOC

## Escopo implementado

- Projeto isolado `Netgatewaysaver.PostgreSql` com `Npgsql` e implementação de `IRepositorioDeIncidentes`.
- Persistência de incidentes em JSONB com consultas parametrizadas, índice de incidentes ativos e controle otimista de versão.
- Seleção opt-in no NOC: `NGS_POSTGRES_CONNECTION_STRING`. Sem a variável, continua usando o repositório JSON existente.
- Migração `Infraestrutura/PostgreSQL/003_incidentes_aplicacao.sql`, que cria tabela separada da tabela de incidentes do protótipo SQL anterior.
- Docker Compose local com volume persistente e porta limitada a 127.0.0.1.
- Correção de atribuição definitiva de variáveis em `ServicoDeIncidentes.CriarChave`.

## Testar no Windows

Na pasta `Infraestrutura/PostgreSQL`, no PowerShell:

```powershell
$env:NGS_POSTGRES_ADMIN_PASSWORD = Read-Host "Senha do administrador PostgreSQL"
docker compose up -d
Get-Content .\003_incidentes_aplicacao.sql -Raw | docker exec -i ngs-postgres psql -v ON_ERROR_STOP=1 -U postgres -d netgatewaysaver
docker exec ngs-postgres psql -U postgres -d netgatewaysaver -c "\dt ngs.*"
```

**Atenção:** caso já exista contêiner `ngs-postgres`, não execute `docker compose up` com o mesmo nome; reutilize o contêiner existente e aplique somente a migração.

Configure uma conta PostgreSQL com permissões somente de DML na tabela `ngs.incidentes_aplicacao` (não use o administrador para o aplicativo). Para teste inicial, configure a variável de ambiente na sessão PowerShell sem persistir credenciais em arquivos:

```powershell
$env:NGS_POSTGRES_CONNECTION_STRING = 'Host=127.0.0.1;Port=5432;Database=netgatewaysaver;Username=ngs_app;Password=SENHA_DO_USUARIO'
dotnet restore .\Netgatewaysaver.slnx
dotnet build .\Netgatewaysaver.slnx -c Debug
dotnet run --project .\Netgatewaysaver.Desktop\Netgatewaysaver.Desktop.csproj -c Debug
```

A variável deve estar no processo que inicia o aplicativo. A mudança é restrita aos incidentes do NOC: o histórico de sensores, inventário e outros módulos ainda usam JSON. **Não há migração automática dos incidentes existentes em JSON**. Antes de habilitar o PostgreSQL, mantenha backup dos arquivos e planeje importação validada para evitar separação do histórico.

## Segurança e limites

- O banco local não deve ficar exposto em `0.0.0.0`; use loopback.
- Em produção, TLS com validação de certificado, usuário de privilégio mínimo, segredo fora do código, backup e recuperação testados.
- Não há fallback silencioso para JSON quando a conexão PostgreSQL falha.
- `ListarAsync` retorna no máximo 10 mil incidentes para limitar consumo de memória; paginação será necessária para consultas históricas completas.
- Não há endpoint REST corporativo novo nesta etapa. A API corporativa, importador JSON e migrações versionadas seguem pendentes.
- O SDK .NET e o PostgreSQL não estão disponíveis no ambiente de construção desta entrega; compilação e integração com o banco ainda precisam ser executadas no Windows.
