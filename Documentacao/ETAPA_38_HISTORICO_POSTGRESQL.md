# Etapa 38 — histórico de sensores PostgreSQL

## Alterações

- `RepositorioPostgreSqlDeHistoricoDeSensores` implementa o contrato `IRepositorioDeHistoricoDeSensores`.
- `CentralNoc` seleciona PostgreSQL para o histórico quando `NGS_POSTGRES_CONNECTION_STRING` está configurada; caso contrário, mantém `HistoricoDiario` JSONL.
- Gravações parametrizadas, chave única `(sensor_id, coletado_em, origem)`, consultas indexadas e limites de janela/resultado.
- Leituras inválidas e marcadas como simuladas não entram no histórico operacional.
- Retenção de 30 dias por exclusão explícita. Em produção com grande volume, substituir por particionamento mensal/diário e expurgo por partição.
- O esquema é aditivo; arquivos JSON existentes não são migrados automaticamente.

## Docker local

Use o Docker Compose da pasta `Infraestrutura/PostgreSQL` ou seu contêiner `ngs-postgres` existente, não ambos na mesma porta.

No PowerShell, na raiz do projeto, com o contêiner iniciado:

```powershell
Get-Content .\Infraestrutura\PostgreSQL\003_incidentes_aplicacao.sql -Raw | docker exec -i ngs-postgres psql -v ON_ERROR_STOP=1 -U postgres -d netgatewaysaver
Get-Content .\Infraestrutura\PostgreSQL\004_historico_sensores.sql -Raw | docker exec -i ngs-postgres psql -v ON_ERROR_STOP=1 -U postgres -d netgatewaysaver
docker exec ngs-postgres psql -U postgres -d netgatewaysaver -c "\dt ngs.*"
```

Configure `NGS_POSTGRES_CONNECTION_STRING` na sessão de execução do aplicativo com host, porta, banco, usuário e senha válidos. Não inclua senhas em repositórios ou relatórios. Use conta de aplicação com permissões mínimas e conexão TLS verificada quando remota.

```powershell
$env:NGS_POSTGRES_CONNECTION_STRING = 'Host=127.0.0.1;Port=5432;Database=netgatewaysaver;Username=ngs_app;Password=SENHA_AQUI'
dotnet build .\Netgatewaysaver.slnx -c Debug
dotnet run --project .\Netgatewaysaver.Desktop\Netgatewaysaver.Desktop.csproj -c Debug
```

O usuário `ngs_app` é ilustrativo: precisa ser criado no PostgreSQL e receber permissões nas tabelas e no esquema. Para o teste inicial, pode-se usar um usuário de teste já configurado, mas não utilize superusuário em produção.

## Limites e validações pendentes

- Compilação .NET e integração real PostgreSQL não executadas neste ambiente.
- A interface de configuração gráfica de conexão ainda não foi implementada.
- Não existe migração automática do JSON/JSONL legado.
- O histórico não está particionado; para muitos milhões de amostras por dia, exigir testes de carga e particionamento antes da produção.
- API REST pública, OAuth2/OIDC, webhooks e conectores externos ainda não estão concluídos.
- A mesma variável de ambiente seleciona PostgreSQL para incidentes e histórico. Aplicar os dois scripts antes de executar.
