# Preview 71 — PDF configurável nativo

No editor de relatórios do NOC, escolha os sensores/POP e o período, selecione colunas e personalize o layout PDF: título, organização, nota curta, A4 retrato/paisagem, cabeçalho azul/verde/grafite e blocos escolhidos em ordem de resumo, gráficos ou tabelas primeiro.

O servidor consulta novamente o histórico real com os parâmetros atuais. Não aceita valores operacionais fornecidos pelo navegador. Gera PDF 1.4 diretamente (sem biblioteca nova, sem conversor externo e sem impressão do navegador). Download por POST /api/relatorio-pdf com {"layout":{...},"noc":{...}} ou {"layout":{...},"pop":{...}}; exigida a permissão de consulta de monitoramento do NOC. Pode haver diferença de dados em relação a uma consulta anterior se o período incluir coletas que chegaram depois. A exportação anterior HTML/CSV/JSON continua.

Os blocos oferecem resumo com colunas selecionadas, gráfico vetorial de médias históricas sem interligar lacunas, tabela histórica e projeção sazonal quando solicitada. Inclusão de informações de truncamento, cobertura e previsões condicionais. Modelos JSON incluem o layout, importação de modelos antigos mantida. Limites: 160 páginas e 2 MiB; texto longo é abreviado nas células e a fonte Courier/WinAnsi permite português e caracteres latinos básicos, substituindo caracteres fora de Latin-1. Não implementa editor livre por arrastar e soltar, PDF assinado ou PDF/A. Reconsulte o relatório para gerar outro layout; não carrega imagens de sites externos.

Sem migração de banco ou compilação. Testar visualização PDF em Windows, retrato/paisagem, ausência de dados, caracteres acentuados, múltiplos sensores, lacunas, limites, exportação e importação do modelo. O PDF não é evidência contratual de SLA por si só.
