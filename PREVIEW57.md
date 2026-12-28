# Preview 57 — Linkvia: rotas de alerta e plantão

Esta versão cumulativa usa a interface da versão enviada pelo usuário. Adiciona seleção de canais baseada em origem (POP ou endereço na central), equipe associada ao sensor distribuído, gravidade, tipo de aviso (alerta ou escalonamento), dia da semana e faixa horária. Os destinos SMTP de equipe usam o servidor, remetente e autenticação já configurados, STARTTLS e filas independentes com persistência. A central conserva a fila SMTP existente fila-sensores.json, a sonda conserva fila-smtp-pop.json. A retenção e o despacho das filas são coordenados pelo mesmo serviço. Relatórios agendados continuam no SMTP principal.

## Configuração opcional no Windows

1. Copie Exemplos/rotas-alertas.exemplo.json para um local privado, por exemplo C:\Netgatewaysaver\rotas-alertas.json.
2. Substitua todos os endereços example.invalid e equipes pela configuração real. Configure as variáveis SMTP já existentes (HOST, PORT, FROM, TO, USER e PASSWORD, todas com prefixo NGS_SMTP_). Restrinja a ACL do arquivo a administradores autorizados e à conta do serviço.
3. No PowerShell que inicia a central/sonda ou reinstala o serviço, configure:

    $env:NGS_ROTAS_ALERTAS = 'C:\Netgatewaysaver\rotas-alertas.json'

4. Reinicie o processo. Para serviço Windows, a variável deve ser capturada pelo instalador atualizado junto ao cofre local; a conta do serviço precisa ler o arquivo.

## Regras

- Ordem: a primeira regra correspondente substitui os destinos padrão. Origem e equipe são comparadas por igualdade sem distinção de maiúsculas e minúsculas. Campos omitidos não restringem o aviso.
- Severidade: Informativa (inclusive recuperação), Aviso ou Critica. Uma lista vazia aceita todas.
- Tipo: alerta, escala ou qualquer. Escalonamento requer uma política do sensor com atraso de escalada. Na ausência de rota aplicável ou plantão existente, a sonda continua procurando um destino nos próximos ciclos.
- Dias: 1 = segunda, 7 = domingo. Inicio e fim em HH:mm; iguais representam o dia inteiro. Uma faixa que atravessa a meia-noite pertence ao dia em que começou. Fuso em minutos é fixo (ex.: -180), sem ajuste automático de horário de verão.
- Canais existentes: smtp-pop (SMTP principal, inclusive na central), plantao (configurado via NGS_SMTP_ESCALA_TO), webhook, ntfy, telegram. Nomes smtp- adicionais precisam de um destino SMTP correspondente.
- Sem regra correspondente, o encaminhamento padrão anterior continua: alertas nos canais gerais, escalonamento no plantão. Destinos SMTP de equipe são associados somente por regra explícita. Sem arquivo, o comportamento padrão permanece.
- O destinatário é escolhido no momento em que cada aviso é enfileirado. Recuperação e repetições usam as regras vigentes naquele evento e podem ser encaminhadas a outro turno. A fila mantém o canal selecionado nas tentativas seguintes. Não remova o destino de uma equipe enquanto houver mensagens pendentes; grave novas regras separadamente e substitua o arquivo com o processo parado.
- A configuração inválida é rejeitada na inicialização. O arquivo é local e não exposto por API; não armazena senhas.

## Validação

Revisão estática do encadeamento entre a central, as sondas, canais de envio, variáveis do serviço Windows, filtros, arquivos de fila e cadastro de sensores. Sem compilação, teste de envio, conexão a servidores ou execução em Windows. Validação no ambiente real ainda necessária.

Sem nova migração SQL nesta etapa. Instalações que vêm da Preview 49 devem incluir a migração 012_planos.sql da Preview 54 (e migrações anteriores que ainda não tenham sido aplicadas). Faça backup primeiro.
