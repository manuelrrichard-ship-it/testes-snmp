# Etapa 17 — Qualidade, integridade e CI

## Implementado nesta etapa

- Cursor de paginação composto por `AtualizadaEmUtc` (UTC) e `Id` da ordem.
- Mesma semântica de ordenação nos repositórios em memória e JSON.
- Rejeição de cursor malformado, com limites de tamanho e validação de data/Guid.
- Controle otimista de versão: atualização com versão repetida ou obsoleta é rejeitada.
- Testes para paginação sem repetição entre páginas, cursor inválido e conflito de versão.
- Workflow CI para restore lockado, build Release, execução do harness Core e auditoria de dependências NuGet.
- Atualização da versão dos projetos para `4.1.0-preview.17`.

## Semântica de paginação

A ordenação é data de atualização decrescente e identificador crescente. O cursor representa a posição da última ordem retornada. O cursor Base64 é somente codificação e não deve ser tratado como credencial, autorização ou assinatura.

A paginação keyset reduz a instabilidade do cursor por índice/ID, mas não representa snapshot transacional entre páginas. Se uma ordem ainda não visitada for atualizada e mudar de posição durante a navegação, o consumidor deve atualizar a listagem ou aceitar a semântica de leitura eventual.

## Esteira automatizada

Arquivo: `.github/workflows/qualidade.yml`.

- Linux: restore locked, build Core Release, harness Core e auditoria de dependências transitivas.
- Windows: restore locked e build Release da solução completa, seguido de auditoria NuGet.

A auditoria bloqueia achados classificados como High/Critical no texto retornado pela CLI. Achados de severidade inferior ainda exigem triagem; não se deve interpretar a ausência de High/Critical como ausência total de vulnerabilidades.

## Limitações e bloqueadores para produção

- O repositório JSON permanece single-process e não coordena escritores em hosts diferentes.
- Não foi introduzido banco SQL nesta etapa. Banco transacional, migrações, outbox, idempotência distribuída e auditoria externa são gates futuros.
- Interface de operação de campo ainda precisa de ligação ponta a ponta e testes de UI.
- Antimalware/quarentena, criptografia e política de retenção de evidências precisam de implantação operacional.
- Adaptadores precisam de homologação por fabricante, modelo, firmware e protocolo.
- CRM, Graph/Excel, Power BI e GIS precisam de conectores reais, segredos e testes de contrato.
- Build e testes não foram executados no ambiente de geração, que não dispõe do SDK .NET. A CI precisa rodar e produzir evidências antes de qualquer release candidato.

## Critério de aceite

A Preview 17 é uma versão de desenvolvimento. Só pode avançar para release candidate depois de CI verde, revisão de segurança, testes de concorrência e recuperação, teste de backup/restauração, homologação de interface e aprovação operacional.
