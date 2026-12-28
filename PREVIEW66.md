# Preview 66 — provisionamento Windows e aplicativo de plantão

## Preparação do Windows
O novo `provisionar-sonda-remota.ps1` instala **uma nova sonda** em máquina Windows autorizada, usando estação administrativa Windows, domínio e WinRM HTTPS/Kerberos já configurados. Não abre portas, não muda ExecutionPolicy, não ativa WinRM, não aceita certificado inválido, não muda TrustedHosts, não transfere comandos definidos na API e não substitui uma instalação existente.

Pré-requisitos:
1. Crie no PostgreSQL o papel exclusivo ngs_pop_<pop> conforme o procedimento das sondas, com associação ngs_coletor e permissões restritas, TLS VerifyFull e migrações até 013. Disponibilize CA/arquivo de raiz confiável no destino (inclusive acesso da conta LocalService).
2. Compile/publique a sonda Windows numa pasta limpa e confiável. O código fonte não inclui os executáveis gerados.
3. Prepare um plano local autorizado de POP não local, revisado por operador, com os recursos/credenciais que poderão ser usados. Exporte uma configuração do portal se desejar usar como base; personalize para cada equipamento do POP. Use um identificador de nó único.
4. O Windows de gerenciamento deve resolver o FQDN, ter autorização administrativa no destino, Kerberos e listener WinRM HTTPS com certificado de confiança. Não desabilite validação de certificados. Restrinja a comunicação à rede de gerenciamento.

Exemplo (substitua nomes, caminhos, IP e credenciais conforme seu ambiente):
```powershell
.\provisionar-sonda-remota.ps1 -Computador 'sonda01.dominio.interno' -No 'sonda01' -Plano 'C:\NGS\plano-leste.json' -Publicacao 'C:\NGS\publish' -AlvosPermitidos '10.10.10.20','10.10.10.21' -NomesCredenciais 'NGS_CRED_ROUTER_USUARIO','NGS_CRED_ROUTER_AUTH','NGS_CRED_ROUTER_PRIV' -WhatIf
```
Retire -WhatIf após conferir. O script pede a connection string completa por prompt protegido (Host, Port, Database, Username=ngs_pop_leste, Password, SSL Mode=VerifyFull e certificado confiável). Pede também os valores das variáveis informadas. Para SNMPv2c ou Modbus/HTTP conforme o sensor, use as variáveis apropriadas ao protocolo, não necessariamente os sufixos de SNMPv3. Para Modbus, inclua NGS_MODBUS_ALVOS na lista de variáveis a informar e observe PREVIEW60.md. Valores são transportados como SecureString via sessão autenticada e usados apenas no processo remoto; o instalador existente protege o cofre com DPAPI LocalMachine e ACLs. O script não envia as credenciais ao portal, banco de planos ou arquivo ZIP. Apenas uma estação/conta administrativa deve operar o script.

Arquivos são copiados para staging restrito e conferidos por SHA256, antes de qualquer execução. Isso verifica integridade da transferência, não assinatura/publicador do binário; use uma publicação confiável. A validação `--verificar-provisionamento` abre o PostgreSQL em TLS, checa nome/perfil do usuário, associação ao grupo coletor e leitura do plano. Não grava dados. O instalador registra serviço LocalService, aplica ACLs, inicia serviço e confere seu estado. A limpeza de staging é tentada ao final. O plano distribuído fica habilitado, mas as autorizações definidas no plano local e na lista NGS_PLANO_ALVOS continuam obrigatórias.
 
## Verificar o nó
No portal da central, confira a nova entrada em Nós de coleta, último contato, titular/reserva, quantidade de sensores e revisões aplicada/disponível. Serviço "Running" não é prova de que a coleta ou o acesso aos dispositivos esteja funcionando. Teste reinício, falha de banco e troca de titular em laboratório. Se a instalação falhar parcialmente, inspecione o serviço e a pasta; não se apagam os dados automaticamente. Use a remoção/backup documentada para recuperação. Não se implementou atualização em massa automática, gerenciamento central de senhas, instalação em Linux ou acesso remoto sem WinRM/domínio.

## Aplicativo
NGS Plantão passa a consultar diretamente a central HTTPS (GET /v1/sondas), além do painel de POP existente. Marque Consultar central (v1), informe URL raiz e uma chave/token autorizado. Proteções por POP/sensor são aplicadas pelo servidor. A central é somente leitura no app, mesmo com credencial privilegiada (prefira perfil leitura). As credenciais da central nunca são salvas no cofre e a sessão encerra quando o aplicativo entra em segundo plano. O modo dedicado POP conserva o comportamento anterior de armazenamento opcional. A lista permite filtrar por POP ou sensor, destaca atraso e limita a renderização a 500 itens por vez. Para centrais grandes, use chaves restritas por POP (resposta até 2 MiB no cliente, sem paginação nesta versão). Não inclui login OIDC interativo, notificação push nativa ou gestão de incidentes nativa.

Consulte HOMOLOGACAO-MOVEL.md. Não houve execução, compilação, autenticação em servidor, acesso a dispositivos ou homologação física durante esta entrega.
