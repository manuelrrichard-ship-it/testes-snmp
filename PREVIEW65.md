# Preview 65 — administração e histórico de planos

As revisões dos planos de POP passam a ser mantidas no PostgreSQL. Aplicar **013_historico_planos.sql** como administrador do banco depois de 012; o iniciador do PostgreSQL também incorpora esta migração. Faça backup antes de atualizar. O histórico inicia na revisão vigente, não reconstrói dados anteriores ausentes. O trigger registra publicação e histórico na mesma transação. A conta de aplicação não recebe UPDATE/DELETE no histórico; sondas não recebem acesso a ele. O administrador do banco continua responsável por backup, retenção e restauração de desastre.

## Portal e API

No portal da central, Nós de coleta → Plano distribuído → Histórico de revisões, um administrador pode listar as últimas 100 revisões, baixar uma configuração anterior ou restaurar uma delas como nova revisão. O retorno ao plano local também é uma revisão auditável. O estado da sonda continua distinguindo revisão publicada e aplicada; novas configurações ainda precisam respeitar o plano e os destinos autorizados localmente.

Rotas novas (HTTPS, chave administrativa ou token federado com perfil administrativo):
- GET /v1/planos/historico?pop=leste
- GET /v1/planos/revisao?pop=leste&revisao=2
- POST /v1/planos/restaurar com JSON {"pop":"leste","revisaoAtual":5,"revisaoOrigem":2}.

Não é permitido mudar outro POP por meio de corpo/query alterados. Administradores limitados a sensor não podem administrar planos inteiros. A restauração valida a revisão, o plano e a base atual; se outro operador publicar antes, retorna 409. O histórico guarda configuração, não credenciais; nunca insira senha no plano, use referências NGS_CRED_*. Não há exclusão via API nem retenção automática; acompanhar o tamanho do banco.

## Homologação
Em um POP de laboratório, publicar A, B, retornar a A, checar nova revisão C e sinal de aplicação. Testar conflito entre operadores, impedimento de escopo e negação da conta coletora ao SELECT do histórico. Sem execução ou compilação neste pacote.
