# Validação da Preview 41

Esta validação utilizou Linux x64, SDK .NET 10.0.405, PostgreSQL 17.12 local descartável e PowerShell 7.6.5. Os projetos foram restaurados com dependências travadas e compilados a partir de uma cópia extraída do ZIP de trabalho. As máquinas e os equipamentos do usuário não foram acessados.

| Verificação | Resultado |
|---|---|
| Solução com 11 projetos em Release | 0 erros e 1.790 avisos de análise e estilo. Nenhum aviso de compilador CS |
| Testes gerais | 11 de 11 |
| Testes do núcleo | 115 de 115 |
| Integração PostgreSQL, central e API | 44 de 44 |
| Migrações 003 a 008 e controle de acesso | Aplicação repetida em banco novo. O teste de permissões confirmou isolamento entre dois POPs e acesso somente de leitura para o painel |
| Auditoria NuGet direta e transitiva dos 11 projetos | Nenhum pacote sinalizado pelas fontes da consulta |
| PowerShell | Análise sintática dos três scripts, execução dos modos Verificar, Local e UmaVez em Linux com conexão de teste |
| NOC em Chromium | Consulta de seis medições, edição e download de plano com três sensores manuais, filtro, modo TV, alteração de capacidade e simulação da perda de um cliente |
| Painel de plantão em Chromium com tela de 390 × 844 | Seis sensores, filtro, saída, chave inválida recusada, rejeição de escrita e de parâmetros na URL, ausência de sessão salva pelo aplicativo |
| Sonda sem janela e PostgreSQL | Dois processos com o mesmo POP, um escritor por vez, reserva assumiu após a saída do titular. Seis leituras por ciclo e PDF reconhecido pelo leitor local |

Os 170 testes automatizados das três suítes incluem dependências, rejeição de plano inválido, SIP com validação de Call-ID em loopback, cobertura e tendência, perda de contato com recuperação pela reserva, risco compartilhado, medição vencida e limite de folga. Os testes HTTP e de permissões usam um banco dedicado. O teste de isolamento adicional em SQL executa uma transação revertida. O fluxo de CI está em .github/workflows/ci-core.yml.

## Limites da validação

- A compilação inclui o destino Windows. A interface WPF, a criação de tarefas no logon, o cofre DPAPI, os comandos CIM e o início conjunto via Docker Desktop aguardam execução real no Windows.
- O teste de reserva observou o término de um processo com o PostgreSQL disponível. O ensaio não cobre partição de rede, falha do banco nem carga de produção.
- O PDF foi aberto em laboratório. A conferência de um dia completo depende de coleta real. Testes de tendência e ruptura usam séries e topologias controladas.
- A página de celular foi exercitada com certificado de laboratório em loopback. Não houve publicação externa, envio de Telegram ou webhook nem acesso a contas VMware, nuvem, Hyper-V ou roteadores físicos.
- O pacote é uma versão de prévia com código-fonte. O guia da etapa 41 delimita as funcionalidades disponíveis e as lacunas.
