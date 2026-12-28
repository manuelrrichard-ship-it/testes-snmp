# Preview 62 — entrega de e-mail e qualidade de telefonia RTP

Agora há uma transação SMTP/IMAPS real e cinco métricas RTP. O arquivo Exemplos/email-rtp.sensores.json contém definições ilustrativas de sensores destinadas ao editor de planos.

## Transação de e-mail

- Configure um servidor SMTP com STARTTLS, conta de envio com AUTH PLAIN sobre TLS e uma caixa de destino exclusiva de monitoramento acessível por IMAPS com LOGIN. SMTP e IMAP usam validação normal de certificado TLS e cadeia; não desabilite a validação.
- O tipo email.transacao usa Alvo = nome DNS SMTP, Porta = porta SMTP, Campo = nome DNS IMAPS. A credencial local (por exemplo NGS_CRED_EMAIL_TESTE) é JSON com remetente, destinatario, usuarioSmtp, senhaSmtp, usuarioImap, senhaImap e portaImap (opcional, padrão 993). Não coloque a credencial no plano, na API ou em arquivos compartilhados. Configure via cofre local e permissões.
- Configure explicitamente NGS_EMAIL_TRANSACAO=1 somente no nó autorizado. O instalador Windows captura a variável. Sem essa autorização não há envio. Apenas sonda titular contínua com sessão de banco ativa; não envia em --uma-vez ou enquanto o banco está indisponível. Uma transação por plano e intervalo mínimo 300 segundos, portanto utilizar um plano de monitoramento dedicado a essa operação é recomendável. Em implantação redundante, use apenas a caixa autorizada e controle limites nos servidores de e-mail também.
- O coletor abre INBOX em EXAMINE (somente leitura), envia uma única mensagem com Message-ID aleatório e procura o identificador via UID SEARCH HEADER. Não lê o corpo e não marca, apaga ou expurga mensagens. Configure uma política de retenção própria no servidor da caixa de teste e supervisione o volume/custo. A mensagem de teste é real, não uma amostra operacional simulada.
- A latência em milissegundos é desde início do envio até a detecção do ID no INBOX (inclui autenticação SMTP e granularidade da consulta). O envio pode falhar, o servidor pode reescrever Message-ID, filtrar ou atrasar a mensagem; nesse caso não se declara entrega. Prazo máximo do sensor de 100 s, busca com limite de 75 s a partir do envio. Não envia novamente dentro do mesmo ciclo. Suporta STARTTLS SMTP e IMAPS com autenticação convencional, não OAuth2 de e-mail ou fluxo entre caixas arbitrárias.

## RTP

- Configure explicitamente NGS_RTP_BIND como CSV de IP local privado:porta, por exemplo 192.168.60.20:5004, e NGS_RTP_ORIGENS como CSV de IPs privados de origem autorizados. O instalador Windows preserva essas variáveis, e o bind é exclusivo em endereço específico da sonda. Restrinja o firewall à origem. Nunca escutar tráfego sem a autorização dos responsáveis.
- Prepare um fluxo RTP de laboratório ou um encaminhamento de mídia autorizado destinado ao socket da sonda. O coletor não se insere no fluxo, não faz chamada SIP, não grava pacotes nem reconstrói áudio; analisa sequências e timestamps dos cabeçalhos durante uma janela de cinco segundos.
- Campo SSRC decimal|Payload Type|Clock Hz|Atraso base ms. Configure conforme sessão e codec. Todos os sensores da mesma porta devem usar os mesmos parâmetros e origem. Até oito fluxos distintos por plano. A janela exige pelo menos 20 pacotes válidos, e o sensor diferencia sessão pelo SSRC e payload type; uma troca/reinício pode exigir parâmetros atualizados. Cuidado com espelhamento: perda observada no ponto de coleta inclui possíveis perdas no próprio espelho/socket.
- Métricas: rtp.pacotes, rtp.perda, rtp.jitter, rtp.duplicados e rtp.mos. Perda deriva da extensão de sequência no intervalo observado, incluindo correção de wrap de 16 bits. Jitter usa o estimador de RFC 3550, seção 6.4.1. O coletor não calcula perda anterior ao primeiro ou posterior ao último pacote observado.
- MOS somente para G.711 PCMU/PCMA (payload types estáticos 0 e 8, clock 8000). Estimativa simplificada inspirada no E-model (G.107), supondo distribuição aleatória da perda e ocultação de perdas G.711. Atraso usado é o atraso base informado pelo operador mais duas vezes o jitter observado, hipótese de buffer. Não é MOS medido, não é modelo completo G.107, e não determina o atraso unidirecional real. São necessários RTCP/medidas externas para isso e homologação de codec/buffer para avaliação precisa.

Referências: https://www.rfc-editor.org/rfc/rfc3550 ; https://www.rfc-editor.org/rfc/rfc9051 ; https://www.itu.int/rec/T-REC-G.107 ; https://www.itu.int/rec/T-REC-G.113 .

Sem migração SQL nova. Não foi compilado, não foram enviadas mensagens, não foram abertas portas de escuta nem capturados fluxos.
