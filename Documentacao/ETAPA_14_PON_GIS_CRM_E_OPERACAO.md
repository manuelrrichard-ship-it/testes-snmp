# Preview 14 — inventário PON, georreferenciamento e integração operacional

## Escopo implementado

- Modelos de OLT, porta PON GPON/XG-PON/XGS-PON/EPON, CTO, vínculo CTO-serviço e origem da coordenada.
- Validação de coordenadas WGS84, capacidade/ocupação da CTO e finitude das medições de potência.
- Consulta local de CTOs dentro de um retângulo geográfico, sem depender de API externa.
- Contrato de adaptador de inventário de acesso para descoberta por fabricante.
- Contrato de CRM com chave de idempotência, mapeamento de IDs externos e fila de integração.
- Exportador operacional CSV com esquema versionado, hash SHA-256 e proteção contra injeção de fórmulas. Os registros são tipados por domínio: equipamento, porta, rota, alarme, diagnóstico, tráfego, profissional, cliente, circuito, OLT, PON e CTO.
- Adaptador HTTP da Google Maps Routes API, com chave obtida por provedor externo de segredos, HTTPS fixo, timeout de 15 s, máscara explícita de campos, limite de resposta de 1 MiB e decodificação de polilinha limitada.
- Nova tela WPF “Acesso PON & GIS” com painéis de OLT/PON, CTOs, alarmes e mapa ilustrativo.

## Limites importantes

1. A tela contém uma pré-visualização ilustrativa; não é um mapa Google carregado nem está conectada a uma sessão de dados. O adaptador de rotas está implementado, mas depende de chave Maps Platform, billing, habilitação da Routes API e registro no contêiner de DI.
2. A consulta de rota viária é referência para equipe de campo. Não representa o trajeto da fibra. O traçado óptico deve vir de cadastro de cabo, caixas, emendas, dutos e evidência de campo/NMS.
3. O modelo de CTO inclui uma OLT/porta PON de origem. Redes com splitters em cascata precisam de entidade de splitter e relação N:N por ramo na etapa seguinte.
4. A descoberta de OLT e ONUs ainda é contrato de adaptador. Não há coleta SNMP/NETCONF/OMCI implementada nesta etapa. O modelo não presume OIDs Huawei/ZTE/Nokia universais.
5. A integração CRM está no nível de contrato, fila, idempotência e IDs externos. Nenhum Salesforce, HubSpot, Dynamics ou CRM nacional foi conectado porque o fornecedor, tenant, versão e campos ainda não foram especificados.
6. O Excel é suportado por CSV seguro nesta etapa. Microsoft Graph para workbooks `.xlsx` requer OAuth/Entra, OneDrive/SharePoint e configuração do tenant. Power BI precisa de workspace, semantic model e permissões. Não simular sincronização remota sem credenciais e destino configurados.
7. Dados pessoais de profissionais e clientes devem ser minimizados. A exportação deve aplicar RBAC, finalidade, retenção, base legal, trilha de auditoria e política LGPD; não exportar credenciais, tokens, dados pessoais desnecessários ou conteúdo de chamados integral.
8. Medidas ópticas de CTO dependem do ponto de medição e do instrumento. Potência de entrada/saída não é inferida pela posição geográfica nem pela potência da OLT.

## Integração de dados operacionais

O lote CSV é um formato de intercâmbio, não um banco de dados corporativo nem sincronização bidirecional. Para produção, persistir outbox, cursor de sincronização, tentativas, dead-letter, histórico de mapeamento e auditoria em armazenamento transacional. Usar GUID interno estável e chave externa por sistema. A sincronização deve ser incremental e idempotente.

## Segurança e desempenho

- Segredos não são persistidos nos modelos nem escritos em logs. A chave do Google é fornecida por `Func<CancellationToken, Task<string>>`, permitindo integrar DPAPI/Windows Credential Manager ou cofre corporativo.
- Endpoint Google é constante e HTTPS; não aceitar URL arbitrária do usuário, reduzindo risco de SSRF.
- Requisição solicita somente distância, duração e polilinha por `X-Goog-FieldMask`.
- Timeout/cancelamento e limite de payload evitam bloqueio e consumo excessivo de memória.
- Não implementar retry automático em chamada cobrada sem política de custo e idempotência.
- A coleta SNMP deve usar SNMPv3 quando suportado, concorrência limitada e intervalos de polling adequados à capacidade da OLT.

## Referências técnicas

- RFC 2863 — IF-MIB.
- RFC 3433 — Entity Sensor MIB.
- RFC 6933 — ENTITY-MIB.
- ITU-T G.984 — GPON; ITU-T G.9807.1 — XGS-PON; ITU-T G.987 — XG-PON.
- Google Maps Platform Routes API: `computeRoutes` e field masks.
- Microsoft Graph Excel API: workbooks em OneDrive/SharePoint.
- Salesforce REST API: OAuth 2.0 com External Client Apps para novas integrações.
- LGPD (Lei 13.709/2018), controles de acesso, finalidade e minimização de dados.

## Validação desta entrega

Foram adicionados três casos ao programa de testes Core: validação da CTO, seleção geográfica de CTOs e integridade da associação OLT/PON. O XAML e os projetos precisam ser compilados com .NET SDK 10.0.405 ou superior. A ausência do SDK neste ambiente impede afirmar build/testes aprovados. A tela WPF também precisa de teste visual em Windows e a API Maps de teste contratual com credencial de desenvolvimento restrita.
