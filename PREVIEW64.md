# Preview 64 — identidade e permissões da central

A API HTTPS existente passa a aceitar access tokens OAuth 2.0 mediante introspecção RFC 7662 em um servidor de identidade HTTPS previamente configurado. Não há confiança em claims de JWT não validados. A sessão integrada Windows e as chaves locais continuam disponíveis.

## Configuração

- Copie e ajuste `Exemplos/oidc-api.exemplo.json`. Defina `NGS_API_OIDC_CONFIG` para o caminho protegido do JSON e `NGS_API_OIDC_SEGREDO` para o segredo do cliente confidencial de introspecção (não inclua no JSON nem no Git). Reinicie a central.
- Configure no IdP endpoint de introspecção, emissor, audiência exclusiva da API, cliente autorizado e escopo exclusivo. Exija HTTPS com certificado de confiança. Configure a entrega de claims para introspecção: active, iss, aud, exp, nbf opcional, client_id, token_type=Bearer, scope, sub, groups (array quando usar grupos). O IdP deve distinguir tokens de acesso de tokens de atualização/ID e não aceitar estes últimos como tokens de acesso. Sem esses campos e correspondências o acesso falha fechado.
- No Keycloak, LDAP/AD pode ser ligado por User Federation e SAML por Identity Brokering; o IdP emite o access token OAuth/OIDC para um cliente autorizado. O portal recebe o access token obtido por esse cliente. Esta versão não implementa bind LDAP, ACS SAML ou fluxo interativo de autorização OIDC nativamente; nem autenticação federada na janela desktop local. Não cole refresh/ID token. Tokens opacos de 64 caracteres hexadecimais são reservados às chaves locais e não seguem para o IdP.
- Restringir regras por um único `sub` OU `grupo` exato. Se nenhuma ou mais de uma regra casar, o acesso é negado. Use grupos exclusivos.
- `perfil`: leitura, operacao ou administracao. `pop` e `sensor` opcionais, com sensor obrigatoriamente vinculado ao POP; a ausência de ambos autoriza recursos globais conforme o perfil. O mesmo escopo pode ser adicionado aos objetos existentes em NGS_API_CHAVES (tokens estáticos). Chaves do perfil entrada exigem POP e sensor. Não é permitido ao perfil federado entrada.
- HTTPS, bind/IPs de origem explícitos e lista de acesso privada da API continuam obrigatórios. Proteja a configuração e as credenciais de serviço com ACLs. A introspecção não é armazenada em cache; indisponibilidade do IdP impede autenticação federada.

## Escopo efetivo
GET /v1/eu informa perfil e escopo. Uma chave limitada vê apenas o POP e, quando especificado, o sensor autorizado. O servidor limita sondas, série numérica, políticas, plano, SLA e relatório; acesso a visão geral global, incidentes, histórico NOC e auditoria exige autorização global nesta versão. Permissões de perfil continuam aplicáveis; operações administrativas verificam também o corpo da solicitação. A página web oculta operações incompatíveis, mas a regra de segurança está no servidor. Ainda não há RBAC por conjunto de vários POPs/sensores em uma única chave.

## Homologação sugerida
Testar em ambiente isolado token válido, expiração, emissor/audiência incorretos, escopo ausente, grupo ambíguo, perfil leitura tentando POST, POP/sensor trocado na query ou corpo, indisponibilidade do IdP e chaves antigas. Nenhum serviço real foi acessado ou compilado nesta entrega.

Referências: https://www.rfc-editor.org/rfc/rfc7662 ; https://www.keycloak.org/docs/latest/server_admin/
