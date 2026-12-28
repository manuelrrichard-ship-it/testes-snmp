# Etapa 32 — Correlação de telemetria óptica com circuitos

O serviço `CorrelacionadorDeImpactoOptico` recebe uma leitura óptica validada e os inventários de portas, conexões e enlaces. Associa o `ElementoOpticoId` à porta, identifica conexões físicas incidentes, extrai identificadores de circuito e encontra enlaces lógicos pelo mesmo identificador.

O resultado preserva medição e timestamp, portas locais e remotas, conexões, circuitos, enlaces, canais DWDM, qualidade da correlação e avisos de incerteza. A classificação **Confirmada** refere-se apenas ao vínculo topológico cadastrado, não à falha do serviço.

Não há propagação transitiva indiscriminada, alterações de rotas, SNMP SET, SSH ou provisionamento. O módulo não determina limiares ópticos: isso continua responsabilidade dos perfis de transceptor e do avaliador com histerese.

Foram adicionados dois testes no programa de testes existente. Ainda é necessário integrar este serviço ao pipeline de incidentes e à interface NOC, validar a identidade de interfaces e testar em ambiente com SDK .NET 10.
