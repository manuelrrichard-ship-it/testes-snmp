# Preview 13 — alarmes ópticos com histerese

## Objetivo

Reduzir alarmes oscilantes e falsos clears na telemetria óptica, sem introduzir limites universais ou transformar uma amostra isolada em diagnóstico definitivo.

## Implementação

- `PoliticaDeAlarmeOptico` combina os limites de engenharia do perfil com histerese, número de amostras para ativação/limpeza e intervalo máximo entre amostras.
- `AvaliadorDeAlarmesOpticos` mantém estado por elemento óptico e métrica, com sincronização para chamadas concorrentes.
- A ativação e a limpeza são confirmadas separadamente por amostras consecutivas.
- A histerese mantém o alarme ativo até que o valor ultrapasse a banda de retorno configurada.
- Amostras repetidas/fora de ordem não regridem o estado. Leitura inválida não pode limpar alarme existente.
- Lacunas maiores que o intervalo configurado reiniciam a sequência de confirmação.

## Regras de engenharia

Os limites precisam ser definidos pelo perfil exato do transceptor/transponder e pelo projeto óptico: fabricante, part number, comprimento de onda, taxa, modulação, FEC, alcance, potência de lançamento, sensibilidade, overload e orçamento óptico. OSNR, BER e Q-factor dependem da tecnologia e do ponto de medição. Não usar limites genéricos para declarar falha.

A histerese é expressa na mesma unidade da métrica. Para potência em dBm, a diferença é em dB; não converter dBm em mW sem uma transformação explícita e documentada.

## Segurança e desempenho

O avaliador não executa alterações no equipamento. O estado é mantido em memória e por processo; produção exige persistência transacional, retenção, particionamento por elemento/métrica e controle de crescimento. O lock é curto e protege somente a atualização do estado. Não armazenar credenciais ou dados pessoais em eventos de alarme.

## Testes adicionados

- Duas amostras consecutivas ativam aviso; uma amostra isolada não.
- Histerese impede limpeza prematura.
- Limpeza exige confirmação independente.
- Amostra atrasada não reabre alarme já limpo.

## Referências técnicas

- ITU-T G.697 — Optical monitoring for DWDM systems.
- ITU-T G.798 — Characteristics of optical transport network hierarchy equipment functional blocks.
- ITU-T G.709 — Interfaces for the optical transport network.
- RFC 3433 — Entity Sensor MIB.
- RFC 6933 — Entity MIB (Version 4).
- RFC 2863 — The Interfaces Group MIB.

A interpretação de limites deve ser validada com a versão vigente das recomendações e a documentação oficial do fabricante para o modelo e release implantados.
