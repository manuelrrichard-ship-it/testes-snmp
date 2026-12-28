# Etapa 34 — Identidade de incidentes ópticos e revisão inicial

## Alteração implementada

A chave de correlação de eventos ópticos internos passa a depender da origem, do GUID do elemento óptico e da métrica, em vez de incluir o valor da leitura na mensagem. Isso permite que variações de potência da mesma métrica sejam agrupadas no incidente ativo. Eventos syslog externos preservam a regra anterior. A chave é derivada com SHA-256.

## Limites operacionais

- O serviço registra transições confirmadas para Warning/Critical, mas ainda não conecta automaticamente o estado recuperado ao encerramento do incidente.
- Não há prova de ligação do integrador ao agendador real nem ao painel NOC.
- Não há comando de alteração BGP/MPLS ou SNMP SET nesta alteração.
- A deduplicação ainda depende da identidade da origem; aliases do mesmo equipamento precisam de normalização de inventário.
- Testes de regressão adicionados; não executados porque não há SDK dotnet neste ambiente.

## Achados para a próxima revisão

1. Persistir estado de histerese entre reinícios, com política de expiração.
2. Integrar coleta óptica real, correlação e registro em uma pipeline única com controle de concorrência e backpressure.
3. Tratar recuperação confirmada e reabertura com política explícita e trilha de auditoria.
4. Conferir autorização de operações de escrita, credenciais, TLS e superfícies de rede antes de liberar integrações externas.
5. Auditar dependências com dotnet restore --locked-mode, dotnet list package --vulnerable --include-transitive e testes em Windows/Linux/macOS conforme os projetos.
6. Verificar perfis ópticos e limites por modelo contra MIBs de fabricante e recomendações ITU-T aplicáveis; não presumir thresholds universais.
7. Validar requisitos regulatórios brasileiros aplicáveis à operação e ao tratamento de dados, sem atribuir homologação Anatel ao software.

## Princípios de produção

Leituras reais devem manter fonte, timestamp UTC, unidade, escala e identidade. Nenhuma perda óptica isolada deve disparar automaticamente reconfiguração de BGP/MPLS. Decisões de contingência precisam de confirmação da topologia, disponibilidade de caminho físico, capacidade, política e autorização do operador.
