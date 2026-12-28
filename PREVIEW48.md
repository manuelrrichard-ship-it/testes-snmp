# Preview 48 • Continuidade e supervisão dos nós

**Atualize o banco antes dos serviços.** Faça backup e rode iniciar-postgresql.ps1 na instalação Docker local. Na instalação administrada externamente, aplique Infraestrutura/PostgreSQL/011_nos.sql com o responsável pelo esquema, depois da 010. Atualize todos os nós. O esquema novo é necessário para publicar sinais de atividade.

Use o mesmo POP e nomes de nó distintos para titular e reserva. Configure os mesmos sensores e credenciais em ambos. Cada sonda mantém sua fila local. Consulte Nós no portal ou GET /v1/nos para ver versão, sensores, papel, fila na última verificação e horário. Reservas enviam sinal ao disputar a liderança e titulares a cada ciclo. O painel considera recente um sinal por até três intervalos do titular ou 30 segundos da reserva. Durante trocas de líder podem aparecer dois sinais recentes por alguns instantes. O painel exibe até 2048 nós. A central limpa registros após 30 dias de inatividade.

A sonda, a central contínua e as APIs aceitam a lista de hosts de um mesmo cluster já replicado em NGS_SONDA_BANCO. Use a mesma porta, certificados válidos para os nomes e um único primário com permissão de escrita. Exemplo parcial

    Host=pg1.interno,pg2.interno;Port=5432;SSL Mode=VerifyFull;Database=netgatewaysaver;Username=ngs_app

A conexão de eleição é dedicada ao endereço selecionado. Para o aplicativo Windows use o endereço estável do primário. A seleção de host não cria réplica, não promove servidores nem impede dois primários. A operação do cluster, a promoção e o isolamento do primário antigo continuam a cargo da infraestrutura. Configure monitoramento de réplicas, diferença de replay em bytes, recuperação e slots com uma conexão de leitura para cada servidor individual. Dados indisponíveis ou ocultos por falta de permissão devem ser conferidos no banco.

Com central externa o NOC consulta no PostgreSQL o resumo dos fluxos a cada atualização. A central publica em intervalos de 15 segundos com validade de 45 segundos. Há filtro individual para os 16 exportadores com maior volume e até 100 conversas por resumo. A série de 24 horas é lida do histórico persistido. O resumo contém endereços de rede e deve ser tratado como dado operacional privado.
