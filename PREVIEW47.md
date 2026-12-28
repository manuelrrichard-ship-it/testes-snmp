# Preview 47 • Operação web e identidade do Windows

Ative a central no plano. A API com chave continua optativa e segue a configuração da Preview 43. Abra sua raiz HTTPS no navegador e informe a chave. A interface mantém a chave apenas na memória da aba. A consulta GET /v1/eu retorna o perfil autenticado. Chaves de entrada de sensores não entram no painel.

| Perfil | Acesso |
|---|---|
| leitura | Sondas, últimos valores, SLA e incidentes |
| operacao | Também altera incidentes com observação e controle de versão |
| administracao | Também altera políticas e vê as últimas 100 tentativas de alteração em /v1/auditoria |

O painel permite pausar, remover a pausa, editar limites, equipe e temporizadores. Antes de editar, atualize a lista. A última gravação de política prevalece. A auditoria de solicitações inclui tentativas que podem ter falhado depois do registro. A consulta de SLA cobre sete dias.

## Acesso integrado opcional

Em Windows, use uma porta exclusiva e configure antes de instalar o serviço. Exemplo com valores ilustrativos

    $env:NGS_API_SSO_BIND='10.1.0.20:8444'
    $env:NGS_API_SSO_HOST='monitor.interno.exemplo'
    $env:NGS_API_SOURCES='10.1.0.31,10.1.0.32'
    $env:NGS_API_GRUPO_LEITURA=([System.Security.Principal.NTAccount]'DOMINIO\MonitorLeitura').Translate([System.Security.Principal.SecurityIdentifier]).Value

Defina também NGS_API_GRUPO_OPERACAO e NGS_API_GRUPO_ADMINISTRACAO com os SIDs dos grupos autorizados. O grupo de maior privilégio prevalece. Sem grupo reconhecido a resposta é 403. Use o nome DNS do servidor no certificado e configure a reserva HTTPS da URL, vínculo de certificado no HTTP.sys, SPN e política de acesso integrado da intranet conforme a infraestrutura do domínio. A conta do serviço precisa da reserva para esse endereço. Limite o firewall às origens cadastradas. A porta integrada exige Negotiate e não usa o arquivo de chaves da outra porta. Abra a raiz HTTPS e deixe a chave em branco. Fechar o painel limpa o estado da página e mantém a sessão do Windows.

Cada ouvinte é independente e fica desativado sem a variável de endereço correspondente. Uma configuração inválida pode interromper a central durante a inicialização. A integração foi revisada no código e precisa de homologação no domínio. A gestão web cobre as operações acima. O cadastro completo de ativos continua no aplicativo.
