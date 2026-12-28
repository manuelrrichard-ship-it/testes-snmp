# Preview 54 • Distribuição central de planos

**Atualize primeiro o banco.** A migração Infraestrutura/PostgreSQL/012_planos.sql foi acrescentada ao inicializador PostgreSQL. Em banco externo aplique após 011. Preserve a base e as credenciais. A central e as sondas precisam usar o novo esquema.

## Habilitar por sonda

O plano local existente continua sendo o padrão e a autorização de recursos. A publicação não altera os arquivos do serviço.

Antes da instalação do serviço Windows, configure NGS_PLANOS_REMOTOS=1 para habilitar a distribuição. No PowerShell, por exemplo

    $env:NGS_PLANOS_REMOTOS = '1'
    $env:NGS_PLANO_ALVOS = '10.1.0.2,10.1.0.3,router.interno'

A lista opcional de destinos autoriza novos sensores simples de ping, perda, jitter, porta TCP, DNS, certificado, NTP e saudação SSH. O plano local também autoriza os recursos nele presentes, incluindo os que utilizam credenciais. Para alterar tipo, destino, porta, campo ou variável de credencial de um sensor autenticado, configure previamente o recurso no plano local. Novas consultas de arquivos, scripts ou destinos autenticados não são autorizadas à distância por esse mecanismo. IDs, limites, unidades, dependências, intervalos e paralelismo podem ser alterados conforme a validação. Para aplicar de modo consistente em titular e reserva, use as mesmas autorizações locais.

A central do POP local mantém configuração estática. Cada outro POP recebe um documento de configuração versionado. A sonda lê a configuração na próxima verificação de liderança/ciclo. Se a revisão for aceita ela substitui a lista de sensores, intervalo e paralelismo em memória. O restante das opções locais é preservado. Se a revisão for rejeitada, permanece a última configuração aceita. O painel mostra a revisão publicada, aplicada e o estado. Ao reiniciar sem acesso ao banco, a sonda começa pelo plano local. A fila de ciclos continua no mesmo diretório. Gatilhos de janela e temporizadores de aviso são reiniciados na mudança de plano.

## Administração

Use uma chave do perfil administracao ou o grupo Windows correspondente no portal de gestão. Em Nós, selecione Plano distribuído de um POP. Carregue um JSON originado do editor de planos do NOC para esse mesmo POP e publique. O portal envia apenas sensores, intervalo e paralelismo. O banco impede sobregravação concorrente ao exigir a revisão esperada. Para voltar ao plano local, publique a opção de retorno. Faça backup dos planos anteriores baixando o JSON antes de substituir. A tabela mantém a última revisão publicada, não todas as versões.

GET /v1/plano?pop=nome retorna a configuração e revisão atual ao administrador. POST /v1/plano recebe pop, revisao e documento nulo para retorno ao plano local ou documento com sensores, intervalo e paralelismo. As tentativas de gravação são auditadas. A política PostgreSQL concede leitura por POP à sonda e gravação apenas à conta da central.

A configuração é parcial em relação a uma plataforma centralizada integral. Não permite enviar comandos arbitrários, alterar credenciais, instalar programas ou iniciar/parar serviços remotamente. A revisão foi estática, sem compilação e sem modificar um banco real.
