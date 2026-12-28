# Preview 53 • Aplicações e serviços autenticados

Todos os tipos abaixo estão no editor de plano, no validador e no coletor de sondas.

| Família | Medições | Configuração |
|---|---|---|
| IMAPS | Tempo de login, mensagens da INBOX, não lidas | TLS implícito, porta 993, usuário em Campo e variável de senha |
| POP3S | Tempo de login, quantidade e tamanho em bytes | TLS implícito, porta 995, USER/PASS e STAT |
| LDAPS | Bind LDAPv3 e consulta da RootDSE | Porta 636, certificado confiável, DN e variável de senha opcionais em servidor que permite consulta anônima |
| Redis TLS | Tempo até PING e número de chaves do banco 0 | Porta configurável, TLS, credencial ACL opcional |
| RabbitMQ | Mensagens prontas, não confirmadas e consumidores | URL HTTPS de uma fila da API de administração, com variável JSON contendo usuario e senha |
| Elasticsearch | Saúde, número de nós e shards não alocados | URL HTTPS /_cluster/health, token Bearer opcional. Saúde verde=2, amarela=1, vermelha=0; configure mínimo 2 para alertar também em amarelo. |
| NATS | Conexões, inscrições e memória | Endpoint HTTPS /varz ou gateway HTTPS autenticado, Bearer opcional |
| Docker | Contêineres em execução, parados e imagens | Endpoint HTTPS /info de gateway de leitura já autenticado, Bearer opcional. Não exponha o socket Docker. |

A sonda aceita certificados válidos para cada nome e usa credenciais armazenadas por variável. Use usuários de leitura e endpoints em rede de gerenciamento. Os comandos de e-mail não abrem, alteram, removem ou enviam mensagens. O login de e-mail depende de o servidor aceitar a autenticação indicada. O bind LDAP nunca usa senha em LDAP sem TLS. Não há busca arbitrária, alterações no diretório ou acompanhamento automático de referrals. A consulta Redis não enumera chaves nem modifica valores. APIs com mTLS, credenciais rotativas ou OAuth próprios precisam de um gateway administrado ou futuras integrações específicas.

A revisão estática confirmou o encaixe dos identificadores de sensores no plano, validação e coletor. Não foram realizadas compilações ou conexões com servidores.
