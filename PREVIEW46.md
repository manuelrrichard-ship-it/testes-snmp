# Preview 46 • Qualidade, serviços e integrações

No segundo ponto da rede privada, configure NGS_QOS_BIND com IP local e porta UDP, por exemplo 10.1.0.2:5099, NGS_QOS_SOURCES com os IPs privados exatos das sondas separados por vírgula e NGS_CRED_QOS com 32 bytes aleatórios em hexadecimal. Gere essa chave em cofre seguro, use a mesma na sonda e permita no firewall somente as origens cadastradas. Inicie Netgatewaysaver.Sonda.exe --refletor e mantenha os relógios sincronizados. Encerre com Ctrl+C.

No plano, selecione o IP privado do refletor e porta. Cada série envia 20 mensagens autenticadas, com prazo de 250 ms por resposta. A perda inclui atrasos acima do prazo. São medidos média, pico e diferença absoluta média entre RTTs sucessivos recebidos. Uma mesma série alimenta as medições iniciadas em até três segundos. O refletor limita respostas por origem. O teste serve para avaliar o caminho de rede usado por telefonia. Não captura conversas, decodifica RTP ou estima MOS.

SMTPS, IMAPS e POP3S medem o tempo até uma saudação válida com TLS implícito. Kubernetes aceita Node, PodList completa ou Job conforme a métrica, com resposta de até 1 MiB. Use credenciais de leitura.

Para integrações próprias use arquivo.json. Configure NGS_DIRETORIO_MONITORADO em uma pasta local, limite a escrita ao produtor dos dados e informe arquivo relativo, canal e unidade. O produtor grava por substituição atômica, em UTF-8, até 64 KiB. Exemplo PowerShell na pasta de produção

    $obj = @{instante=[DateTimeOffset]::UtcNow.ToString("o"); canais=@{ocupacao=63.2; fila=3}}
    [IO.File]::WriteAllText("$pwd\medidas.tmp",($obj | ConvertTo-Json -Compress))
    Move-Item -LiteralPath .\medidas.tmp -Destination .\medidas.json -Force

Dados com mais de cinco minutos ficam sem leitura. A sonda apenas lê os valores. Scripts permanecem sob controle do administrador local.
