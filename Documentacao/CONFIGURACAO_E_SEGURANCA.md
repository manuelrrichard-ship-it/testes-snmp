# Configuração e segurança

## Pré-requisitos operacionais

- Configure conectividade IP, DNS, rotas e regras de firewall apenas para os destinos necessários.
- Use contas individuais com privilégios mínimos para leitura e administração.
- Prefira SNMPv3 com autenticação e privacidade; evite comunidades SNMP compartilhadas.
- Restrinja SSH, APIs e integrações de gerenciamento a redes administrativas.
- Defina intervalos de coleta, timeouts e limites de concorrência adequados ao ambiente.
- Proteja arquivos JSON de configuração e persistência com permissões do sistema operacional e cópias de segurança.

## Credenciais e dados

Não publique arquivos contendo credenciais, tokens, chaves privadas, comunidades SNMP ou dados operacionais sensíveis. Use armazenamento protegido de segredos quando disponível e rotacione credenciais comprometidas. Antes de publicar uma cópia, revise arquivos de configuração e o histórico do repositório.

## Operação de contingência

Valide dependências físicas e lógicas, políticas de roteamento, impacto de alterações e procedimentos de reversão. Não habilite ações automáticas sobre equipamentos em produção sem homologação e controle de acesso.

## Validação no ambiente

A versão é uma prévia de código-fonte. O administrador deve verificar compatibilidade com o sistema operacional, dependências, permissões, fabricantes, versões de firmware e protocolos antes de implantar.
