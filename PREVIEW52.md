# Preview 52 • Servidores remotos

## Linux sobre SSH

Adicione os sensores Linux SSH ao plano da sonda. Os comandos são fixos e realizam apenas consultas. Use uma conta de monitoramento sem privilégios administrativos, restrita ao servidor Linux conhecido, em rede de gerenciamento.

A variável da credencial contém um documento JSON com usuario, senha e chaveHost. A chaveHost é o fingerprint SHA-256 em base64, obtido por um canal confiável com o administrador do servidor antes da conexão. Aceita o formato SHA256:... mostrado pelo OpenSSH. O coletor rejeita chave diferente. Nunca registre valores de credenciais no JSON do plano. Configure o nome da variável, por exemplo NGS_CRED_LINUX, no campo credencial. O instalador da sonda inclui essa variável no cofre.

CPU (amostra de um segundo), memória, swap, tempo ligado, carga de um minuto, processos, fila de processos, ocupação de disco, inodes e estado de unidade systemd. Os sensores de disco aceitam caminho absoluto simples e o de serviço aceita nome terminado em .service. Os percentuais de df são os fornecidos pelo sistema. Dependem de Linux com /proc, awk, ps, df e, para serviço, systemd.

## Windows remoto via CIM

Execute a sonda no Windows. Configure o destino para WinRM HTTPS com certificado confiável, autenticação Negotiate e uma conta com permissões de leitura das classes consultadas. Informe o nome DNS no certificado e a porta padrão 5986. Não desabilite a verificação de certificado nem use TrustedHosts para contornar a identidade do servidor. A credencial é opcional. Se fornecida, a variável guarda JSON com usuario e senha, por exemplo uma conta de serviço do domínio. Sem variável, o processo utiliza a identidade do serviço.

CPU, memória, uptime, processos, espaço utilizado em volume, serviço, fila de CPU, fila de disco e bytes/s de leitura e gravação. Informe a letra do volume ou o nome exato do serviço quando solicitado. O processo PowerShell é iniciado com código fixo, sem passar a senha nos argumentos, e tem tempo limitado pelo motor existente. As métricas dependem das classes CIM e contadores disponíveis no Windows de destino.

As duas integrações usam os mesmos planos, políticas, dependências, histórico e alertas de POP. Consulte o inventário atualizado. A solução do Windows permanece separada do projeto móvel. Código e configurações revisados estaticamente; sem compilação e sem acessar servidores reais.
