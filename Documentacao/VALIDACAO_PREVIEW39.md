# Validação da Preview 39

O código foi extraído em uma pasta limpa sem bin nem obj. O ambiente de teste usou Linux x64, SDK .NET 10.0.405 e PostgreSQL 17.12 local. Os registros de teste foram gravados em bases descartáveis. Nenhum dado do provedor foi necessário.

| Verificação | Resultado |
|---|---|
| Restauração da solução com arquivos de dependência travados | Aprovada |
| Compilação Release dos 10 projetos, incluindo WPF para Windows e Avalonia | 0 erros e 1.770 avisos, principalmente de estilo e analisadores |
| Suíte geral | 11 de 11 |
| Suíte Core | 103 de 103 |
| Integração PostgreSQL, NOC e API | 26 de 26 |
| Aplicação dos scripts SQL 003 a 006 duas vezes | Aprovada |
| PowerShell 7.6.5, leitura do script, criação de conta e login, backup verificado | Aprovada com PostgreSQL real e chamadas de Docker e abertura da interface substituídas pelo executor de teste |
| JavaScript do NOC e sintaxe YAML do Compose e da integração contínua | Aprovadas |
| Auditoria NuGet com dependências transitivas | Nenhum pacote sinalizado nas fontes consultadas |

## Limites

A execução das janelas WPF e Avalonia no Windows, a proteção DPAPI do Windows e o Docker Desktop ainda precisam de validação nesse sistema. O cofre dos testes de integração é temporário e fica isolado do cofre real. Houve coleta TCP real em loopback. Equipamentos físicos de ISP, carga de produção e operação distribuída ficam fora desse teste. Os avisos de análise de código continuam registrados no build.

## Verificações do PostgreSQL e da API

- Banco de testes vazio e conta restrita
- Arquivos locais exigem opção de importação
- Referência órfã rejeitada sem gravar
- Reimportação não sobrescreve cadastro
- Segredos SNMP protegidos no banco
- Reabertura preserva IDs, conexão, sensor e acesso via cofre
- Equipamento com dependências não pode ser removido
- Conflito entre inventário e mapa detectado
- Falha de gravação não altera estado visível
- Edições simultâneas da mesma sessão persistem
- Arquivos de origem inalterados
- Histórico rejeita simulação
- Histórico deduplica e ordena as últimas amostras
- Mesmo evento concorrente gera só um incidente
- API recusa consulta sem sessão
- Bilhete de abertura de uso único
- API fornece inventário sem credenciais
- API v1 restringe o tamanho da consulta e recusa escrita
- API v1 topologia/pontos
- API v1 topologia/conexoes
- API v1 incidentes
- API v1 sensores
- Coleta TCP real em loopback chega ao PostgreSQL e à API
- Mapa edita pelo serviço autenticado do NOC
- Fim da sessão bloqueia o token
- Reabertura após edição no NOC mantém ponto e sensor
