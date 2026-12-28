# Preview 72 — atualização assistida e sequencial das sondas

Novo script atualizar-sondas-remotas.ps1 para substituir publicação de serviços Windows NetgatewaysaverSonda já instalados pelo procedimento oficial, sem remover serviço, sem transferir segredos ou modificar plano e Dados. Apenas sondas remotas com conta PostgreSQL exclusiva do POP e TLS VerifyFull, não central local. Usa WinRM HTTPS + Kerberos e operador administrativo autorizado, como Preview66. Não habilita WinRM, não altera regras de firewall, ExecutionPolicy, TrustedHosts ou certificados. Não executa comandos recebidos pela API. 

## Pré-requisitos
- Atualize primeiro o esquema PostgreSQL (até 013 da Preview65), faça backup independente de dados e código, prepare janela de manutenção. O script não migra banco nem aplica downgrade.
- Prepare uma publicação Windows limpa, compilada por você em origem confiável; mantenha os instaladores e a versão antiga. SHA256 confere transferência/instalação, não assinatura de editor.
- Cadastre nós com identificadores únicos. O sinal precisa estar atual e o plano aceito antes da atualização. Reserve sondas redundantes em cada POP.
- Execute primeiro nas reservas. O script verifica que uma reserva possui exatamente um titular recente. Titular é bloqueado por padrão; -PermitirTitular exige pelo menos uma reserva recente com revisão aceita. Isso reduz risco, não garante ausência de interrupção (o failover pode levar tempo e a reserva pode falhar durante a operação).
- Para POP sem reserva, use procedimento manual aprovado em janela de manutenção; o script não libera parada desassistida.

Exemplo (ajustar FQDN, caminho da publicação e versão):
```powershell
.\atualizar-sondas-remotas.ps1 -Computadores 'reserva.leste.exemplo.interno' -Publicacao 'C:\NGS\publish' -VersaoEsperada '4.1.0-preview.72' -WhatIf
```
Retire -WhatIf após validação. Opcionalmente informe até 16 FQDNs distintos na ordem desejada, com confirmação por nó. Para titular, use -PermitirTitular somente depois de verificar a reserva atualizada em operação. Não execute dois lotes no mesmo POP ao mesmo tempo. A operação segue uma de cada vez e interrompe no primeiro erro.

## O que verifica
1. Transferência para staging protegido e hashes SHA256; nova versão informada pelo binário.
2. Compatibilidade do plano local por --verificar.
3. Sinal real do nó e da redundância no PostgreSQL (novo comando --estado-instalacao, somente Windows, lê o próprio cofre DPAPI local dentro do processo e retorna apenas metadados do nó por consulta parametrizada, sem expor conexão ou senhas). Nenhuma senha é transferida ao operador.
4. Backup da publicação anterior e conferência de hashes, preservação de plano.json, segredos.dpapi e Dados.
5. Parada controlada, substituição, verificação dos hashes e início do serviço.
6. Confirma novo sinal, versão e revisão de plano aceitas. Em caso de falha após iniciar a parada, tenta restaurar os executáveis anteriores, iniciar e confirmar o sinal antigo. Se não confirmar, interrompe o lote e aponta o backup para recuperação manual.

Staging e backup são preservados em Program Files\NGS-Atualizacao-* para permitir revisão/recuperação independente. Não apague a pasta Dados. Se sessão WinRM cair, houver pane ou falha de energia, a reversão automática não é garantida; verifique estado e restaure manualmente em manutenção com os backups. O estado de serviço e sinal do PostgreSQL não confirmam todos os sensores/equipamentos reais. Não há atualização sem supervisão, agendamento automático de versão no servidor ou cofre central de segredos. Testar em dois Windows de laboratório, inclusive falha de inicialização, hash divergente e perda de contato do banco. Não foi executado PowerShell remoto, compilação ou teste com banco nesta entrega.
