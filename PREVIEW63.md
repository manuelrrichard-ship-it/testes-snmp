# Preview 63 — relatórios configuráveis e tendência de capacidade

A plataforma incorpora um editor de relatórios acessível em Rede ISP / Relatórios. Não substitui os relatórios SLA e agendas já existentes.

- Escolha origem NOC (até 12 sensores cadastrados, JSON ou PostgreSQL) ou sondas distribuídas (PostgreSQL, até 8 IDs de um POP).
- Escolha início e fim locais no formulário, convertidos para UTC, e 12, 24, 48 ou 96 faixas. Período entre 1 hora e 31 dias, sem dados futuros.
- Selecione colunas, título, exportação CSV (com proteção contra fórmulas de planilha), JSON completo e HTML imprimível. O navegador pode salvar o HTML aberto como PDF pela impressão. Salve/reimporte modelos JSON com configuração do editor. Não é necessário salvar as preferências no banco.
- Cada relatório apresenta contagem de amostras reais, primeiro/último timestamp, mínimo, máximo, média, P95 empírico interpolado, última leitura, e distribuição de médias por faixas de tempo. Dados inválidos/simulados são recusados. Para as sondas, são usadas leituras numéricas reais com estado OK, Aviso ou Crítico, não pausadas ou sem dados.
- Consultas limitadas às últimas 10 mil amostras válidas por série; o relatório sinaliza quando o teto é alcançado e não projeta tendência nessa condição. Reduza o período para melhor resolução. Faixas vazias são mantidas como indeterminadas, não zero. Faixas com dados (%) mede presença de observações nessas faixas, não SLA ou cobertura temporal real. A média/P95 é das amostras, não ponderada por duração.

## Previsão de capacidade

Ative a projeção para métricas contínuas, por exemplo uso de disco, potência, corrente, utilização de interface, CPU, temperatura e outras grandezas com limites definidos. A análise aplica regressão linear às médias das faixas observadas, com pesos iguais. Exibe variação diária, R², limite direcional e data de cruzamento quando elegível. Requer no mínimo seis faixas observadas, pelo menos 70% das faixas com dados, observações abrangendo pelo menos 60% do período, e observação próxima do fim. A data projetada requer R² >= 0,6, limite existente na direção da tendência, última leitura ainda não além do limite e horizonte menor que 90 dias ou três vezes o período observado. Para NOC, usa limite crítico ou de aviso superior/inferior atual; para sonda, limite máximo da última leitura armazenada. Sem estimativa quando dados, ajuste, horizonte ou limites forem insuficientes.

Não é modelo sazonal, não separa mudança de configuração/escala de mudança real e não calcula intervalos de confiança. Não utilize em códigos discretos de estado ou contadores cumulativos sem tratamento de taxa. Previsões são condicionais, não garantia de capacidade ou SLA; valide com a engenharia e histórico real.

## Desempenho e segurança

Consultas de relatório têm limite de duas simultâneas por processo, orçamento de 40 s no NOC e 20 s por consulta SQL distribuída. O PostgreSQL usa a tabela já existente ngs.ciclos_pop, filtros parametrizados de POP/sensor/período e limite de linhas. Séries longas ou POPs de grande porte exigem homologação de índices e custo; considere agregações futuras. O editor utiliza a sessão existente de NOC e as permissões de consulta.

Nenhuma migração SQL adicional. Sem compilação, execução do servidor, consulta de banco real ou validação visual em Windows. Foram verificados os IDs, referências, JSON e sintaxe JavaScript.
