# Preview 49 • Histórico e alertas operacionais

Em Sondas, selecione a política de um sensor. A variação compara o valor atual com a última leitura válida pela diferença absoluta. A soma considera as amostras da janela móvel de 15 a 86400 segundos, inclusive a atual. Use a soma para quantidades por intervalo, por exemplo mensagens recebidas. Somar taxas em Mbps não mede volume em bytes. Deixe o limite vazio para desativar. A regra dispara acima do limite e respeita as políticas de atraso e escalonamento.

As janelas são mantidas na memória da sonda e recomeçam após reinício, troca de líder, alteração de política, manutenção, ausência de valores, troca de unidade ou lacuna superior a 2,5 intervalos. A soma avalia também janelas parciais. O resultado é aplicado após o cálculo dos sensores compostos e fica no ciclo histórico e nos alertas.

No portal de operação, abra Histórico ao lado do sensor. Selecione uma, seis ou 24 horas e baixe a série JSON. A curva mostra a unidade mais recente, omite valores indisponíveis e destaca pontos críticos. O percentil 95 usa o posto imediatamente superior, sem interpolação. A API GET /v1/serie aceita pop, sensor e horas.

No editor de planos, a agenda de relatórios agora aceita prefixo do ID, meta de SLA e cobertura mínima. Com metas configuradas, o relatório mostra desvios de qualquer meta e disponibilidades indeterminadas entre os sensores encontrados. A agenda grava PDF, CSV e JSON e envia o resumo pelo correio configurado. Datas em UTC. Os relatórios anteriores com marcador .pronto continuam preservados. O filtro afeta novos relatórios agendados. O relatório diário bruto continua disponível.
