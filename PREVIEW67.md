# Preview 67 — telefonia RTCP e RTCP XR

15 sensores distribuídos: relatórios SR/RR (perda do intervalo, perda acumulada signed de 24 bits, jitter em ms e DLSR), RTCP XR VoIP Metrics (perda, descarte, duração média de rajada e intervalo, RTT e atraso do terminal, R, MOS-LQ, MOS-CQ e buffers). Referências: RFC 3550 seção 6.4; RFC 3611 seção 4.7. Não confundir DLSR com RTT, RTT reportado com atraso em sentido único, nem MOS informado/estimado com teste subjetivo. XR informa perda desde o início da recepção; zero pode significar ausência de pacotes na implementação remota. MOS/R indisponível ou inválido e atraso zero (conservador) não viram medições. Nenhum áudio é processado.

## Configuração
Configure o endpoint autorizado para entregar relatórios RTCP em claro para um endereço privado específico da sonda (espelhamento/proxy adequado da própria telefonia, encaminhando datagramas, não IP/UDP encapsulado). Não desligue SRTCP para habilitar este monitoramento. Use ambiente de gestão isolado; o receptor não autentica criptograficamente a origem. Não envie RTCP de terceiros.
- NGS_RTCP_BIND: endereço local explícito, por exemplo 10.10.10.10:5005
- NGS_RTCP_ORIGENS: IPs privados exatos, por exemplo 10.10.10.21
- Tipo: rtcp.*; alvo IP privado do emissor; porta de escuta; campo SSRC do emissor decimal|SSRC do fluxo decimal|frequência Hz.
- Uma sessão por porta, sem compartilhamento RTP nessa porta; máximo oito sessões e intervalo mínimo 30 segundos. Configure SSRC e clock conforme a sessão real (não valores de exemplo). O coletor espera até 6 s, processa até 512 datagramas, cada um até 8 KiB, e reaproveita a janela de coleta por até 13 s entre sensores do mesmo fluxo. Ausência de relatório correspondente produz Sem dados. Relatórios mais espaçados que a janela podem produzir lacunas, portanto não são prova de queda de chamada.
- Copie sensores de Exemplos/rtcp.sensores.json e ajuste limites à aplicação; valores do exemplo são limites, não dados medidos.

Sem alteração no PostgreSQL. Não houve compilação ou homologação com aparelho real. Testar RR simples, XR composto, SSRC divergente, datagrama truncado, RTCP padding, MOS indisponível, perda acumulada negativa, relatório sem LSR e ausência de tráfego autorizado. Não se implementou SDP, SRTCP, chamadas SIP ativas, interceptação de áudio nem atraso unidirecional.
