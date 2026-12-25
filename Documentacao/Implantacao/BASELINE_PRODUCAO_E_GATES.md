# Baseline de produção e gates de release

## Estado

Este documento define gates obrigatórios. A existência do workflow não significa que o projeto já passou por eles. O primeiro release candidato deve anexar logs completos de execução em Windows e Linux.

## Gates obrigatórios

1. Restore em modo lock (`--locked-mode`) e revisão dos arquivos `packages.lock.json`.
2. Build Release da solução completa em Windows com SDK .NET 10.0.405.
3. Execução do harness Core e testes de integração da plataforma Windows.
4. Auditoria SCA transitiva com `dotnet list package --vulnerable --include-transitive`; vulnerabilidade alta/crítica exige atualização, mitigação formal ou bloqueio do release.
5. Análise estática e revisão de segredos; nenhum segredo pode ser versionado.
6. Testes de concorrência e recuperação após falha para persistência e filas.
7. Backup e restauração testados; rollback de aplicação e esquema documentados.
8. Testes de autorização por perfil e escopo, inclusive tentativas de acesso cruzado entre clientes/ordens.
9. Testes de carga com limites de CPU, memória, conexões simultâneas, atraso de coleta e tamanho de fila definidos pelo ambiente-alvo.
10. Homologação por fabricante, modelo e firmware antes de habilitar comandos de escrita ou automação.

## Paginação e concorrência de ordens

A paginação usa chave composta por `AtualizadaEmUtc` e `Id`, ordenada por data decrescente e identificador crescente. O cursor é Base64 de um conteúdo textual validado; Base64 não é assinatura nem mecanismo de autorização. A API deve aplicar autorização independentemente do cursor.

Atualizações de ordem exigem incremento monotônico de `Versao`. O repositório em memória e o repositório JSON rejeitam versões repetidas ou obsoletas. Isso protege contra atualizações obsoletas dentro do processo; o JSON não fornece coordenação entre múltiplas instâncias ou hosts.

## Bloqueadores ainda conhecidos

- Repositório JSON é somente desenvolvimento/piloto single-process; não usar em cluster ou múltiplos escritores.
- Persistência transacional SQL, migrações, outbox e auditoria externa ainda precisam ser implementadas e homologadas.
- A interface precisa de integração ponta a ponta com serviços, estados de erro, carregamento, autorização e sincronização offline.
- Evidências precisam de quarentena/antimalware, política de retenção, ACL de armazenamento e backup protegido.
- Adaptadores de rede precisam de testes de contrato e laboratório por fabricante/modelo/firmware.
- Integrações CRM, Excel/Graph, Power BI e GIS precisam de conectores concretos, gestão de credenciais e testes de contrato.
- Segurança operacional exige gestão de segredos, TLS validado, rotação, logs centralizados e monitoramento.

## Critério para declarar produção

Não declarar produção até todos os gates estarem aprovados e assinados pelo responsável técnico, segurança, operação e dono do serviço. Um workflow verde é evidência automatizada parcial, não certificação, conformidade normativa ou pentest.
