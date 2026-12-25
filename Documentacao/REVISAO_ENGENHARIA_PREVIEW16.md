# Revisão de Engenharia — Netgatewaysaver 4.1.0-preview.16

## 1. Objetivo e escopo

Esta revisão estabelece uma linha de base de qualidade para a plataforma integrada: inventário físico e lógico, interfaces, rotas, BGP/OSPF, DWDM, PON/OLT, alarmes, diagnósticos, telemetria, integrações corporativas e ordens de serviço de campo.

A revisão foi feita sobre o código-fonte e a estrutura da Preview 15, seguida das correções registradas na Preview 16. Foram inventariados os projetos, arquivos C#, arquivos de projeto, XAML, dependências declaradas e os fluxos de ordens de serviço, persistência JSON, evidências e adaptador SNMPv3 genérico. Não equivale a certificação, pentest, auditoria formal independente ou validação de laboratório.

## 2. Correções aplicadas

1. O construtor que permite injetar uma autorização simulada no serviço de ordens deixou de ser API pública e passou a ser interno, acessível ao assembly de testes. Em produção, permanece o construtor que exige sessão autenticada e compara ID, nome de usuário e perfil do ator.
2. O registro direto de metadados de evidência deixou de ser API pública. O fluxo público de anexos passa pelo armazenador que valida extensão, MIME declarado, assinatura inicial, tamanho máximo e SHA-256.
3. Medições e evidências vinculadas a uma execução agora verificam que essa execução pertence à mesma ordem de serviço. Isso evita associação cruzada entre ordens distintas.
4. Campos opcionais de identificação do instrumento e observação da medição recebem validação de tamanho e caracteres de controle.
5. Eventos do fluxo de campo passam a utilizar o `TimeProvider` injetado, evitando misturar relógio real e relógio de teste.
6. O arquivo temporário do repositório JSON usa nome aleatório e `FileMode.CreateNew`, reduzindo colisões e risco de um temporário pré-criado ser sobrescrito.
7. Foi adicionado teste automatizado para vínculo cruzado entre ordens e rejeição de valor de medição não finito.

## 3. Arquitetura e integridade entre domínios

O núcleo deve manter identificadores estáveis para equipamento, interface/porta, circuito, cliente, enlace físico, canal DWDM, OLT, porta PON, CTO e ordem de serviço. Integrações externas devem preservar o identificador interno e manter mapeamento separado de IDs externos.

Regras de correlação recomendadas:

- Uma porta física pode suportar mais de um serviço lógico; não assumir relação 1:1.
- Um circuito pode atravessar múltiplos enlaces, equipamentos e tecnologias.
- Um canal DWDM deve ser correlacionado ao caminho óptico por inventário e medições, não apenas pelo nome do equipamento.
- Uma ONU/ONT deve ser associada à OLT, slot/porta PON e CTO conforme a topologia real; CTO pode ter derivações e splitters em cascata.
- Alarmes devem guardar origem, objeto afetado, timestamp da fonte, timestamp de ingestão, severidade, estado, correlação e evidência.
- A ordem de serviço deve referenciar os objetos existentes; não deve criar cópias inconsistentes de inventário.

A Preview 16 ainda não conclui a unificação de todos os domínios num único modelo persistente. Os contratos e os modelos já existentes precisam ser ligados por serviços de aplicação e repositórios transacionais.

## 4. Segurança — controles e riscos remanescentes

### Controles presentes nos fluxos revisados

- Autorização por permissão e escopo no serviço de ordens.
- Comparação entre ator informado e sessão autenticada no construtor público de produção.
- Separação entre execução pelo técnico e validação pelo NOC/supervisor.
- Limites de tamanho e validação de conteúdo em anexos.
- Hash SHA-256 de evidências para verificação de integridade.
- Identificadores aleatórios de arquivos armazenados e validação contra traversal.
- Escrita temporária exclusiva e substituição do arquivo JSON após gravação.
- Proteção contra fórmulas em CSV no exportador operacional.
- Segredos de API do adaptador Google Maps obtidos por provedor externo, não embutidos no código.

### Riscos que impedem classificar a plataforma como pronta para produção

| Risco | Impacto | Tratamento necessário |
|---|---|---|
| Persistência JSON sem transação multiusuário | Perda/concorrência de atualizações | Migrar para PostgreSQL/SQL Server com transações, controle de versão e outbox |
| Dados locais sem criptografia/gestão de chaves | Exposição de dados operacionais e pessoais | Criptografia em repouso, ACLs, gestão de segredos e backup protegido |
| Evidências sem antimalware/isolamento de conteúdo | Arquivo malicioso ou conteúdo ativo | Quarentena, antivírus, armazenamento fora da raiz pública e política de retenção |
| Adaptadores de fabricantes ainda não homologados | Coleta incorreta ou indisponibilidade | Matriz modelo/firmware/protocolo, laboratório e testes de regressão |
| Auditoria não inviolável | Contestação ou alteração privilegiada | Log append-only externo, assinatura/encadeamento de hashes e retenção |
| UI de campo ainda não conectada integralmente | Operação incompleta | ViewModels, validação visual, estados de carregamento/erro e testes de UI |
| Segredos e certificados sem cofre corporativo integrado | Comprometimento de credenciais | Secret store, rotação, mínimo privilégio e TLS validado |

SHA-256 comprova igualdade do conteúdo em verificações posteriores, mas sozinho não prova autoria nem torna o armazenamento inviolável.

## 5. Engenharia de redes e normas de referência

A implementação e homologação devem manter rastreabilidade com as versões aplicáveis das seguintes referências (verificar edição vigente antes de cada release):

- RFC 3411–3418: arquitetura e operações SNMPv3; RFC 3826: AES para SNMP; RFC 7860: HMAC-SHA-2 para SNMP.
- RFC 2863: IF-MIB; RFC 6933: ENTITY-MIB; RFC 3433: Entity Sensor MIB.
- RFC 4271: BGP-4; RFC 2328: OSPFv2; RFC 5340: OSPFv3; RFC 5880: BFD.
- RFC 8341: NETCONF Access Control Model; RFC 6241: NETCONF; RFC 8040: RESTCONF; RFC 7950: YANG 1.1.
- ITU-T G.694.1: grade espectral DWDM; ITU-T G.984: GPON; ITU-T G.987: XG-PON; ITU-T G.9807.1: XGS-PON.
- ISO/IEC 25010: modelo de qualidade de produto; ISO/IEC/IEEE 12207: ciclo de vida de software; ISO/IEC/IEEE 29119: testes; ISO/IEC 27001/27002: gestão e controles de segurança.

Essas referências são base de engenharia, não declaração de conformidade automática. A conformidade depende de requisitos, implementação, evidências e auditoria aplicáveis.

## 6. Qualidade de software e critérios de aceite

Cada módulo novo deve entregar:

- Contratos explícitos, entradas/saídas tipadas e erros classificados.
- Validação de limites, unidades, timestamps, valores finitos e dados ausentes.
- Cancelamento e timeout em I/O de rede; limites de payload e paginação.
- Logs estruturados com correlation ID, sem senhas, tokens, chaves ou dados pessoais desnecessários.
- Testes unitários de caminho feliz, limites, dados inválidos, falhas, concorrência e autorização.
- Testes de integração com simuladores/laboratório e firmware identificados.
- Documentação de operação, recuperação, backup, atualização e rollback.
- Métricas de latência, taxa de erro, uso de memória/CPU, filas e atraso de coleta.

Critérios de qualidade transversais: análise estática sem erros críticos; dependências restauradas em modo lock; auditoria de vulnerabilidades sem CVEs altas/críticas sem tratamento; build Release; testes automatizados; teste de UI; e validação de interoperabilidade por fabricante/modelo/firmware.

## 7. Performance e resiliência

- Preferir polling escalonado e adaptativo, com limites de concorrência por equipamento e por site.
- Usar GETBULK quando suportado, respeitando limites de resposta e agentes instáveis.
- Aplicar backoff exponencial com jitter, circuit breaker e cooldown por destino; não repetir operações não idempotentes cegamente.
- Manter coleta e UI desacopladas; atualização visual por lotes e retenção limitada de séries em memória.
- Evitar varreduras completas repetidas; usar delta, cache com TTL e descoberta sob demanda.
- Monitorar perda de coleta, idade do último dado, filas, descartes e tempo de processamento.
- Nunca interpretar ausência de resposta como confirmação de falha física sem correlação adicional.

## 8. Interface e experiência operacional

A interface final deve oferecer visão de NOC com hierarquia visual consistente: severidade e estado primeiro; identificação do ativo; impacto em clientes/circuitos; medições e tendência; ações disponíveis conforme permissão. Usar contraste suficiente, tipografia legível, unidades explícitas, estados vazios/erro/carregamento e navegação por teclado.

A tela de campo precisa funcionar em ambiente de conectividade limitada: rascunho local protegido, fila de sincronização, confirmação de envio, prevenção de duplicidade por chave idempotente e indicação clara de conflito. Não considerar uma tela ilustrativa ou grade sem binding como funcionalidade operacional concluída.

## 9. Evidência de validação desta entrega

- Arquivos XAML, projetos e configurações XML: parse estrutural realizado sem erros.
- Versões dos seis projetos de produção: atualizadas para `4.1.0-preview.16`.
- Integridade do ZIP: deve ser conferida após empacotamento.
- Compilação, restore, testes, auditoria NuGet/SCA e execução visual: não executados neste ambiente, pois o SDK .NET não está disponível.
- Foi incluído `verificar-qualidade-preview16.ps1` para executar restore lockado, build Release, testes Core/Windows e auditoria de pacotes em ambiente Windows com SDK .NET 10.

Não declarar build aprovado, testes aprovados ou ausência de vulnerabilidades até guardar a saída real dessas etapas.

## 10. Próximas prioridades

1. Rodar a validação completa em Windows e corrigir todos os erros e avisos relevantes.
2. Migrar persistência para banco transacional e implantar outbox, auditoria append-only e idempotência.
3. Conectar UI Avalonia aos serviços de inventário, alarmes e ordens de campo.
4. Implementar adaptadores em matriz por fabricante/modelo/firmware, começando pelos equipamentos disponíveis em laboratório.
5. Integrar telemetria DWDM, OLT/ONU, PON/CTO e circuito por identificadores comuns.
6. Adicionar conectores corporativos reais e testes de contrato para CRM, planilhas, BI e GIS.
7. Executar análise SAST, SCA, DAST e teste de penetração antes de produção.
