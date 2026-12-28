# Preview 45 • Infraestrutura

Abra o editor de plano de coleta, adicione os sensores e salve o plano para a sonda. Use no Windows a conta do serviço com acesso de leitura aos recursos necessários. Os contadores de disco representam o total do host. Os indicadores de integridade contam todos os itens cujo estado é diferente de Healthy, inclusive estado desconhecido. Sem dispositivo a leitura fica indisponível. Hyper-V, replicação, SMB e Storage precisam dos respectivos módulos do Windows PowerShell. No Linux, informe md0 ou outro array ativo com mapa de membros em /proc/mdstat.

Para o vCenter, use o identificador do objeto e uma sessão válida em NGS_CRED_VCENTER. Renove a sessão quando expirar. CPU e memória indicam a configuração da VM. O datastore informa o percentual utilizado.

Para SQL Server, Oracle, MySQL e MariaDB, configure um DSN de sistema com o driver ODBC da arquitetura do serviço no Windows. Configure criptografia e verificação de certificado no driver, use conta de leitura e guarde a conexão como NGS_CRED_ODBC no ambiente privado do serviço. Exemplo com autenticação integrada em um DSN SQL Server já configurado

    DSN=MonitorSQL;Trusted_Connection=Yes;

As consultas são fixas. O tempo inclui abertura da conexão e consulta. As contagens dependem das permissões de leitura de cada visão. Em Oracle a sessão de medição também aparece. A sonda remove as demais variáveis NGS_ do processo filho. Evite intervalos curtos com muitas consultas PowerShell.

Pacote cumulativo, conferido estaticamente. Valide no ambiente de destino com as versões dos drivers, módulos e APIs utilizadas.
