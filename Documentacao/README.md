# Documentação técnica Netgatewaysaver

## Manuais anteriores

| Documento | Conteúdo |
|---|---|
| `Manuais/01_Seguranca_e_Controles.docx` | Modelo de ameaça ISP, autenticação, SNMPv3, RBAC e auditoria da versão anterior. |
| `Manuais/02_Arquitetura_e_Programacao.docx` | Arquitetura MVVM e decisões da versão anterior. |
| `Manuais/03_Bibliotecas_e_Imports.docx` | Dependências e namespaces da versão anterior. |
| `Manuais/04_Implementacao_SNMPv3_RBAC.docx` | Implementação SNMPv3/RBAC integrada. |

## Manuais novos — preview 4.1.0

| Documento | Conteúdo |
|---|---|
| `Manuais/05_Revisao_Arquitetural_e_Portabilidade.docx` | Estado real da base, separação Core/host, matriz de plataformas e decisões. |
| `Manuais/06_Normas_RFC_Seguranca_e_Vulnerabilidades_2026.docx` | RFCs, NIST, OWASP, CISA, advisories e processo de vulnerabilidades. |
| `Manuais/07_Desempenho_Processamento_e_Hardware.docx` | Hardware x64/ARM64, concorrência, buffers, métricas e benchmark. |
| `Manuais/08_Classes_Funcoes_e_Responsabilidades.docx` | Catálogo de tipos e fronteiras de responsabilidade da base. |
| `Manuais/09_Matriz_de_Testes_Riscos_e_Plano_de_Liberacao.docx` | Estado das validações, matriz de teste, riscos e critérios de release. |
| `Manuais/10_Implementacao_Core_Avalonia_Captura_e_DNS.docx` | Consolidação de arquitetura, decisões aplicadas, classes, captura unificada, cache DNS, RFCs e gates. |
| `Manuais/11_Normalizacao_DLT_e_Validacao_de_Captura.docx` | Normalização de Ethernet, Linux Cooked, raw IP e loopback; limites, metadados sintéticos, testes e critérios de homologação. |
| `Manuais/12_Registro_de_Validacao_da_Preview.docx` | Estado da entrega, verificações estruturais realizadas, gates não executados e comandos de validação por sistema. |
| `Manuais/13_Simulador_de_Contingencia_ISP.docx` | Simulação de falha OSPF, correlação BGP e limites da análise de contingência. |
| `Manuais/14_Camada_Fisica_Integracoes.docx` | Inventário de portas, análise de falha física, DWDM, exportação e arquitetura de integrações corporativas. |

## Registros editáveis

- `REVISAO_ENGENHARIA_2026-12-13.md` — resumo da revisão.
- `ARQUITETURA_MULTIPLATAFORMA.md` — arquitetura e providers.
- `REGISTRO_DE_DECISOES.md` — decisões com estado.
- `MATRIZ_RFC_SEGURANCA_2026.md` — normas e referências de segurança.
- `PLANO_VALIDACAO_PORTABILIDADE.md` — gates e comandos de teste.
- `MATRIZ_RFC_SEGURANCA_2026.md` — RFCs, advisories e fontes primárias consultadas.
- Os arquivos `REVISAO_SEGURANCA.md`, `ARQUITETURA_E_DECISOES.md`, `BIBLIOTECAS_E_IMPORTS.md` e `INVENTARIO_USINGS.md` preservam relatórios e inventários anteriores; consulte os novos manuais para as decisões da preview 4.1.0.

**Nota:** os manuais 01–04 descrevem os módulos de segurança, arquitetura, bibliotecas e SNMPv3/RBAC que foram preservados. Para o estado atual da preview 4.1.0-preview.20, leia-os em conjunto com os manuais 05–15, que registram a evolução multiplataforma e as validações ainda pendentes.

- `ETAPA_10_SIMULADOR_CONTINGENCIA.md` — simulação de falha de enlace, limites operacionais, RFCs, segurança e próximos gates.

- `ETAPA_11_CONTINGENCIA_FISICA_INTEGRACOES.md` — inventário de portas, conexões físicas, correlação de falhas e contratos de integração.
- `ETAPA_11_INTEGRACOES_CORPORATIVAS.md` — arquitetura de integração com Excel, Power BI, CRM, ERP, ITSM e Data Warehouse.

- Etapa 13 — alarmes ópticos com histerese e confirmação de amostras: `ETAPA_13_ALARMES_OPTICOS_COM_HISTERESE.md`.

- `ETAPA_19_CATALOGO_SENSORES_E_AGENDADOR.md` — catálogo de sensores, limites, histórico JSON e agendamento.
- `ETAPA_20_SYSLOG_EVENTOS_E_REGRAS.md` — parser RFC 5424/RFC 3164, receptor UDP com allowlist, regras e persistência de eventos.
