# Preview 59 — Linkvia: autenticação em nuvem

Versão cumulativa que inclui aquisição e reutilização temporária de tokens OAuth2 para Azure Monitor e Google Cloud Monitoring, mais CloudWatch por meio do executável oficial AWS CLI v2, sem gateway intermediário. Os novos tipos integram a validação, o editor e o coletor do plano. Os tipos anteriores que aceitam tokens ou gateways continuam disponíveis.

## Preparação do plano

O arquivo Exemplos/nuvem-autenticada.sensores.json contém apenas exemplos de definições de sensores. Copie os itens desejados para o array sensores do plano ou utilize o editor. Substitua IDs, métricas e dimensões fictícios pelos autorizados na sua conta. Nenhuma credencial real deve ser escrita no plano ou no repositório.

### Azure

- Tipo azure.oauth; destino é o ID completo do recurso ARM (assinatura, grupo de recursos, provedor e recurso).
- Campo Métrica|Agregação, sendo Average, Minimum, Maximum, Total ou Count; intervalo consultado de 20 minutos com granularidade de 1 minuto.
- Crie uma identidade de aplicativo autorizada para ler as métricas daquele recurso, com privilégio mínimo. Use o nome NGS_CRED_AZURE ou outro NGS_CRED_ escolhido localmente como segredo. O valor deve ser um JSON compacto com tenantId, clientId e clientSecret.
- A sonda obtém o token via client credentials no endpoint oficial do Entra ID e consulta as métricas na API do Azure Monitor.

### Google Cloud

- Tipo google.oauth; destino é o ID ou número do projeto.
- Campo é um filtro do Cloud Monitoring começando por metric.type = "nome-da-metrica" e, quando necessário, incluindo labels que identifiquem uma única série.
- Use uma conta de serviço autorizada exclusivamente para leitura de monitoramento (roles/monitoring.viewer no escopo apropriado). NGS_CRED_GCP pode conter o JSON compacto oficial da conta de serviço, com client_email, private_key_id e private_key. O processo assina a declaração OAuth com RSA SHA-256 usando as APIs criptográficas do .NET e solicita um token de leitura. Não salva o token no disco.
- O leitor rejeita páginas adicionais, múltiplas séries e métricas não numéricas. Ajuste o filtro para uma única série e o fator para a unidade correta.

### AWS

- Tipo aws.cloudwatch; destino é a região comercial AWS, por exemplo sa-east-1.
- Campo Namespace|Métrica|Estatística|Período|Dimensão=valor;outra=valor. Período de 60 a 900 segundos em múltiplos de 60. Estatística Average, Minimum, Maximum, Sum, SampleCount, p90, p95 ou p99.
- Instale o AWS CLI v2 oficial no servidor da sonda. O caminho padrão em Windows é C:\Program Files\Amazon\AWSCLIV2\aws.exe. Se necessário configure NGS_AWS_CLI com o caminho absoluto do executável confiável. O instalador do serviço Windows atualizado captura a variável. Não use um executável de terceiros.
- O valor de NGS_CRED_AWS deve ser JSON compacto com accessKeyId, secretAccessKey e, para credenciais temporárias, sessionToken. A identidade deve ter somente a autorização necessária, por exemplo cloudwatch:GetMetricData. Prefira credenciais temporárias com rotação adequada. Não conceda acesso administrativo à sonda.
- O processo executa exclusivamente CloudWatch GetMetricData, sem shell, com argumentos separados e credenciais no ambiente do filho. O endpoint HTTPS é definido pela região validada. A assinatura é responsabilidade do CLI oficial. Não utiliza parâmetros externos de perfil, endpoints configurados ou descoberta automática de credenciais EC2.
- Não implementa todas as partições AWS, renovação via AssumeRole ou integração com IAM Identity Center. Se as credenciais expirarem, atualize o cofre local. O tempo-limite atual de cada leitura é 8 segundos; ajuste de latência e homologação do CLI são necessários.

## Operação

Os tokens de Azure/GCP são mantidos apenas em memória com validade limitada, usando transporte HTTPS e sem redirecionamentos no cliente HTTP existente. A configuração da nuvem é local e usa o cofre existente do serviço Windows; não envie chaves privadas, senhas ou tokens pela API de publicação de planos. O plano deve respeitar a política de destinos autorizados localmente quando for distribuído. Habilite os sensores apenas nas sondas que realmente devem coletar os recursos. Os provedores podem cobrar chamadas de API; configure os intervalos de coleta de acordo com o projeto.

As leituras recusam pontos com mais de 20 minutos, múltiplas séries onde não se espera agregação e respostas incompletas. Não consideram valores antigos como se fossem atuais.

## Referências oficiais utilizadas

- Azure Monitor Metrics List: https://learn.microsoft.com/en-us/rest/api/monitor/metrics/list?view=rest-monitor-2023-10-01
- OAuth2 client credentials: https://learn.microsoft.com/en-us/entra/identity-platform/v2-oauth2-client-creds-grant-flow
- Google Monitoring timeSeries.list: https://docs.cloud.google.com/monitoring/api/ref_v3/rest/v3/projects/timeSeries/list
- Google OAuth2 service accounts: https://developers.google.com/identity/protocols/oauth2/service-account
- AWS CLI GetMetricData: https://docs.aws.amazon.com/cli/latest/reference/cloudwatch/get-metric-data.html

## Verificação

Revisão estática de sintaxe JavaScript, formatos JSON, referências, validação de destinos e IDs do catálogo. Não foi compilado, não foram usadas credenciais reais, não foi chamado nenhum provedor e não foi executado o AWS CLI. Sem nova migração SQL. A autenticação e as consultas precisam ser homologadas nos provedores.
