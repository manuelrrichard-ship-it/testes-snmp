# Validação da Preview 40

Os testes usaram uma cópia limpa do código extraída do pacote, Linux x64, SDK .NET 10.0.405 e bancos de teste descartáveis. Os testes de rede enviaram datagramas pelo loopback. Os registros de laboratório não entram no cadastro do aplicativo.

| Verificação | Resultado |
|---|---|
| Restauração com dependências travadas e compilação Release da solução | 0 erros e 1.780 avisos de análise e estilo |
| Suíte geral | 11 de 11 |
| Suíte Core | 109 de 109 |
| Integração com PostgreSQL 17.12, central e API | 37 de 37 |
| Scripts 003 a 007 aplicados duas vezes em banco novo, testes como ngs_app | Aprovado |
| Auditoria dos 10 projetos via NuGet, incluindo dependências transitivas | Nenhum pacote sinalizado pelas fontes da consulta |
| Chromium com o servidor local da central | Abertura pela sessão, intervalos de 1, 6 e 24 horas, filtros por IP e texto, troca de abas, larguras de 1.360 e 390 px, painel desativado sem registros |
| PowerShell 7.6.5 com PostgreSQL local | Login com a conta criada pelo iniciador, backup, parâmetros IPv4 e IPv6, validação de endereços e restauração das variáveis de fluxo |
| Sintaxe dos scripts JavaScript, dos fluxos de integração contínua e do Compose | Aprovada |

## O que foi medido

A prova integrada de fluxo enviou um datagrama inválido e um NetFlow v5 de teste com 99 bytes informados. O painel de consulta recebeu um registro válido. A API forneceu o mesmo total nos três períodos e a leitura após o encerramento recuperou 99 bytes no PostgreSQL. Em outra verificação, o receptor descartou um datagrama de uma origem fora da lista permitida, sem incluir nenhum registro no histórico.

Os testes de código verificaram o limite de 10 mil registros com 10.001 entradas, a separação dos modelos IPFIX por domínio, a expiração, um cabeçalho sFlow IPv6 com VLAN e extensão, o tratamento de fragmentos, a recuperação de falha na gravação e a retenção do JSON. A integração com o banco incluiu gravações repetidas e desatualizadas, duas sessões no mesmo minuto e contadores superiores ao máximo de 64 bits depois de somados.

## Limites

O teste do iniciador substituiu as chamadas ao Docker e à abertura da janela por um executor de teste. As janelas nativas WPF e Avalonia foram compiladas, sem execução no Windows. A proteção DPAPI, o Docker Desktop real, os equipamentos físicos e o desempenho sob carga de produção dependem de validação em campo. O teste de navegador usou o serviço local do NOC com dados de teste isolados. A compilação ainda emite avisos.

## Verificações de integração aprovadas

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
- Histórico de fluxos exige sessão ativa
- Bilhete de abertura de uso único
- UDP local recebe NetFlow, rejeita pacote inválido e filtra exportador
- API de fluxos com 60 minutos sem endereços de conversa
- API de fluxos com 360 minutos sem endereços de conversa
- API de fluxos com 1440 minutos sem endereços de conversa
- API de fluxos rejeita /historico?minutos=61
- API de fluxos rejeita /historico?minutos=60&minutos=360
- API de fluxos rejeita ?exportador=invalido
- API fornece inventário sem credenciais
- API v1 restringe o tamanho da consulta e recusa escrita
- API v1 topologia/pontos
- API v1 topologia/conexoes
- API v1 incidentes
- API v1 sensores
- Coleta TCP real em loopback chega ao PostgreSQL e à API
- Mapa edita pelo serviço autenticado do NOC
- Fim da sessão bloqueia o token
- Encerramento grava o último minuto e a reabertura recupera o total UDP
- Fluxos no PostgreSQL preservam 64 bits, somam sessões e ignoram lotes antigos e repetidos
- Expurgo de fluxos conserva o período atual
- Reabertura após edição no NOC mantém ponto e sensor
