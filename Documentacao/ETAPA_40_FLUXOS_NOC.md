# Tráfego recebido na central do NOC

## Ativar no Windows

O receptor UDP vem desligado. Ele inicia com a central quando o usuário entra no aplicativo como NOC ou Administrador de Redes. Mantenha o aplicativo aberto. Fechar a aba do navegador mantém a coleta ativa.

1. Feche a versão anterior e extraia a solução em uma pasta nova. Use a mesma conta do Windows para acessar o cofre e os dados.
2. No PowerShell, entre na pasta que contém `iniciar-postgresql.ps1`. Se usar PostgreSQL local, abra o Docker Desktop. O receptor roda no aplicativo do Windows e o banco roda no contêiner.
3. Escolha um endereço da interface de gerência do PC e os IPs de origem dos roteadores. Nos exemplos, substitua **192.0.2.10** pelo endereço do PC e **192.0.2.1** pelo IP que aparecerá como origem dos datagramas. Os endereços são ilustrativos.
4. Escolha um dos comandos abaixo. Depois do login, abra **Mapa e sensores → Abrir mapa e sensores → Fluxos**. A indicação UDP deve mostrar o endereço configurado.
5. Configure a exportação no equipamento autorizado para o IP e a porta UDP do PC. A porta do PostgreSQL continua exclusiva do banco. Restrinja a entrada no firewall aos exportadores na rede de gerência. O iniciador não altera o firewall. A lista de origens filtra IPs e não autentica o remetente.

### PostgreSQL já configurado ou instalação vazia

```powershell
.\iniciar-postgresql.ps1 -IpLocalFluxos 192.0.2.10 -Exportadores 192.0.2.1 -PortaFluxos 2055
```

A porta padrão é 2055. Para dois exportadores na mesma porta, use `-Exportadores 192.0.2.1,192.0.2.2`. Para sFlow, ajuste a porta para a que o equipamento utiliza, por exemplo `-PortaFluxos 6343`. A central abre um destino UDP por vez. Os formatos podem compartilhar o mesmo destino. O aplicativo aceita IPv4 ou IPv6 com a mesma família de endereços para a escuta e os exportadores.

Para a primeira migração de cadastro JSON a um banco vazio, acrescente `-Importar` ao comando. Use essa opção uma única vez. O [guia do cadastro](ETAPA_39_CADASTRO_API.md) explica o backup e o que entra na importação. As séries locais permanecem nos arquivos originais.

O iniciador usa os scripts 003 a 007 em ordem. O novo script `Infraestrutura/PostgreSQL/007_fluxos.sql` cria a tabela de volumes e concede as permissões necessárias a `ngs_app`. Em uma instalação administrada manualmente que já usa a Preview 39, aplique o 007 como administrador no mesmo banco. O iniciador permite preparar o banco local com `.\iniciar-postgresql.ps1 -SomentePreparar`, sem abrir o aplicativo.

### Sem banco, com arquivos locais

Abra uma sessão do PowerShell sem configuração de banco e execute na raiz da solução.

```powershell
$env:NGS_FLOW_BIND = '192.0.2.10:2055'
$env:NGS_FLOW_SOURCES = '192.0.2.1'
.\iniciar-windows.cmd
```

Para desligar a coleta, feche o aplicativo e abra uma nova sessão sem as variáveis de fluxo. Os parâmetros passados ao iniciador PostgreSQL valem para o aplicativo iniciado. Ao terminar, o script restaura o ambiente anterior do PowerShell.

## Interpretar a tela

- **Histórico** soma os registros recebidos de todos os exportadores. Se dois equipamentos observam o mesmo tráfego, ambas as medições entram no total. A série usa o minuto de recepção em UTC e o navegador exibe o horário local. O período inclui o minuto em curso.
- **Volume observado** usa os bytes informados pelos equipamentos. A base de medição pode variar por formato. A central não multiplica bytes pela taxa de amostragem. Não use a soma como estimativa de utilização do enlace ou faturamento.
- **Minutos com dados** conta os minutos em que houve pelo menos um registro aceito. Um espaço vazio identifica ausência de dados. As barras representam 1, 5 ou 15 minutos nas janelas de 1, 6 ou 24 horas. Barras hachuradas têm minutos sem dados. Passe o ponteiro sobre a barra para ver volume e cobertura.
- **Volume IPv6** inclui os bytes das conversas IPv6 já contabilizadas nos protocolos. **Com amostragem indicada** conta os registros sFlow e os registros NetFlow v5 com fator maior que um. A ausência de indicação não assegura captura integral.
- **Maiores conversas** mostra até 100 grupos por volume, usando os últimos cinco minutos e até 10 mil registros. A seleção do exportador ocorre antes da classificação. O texto de busca filtra os resultados da tabela. Um aviso indica quando a fila atingiu o limite e excluiu dados ainda recentes.
- **Desde a abertura** conta datagramas processados, inválidos, bloqueados por origem e descartados acima de 1.000 datagramas autorizados por segundo. Um datagrama válido pode conter apenas modelos. Os contadores não incluem perdas anteriores à entrega ao aplicativo.

## Diagnóstico de campo

| O que aparece | O que conferir |
|---|---|
| UDP desativado | Reabra com os parâmetros de fluxo e perfil autorizado. |
| Configuração inválida ou porta indisponível | Use IP local específico, porta de 1024 a 65535 e de 1 a 256 origens. Confira se a porta já está ocupada. |
| Sem datagramas | Confira destino, porta, roteamento, firewall e temporizador do exportador. |
| Bloqueados por origem | Confira o IP que chega ao PC, inclusive após NAT. |
| Conjuntos sem modelo | No NetFlow v9 e no IPFIX, configure o reenvio periódico dos modelos. A central separa os modelos por remetente, porta de origem, versão e domínio. O cache expira após 20 minutos. |
| Datagramas válidos sem conversas | Confira os campos de endereço, protocolo e octetos delta. Os modelos de opções, campos de tamanho variável e contadores de sFlow não geram conversas. |
| Falha de leitura ou gravação | Confira o serviço, a migração 007 e as permissões do banco ou da pasta local. Aguarde a gravação pendente antes de fechar. |

## Histórico e privacidade

Os IPs e portas das conversas ficam na fila recente em memória. O histórico grava minuto, identificador aleatório da sessão de coleta e totais de registros, bytes, bytes TCP, bytes UDP, bytes IPv6 e registros com amostragem indicada. O identificador de coleta é independente da credencial do navegador. O armazenamento usa `ngs.fluxos_minuto` quando existe conexão configurada ou arquivos JSON em `%LOCALAPPDATA%\Netgatewaysaver\Dados\fluxos` no modo local.

O aplicativo tenta gravar a cada dez segundos e ao fechar normalmente. Cada gravação atualiza o acumulado do minuto na sessão. Em falha de armazenamento, os minutos pendentes permanecem na memória enquanto estiverem na janela de 24 horas e o processo continuar aberto. Queda de energia, encerramento forçado ou falha persistente podem perder o que ainda não foi gravado. A consulta limita o período a 1.440 minutos. A limpeza física roda na inicialização e a cada hora, enquanto a central está ativa.

## Integração local

Os GETs usam a sessão autenticada da central em loopback e a permissão de consultar monitoramento. A API não fornece credencial permanente para aplicações externas. O cliente da central troca o bilhete de abertura uma vez. Evite registrar o endereço com o bilhete ou o token de sessão.

| Recurso | Retorno |
|---|---|
| `GET /api/v1/fluxos` | Estado, contadores, horários, limite da fila em `parcial`, resumo por exportador e conversas em `top`. |
| `GET /api/v1/fluxos?exportador=192.0.2.1` | Filtra `top` e `registros`. A lista de exportadores e os contadores permanecem gerais. |
| `GET /api/v1/fluxos/historico?minutos=360` | Início, instante da consulta, totais, minutos com dados e estado do armazenamento. O padrão é 60. Os valores aceitos são 60, 360 e 1440. |
| `GET /api/fluxos` | Consulta anterior preservada para compatibilidade. |

Na série, `itens` traz somente os minutos com registros, em ordem crescente. Cada item contém `minuto`, `registros`, `bytes`, `tcp`, `udp`, `ipv6` e `amostrados`. Calcule o volume dos demais protocolos subtraindo TCP e UDP do total. Preserve inteiros grandes ao consumir os contadores. A resposta `armazenamento` permite verificar o carregamento, a última gravação, os minutos pendentes e falhas de leitura, escrita ou limpeza.

## Referências dos formatos

[NetFlow v9, RFC 3954](https://www.rfc-editor.org/rfc/rfc3954) · [IPFIX sobre UDP, RFC 7011](https://www.rfc-editor.org/rfc/rfc7011#section-8.4) · [sFlow v5](https://sflow.org/sflow_version_5.txt)
