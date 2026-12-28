# Preview 58 — Linkvia: descoberta recorrente de rede

Continuação cumulativa, preservando as alterações visuais do ZIP fornecido. A descoberta de hosts pode ser programada separadamente em cada nó autorizado, central NOC ou sonda Windows/Linux. Não altera o cadastro ou plano automaticamente.

## Configuração

1. Copie Exemplos/descoberta-redes.exemplo.json para um arquivo local protegido por ACL, por exemplo C:\Netgatewaysaver\descoberta-redes.json.
2. Substitua as redes do exemplo pelas sub-redes sob sua administração e os intervalos desejados. Apenas IPv4 privado RFC 1918, prefixos /24 a /32, de 1 a 16 entradas e intervalos de 15 minutos a 7 dias. Porta TCP opcional; null executa ICMP apenas.
3. Configure no PowerShell antes de iniciar ou reinstalar o serviço Windows:

    $env:NGS_DESCOBERTA_REDES = 'C:\Netgatewaysaver\descoberta-redes.json'

4. Reinicie o processo. A conta de serviço precisa ter permissão de leitura e o diretório de dados precisa estar protegido. Sem a variável, nenhuma descoberta recorrente é iniciada. A opção --uma-vez da sonda não inicia o agendador.

## Funcionamento

- O agendador executa apenas as redes explicitamente cadastradas, com até 16 hosts simultâneos e no máximo uma descoberta por processo. O nó responsável usa sua própria interface de rede. Configure a agenda num único nó por rede se quiser evitar sondagens duplicadas, inclusive em implantações com nó reserva.
- São medidos ICMP e, opcionalmente, a abertura de uma única porta TCP. Não há tentativa de autenticar em equipamentos descobertos nem sondagem de portas adicionais. O prazo de cada sub-rede é de até 90 segundos; uma falha é registrada sem apagar a última leitura válida.
- É mantido o último inventário por rede/porta no arquivo descoberta-rede.json do diretório de dados do processo, atualizado por substituição de arquivo. O primeiro resultado apresenta todos os hosts que responderam como novos; em seguida há a comparação com a leitura bem-sucedida anterior para mostrar os endereços novos e ausentes. Ausente significa sem resposta naquele ciclo, não que o equipamento foi necessariamente removido.
- No editor de plano do NOC, use Consultar descoberta agendada para o resultado do NOC local, ou copie de forma autorizada o arquivo da sonda e use Importar descoberta de sonda. Escolha uma rede, confira a data e aprove a inclusão dos IPs. O editor continua sujeito ao limite de 256 equipamentos e à validação final do plano. O envio de um plano para a sonda depende da configuração habilitada da Preview 54 e da lista de alvos autorizados.
- A central NOC fornece o resultado local pela rota autenticada GET /api/descoberta-agendada, dentro da infraestrutura de sessão já existente. O arquivo de descoberta da sonda não é publicado remotamente por padrão.
- A descoberta recorrente não pressupõe suporte SNMP, modelo do fabricante ou função do equipamento. A identificação e instrumentação são etapas distintas.

## Verificação

Revisão estática das referências, rotas, JSON, inicialização e cancelamento do serviço, validação de redes permitidas, limite de importação e preservação dos estilos. Sem compilação, varredura ou testes de execução. A configuração do Windows Service e os tempos de coleta precisam ser verificados em ambiente real.

Sem nova migração SQL nesta etapa. Se atualizar desde a versão 49, faça backup e aplique a migração 012_planos.sql (e as anteriores ainda pendentes) antes de usar a distribuição de planos.
