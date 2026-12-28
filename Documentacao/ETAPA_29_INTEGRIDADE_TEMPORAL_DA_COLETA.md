# Etapa 29 — Integridade temporal da coleta de interfaces

## Problema corrigido

O calculador de taxa aceitava uma leitura com timestamp igual ou anterior ao baseline e a gravava como novo estado. Uma resposta SNMP atrasada podia, portanto, substituir uma coleta mais recente e distorcer o delta da próxima execução.

## Comportamento após a correção

- Timestamp igual ao baseline: leitura repetida descartada, sem mutação.
- Timestamp anterior ao baseline: leitura atrasada descartada, sem mutação e com aviso operacional.
- Intervalo positivo dentro da janela: calcula o delta e avança o baseline.
- Intervalo positivo acima da janela máxima: descarta o delta, avança o baseline para a coleta cronologicamente mais recente e registra aviso.
- Reset de contador e mudança de `ifCounterDiscontinuityTime`: preservam as regras anteriores de descarte e aviso.

## Por que avançar o baseline após intervalo excessivo

A coleta é cronologicamente mais nova, mas o delta não é confiável dentro da política atual. Descartar o delta e avançar o baseline permite retomar a medição no próximo ciclo sem manter um baseline indefinidamente antigo. Para Counter32, a validação de ambiguidade de wrap continua obrigatória.

## Teste de regressão

O teste injeta uma amostra inicial, uma repetida, uma atrasada e uma coleta posterior. O resultado esperado é calculado exclusivamente a partir da amostra inicial e da coleta posterior. Assim, o teste detecta tanto regressão do baseline quanto geração indevida de taxa.

## Limites desta validação

A alteração foi revisada estaticamente. O ambiente de preparação não possui `dotnet`; portanto, restore, build, execução do harness e NuGet Audit precisam ser executados no ambiente Windows/.NET 10 do projeto. Nenhuma homologação com equipamento real é declarada.
