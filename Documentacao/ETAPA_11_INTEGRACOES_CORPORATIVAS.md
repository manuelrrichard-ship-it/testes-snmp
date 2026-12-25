# Arquitetura de integração corporativa

## Destinos previstos

| Destino | Uso operacional | Integração indicada |
|---|---|---|
| Excel | Inventário, auditoria, análise pontual | CSV seguro na primeira fase; Microsoft Graph Workbook API na fase autenticada |
| Power BI | Painéis de disponibilidade, capacidade, alarmes, óptica e SLA | Dataset/semantic model, push/refresh conforme limites e arquitetura Microsoft vigente |
| CRM | Cliente, contrato, serviço, circuito, contato e SLA | Adaptador específico do fornecedor e mapeamento de IDs externos |
| ITSM | Incidente, problema, mudança e ordem de serviço | API do produto, webhooks e correlação por identificador de circuito/serviço |
| ERP | Ativos, custos, contratos e manutenção | Integração governada por domínio e reconciliação de IDs |
| Data Warehouse | Histórico e indicadores | Exportação incremental, esquema versionado e controle de qualidade |

## Princípios obrigatórios

- O Core não referencia SDKs de fornecedores SaaS.
- Cada conector implementa `IConectorCorporativo` e declara capacidades reais.
- OAuth 2.0 e menor privilégio; credenciais fora dos arquivos de configuração e dos logs.
- HTTPS obrigatório, validação de certificado, timeout, cancelamento, limites de payload e retry com backoff/jitter.
- Idempotência e chave de lote para evitar duplicação em reenvios.
- Versionamento de esquema e mapeamentos explícitos, com fila de erros e dead-letter quando houver processamento assíncrono.
- Exportação controlada por RBAC e auditoria; aplicar minimização de dados e LGPD.
- Separar telemetria operacional de dados pessoais/comerciais do CRM.

## Modelo de dados recomendado

A chave técnica interna deve ser GUID imutável. IDs de fabricante, NMS, CRM, ITSM e ERP devem ficar em tabela de correspondência externa com origem, sistema, validade e histórico. Não usar nome de porta, descrição de circuito ou IP como chave primária.

A sincronização deve ser incremental por `AtualizadoEmUtc` e cursor/versão do sistema de origem, com reconciliação periódica para detectar exclusões e divergências. A exportação inicial CSV é compatível com Excel e ingestão em Power BI, mas não é uma integração autenticada nem substitui as APIs oficiais.

## Notas de compatibilidade verificadas em documentação pública

- Microsoft Graph Excel trabalha com workbooks `.xlsx` em OneDrive for Business/SharePoint e usa bearer token; a documentação lista permissões como `Files.Read` e `Files.ReadWrite`. O CSV exportado nesta preview é uma ponte de intercâmbio, não o conector Graph.
- Power BI REST exige aplicativo registrado no Microsoft Entra e escopos específicos. A operação de refresh de semantic model usa `Dataset.ReadWrite.All`; a documentação informa limites por capacidade, incluindo até oito refreshes/dia em capacidade compartilhada. Portanto, não implementar refresh por evento de cada métrica; usar lotes e agenda.
- Salesforce recomenda External Client Apps para novas integrações OAuth; a documentação informa restrições à criação de Connected Apps a partir de Spring '26. O adaptador CRM deve ser escolhido somente após confirmar o produto usado pela operação.
- Cisco Optical Network Controller publica APIs REST e usa OIF T-API sobre RESTCONF; sua documentação lista inventário, topologia, serviços e métricas de desempenho para redes ópticas. Isso é uma integração de controlador de domínio, não um endpoint universal para todo equipamento Cisco.
- A documentação pública do adaptador Huawei NCE-T para Cisco Crosswork lista descoberta de ROADM, shelf, cards, portas físicas/ópticas, topologias OTS/OMS/OCH/OTU/ODU, serviços e métricas Rx/Tx de portas ópticas. A API e os campos disponíveis dependem da versão e do adaptador contratado.
- A Huawei descreve iMaster NCE-T com visualização de recursos, saúde de fibra/canal e SLA; a integração deve usar NBI suportada para a versão licenciada. Não reutilizar endpoints internos ou APIs não documentadas.
