# Roteiro de homologação — NGS Plantão, Preview 66

Estado inicial: **pendente de execução**. Não distribuir em produção nem nas lojas enquanto houver falhas críticas. Registrar aparelho, versão do sistema, versão do app, evidência sem tokens e resultado em cada item. Android: projeto Netgatewaysaver.Movel (net10.0-android); iOS precisa de macOS/Xcode compatível e assinatura (net10.0-ios). Instalar as cargas MAUI correspondentes ao SDK .NET 10 na estação de compilação. Não desabilitar validação TLS nem abrir a API à internet.

| Caso | Resultado esperado |
|---|---|
| Instalação e abertura em Android (24+), telefone físico atual | App inicia, tela de acesso sem dados ou tokens de terceiros |
| Instalação iOS 15+ com assinatura de desenvolvimento em aparelho | Abertura e solicitação de acesso à rede local quando aplicável |
| Modo dedicado POP com HTTPS e chave válida | Leituras, SLA, cobertura, filtros e atualização em 30 s |
| Modo dedicado sem chave ou token expirado | Negação, leituras antigas não exibidas |
| Central HTTPS com chave leitura ou access token permitido | Leituras reais da API, POP/nó, atualidade e filtro |
| Chave/tokens restritos | Apenas POP/sensor permitido, sem outras leituras; sem operações de escrita no app |
| Token federado expirado/revogado ou grupo incorreto | Negação, sessão encerrada |
| Certificado expirado, desconhecido, nome DNS divergente ou redirecionamento | Falha segura sem contornar TLS, sem seguir redirecionamento |
| HTTP sem TLS, URL com usuário/senha, caminho ou query | Rejeição antes de enviar chave |
| Perda da rede, bloqueio do IP, indisponibilidade da central | Sem atualização, estado claro; nenhum valor numérico antigo apresentado como atual |
| Relógio incorreto no telefone ou ciclo antigo | Indicação sem contato, nenhuma leitura antiga mostrada como válida |
| Segundo plano e retorno — modo central | Tela de acesso e nova autenticação; token não persistido |
| Segundo plano e retorno — modo dedicado | Reconsulta dos dados; sem stale silencioso |
| Sair e apagar conexão | Remoção da própria conexão salva no cofre; nenhum token em logs |
| Cofre indisponível / chave anterior legada | Mensagem de erro segura ou recuperação da conexão de POP anterior |
| Central muito grande | Erro seguro se exceder 2 MiB; usar credencial por POP; filtro e limite de itens explícitos |
| Rotação, modo escuro, texto ampliado, toque/rolagem | Tela legível e controle de acesso funcional |
| VPN/rede privada autorizada e endereço IP fora da lista | Permitido somente nas origens previstas no servidor |
| PWA e portal web central no navegador móvel | Acesso por HTTPS, negação de escopo e sessão limpa ao sair |

Critérios de liberação: nenhuma exposição de credencial, acesso cruzado, crash reproduzível ou medição antiga apresentada como atual; homologar os dois sistemas nas versões-alvo. Push ntfy e publicação nas lojas são atividades distintas, ainda não homologadas. Teste de carga deve medir servidor, rede e telefone. Não foram executados testes deste roteiro.
