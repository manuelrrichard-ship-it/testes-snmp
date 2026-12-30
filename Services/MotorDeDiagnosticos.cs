using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public static class MotorDeDiagnosticos
{
    public static RelatorioDeSaude Analisar(
        RedeWifi? me,
        IReadOnlyList<RedeWifi> live,
        EstatisticasDeLatencia gateway,
        EstatisticasDeLatencia internet,
        bool hasGateway)
    {
        int score = 100;
        var findings = new List<AchadoTecnico>();

        void Adicionar(Severidade severity, int penalty, string title, string detail)
        {
            score -= penalty;
            findings.Add(new AchadoTecnico(severity, title, detail));
        }

        if (me is null)
        {
            findings.Add(new AchadoTecnico(Severidade.Info, "Sem Wi-Fi conectado",
                "As métricas de rádio aparecem quando houver conexão Wi-Fi. Latência e tráfego continuam sendo medidos no adaptador ativo."));
        }
        else
        {
            AnalyzeRadio(me, live, Adicionar);
        }

        AnalyzeLatency(gateway, internet, hasGateway, Adicionar);

        if (!findings.Any(f => f.Severidade is Severidade.Warning or Severidade.Critical))
            findings.Add(new AchadoTecnico(Severidade.Ok, "Tudo certo", "Nenhum problema detectado nas medições recentes."));

        return new RelatorioDeSaude(
            Math.Clamp(score, 0, 100),
            findings.OrderByDescending(f => f.Severidade).ToList());
    }

    private static void AnalyzeRadio(RedeWifi me, IReadOnlyList<RedeWifi> live, Action<Severidade, int, string, string> add)
    {
        if (me.Rssi <= -80)
            add(Severidade.Critical, 25, "Sinal muito fraco",
                $"{me.Rssi} dBm em {me.DisplaySsid}. Abaixo de -80 dBm há quedas e retransmissões; aproxime-se do roteador ou reduza obstáculos.");
        else if (me.Rssi <= -70)
            add(Severidade.Warning, 12, "Sinal fraco",
                $"{me.Rssi} dBm. Chamadas de vídeo e streaming podem falhar; o ideal é ficar acima de -65 dBm.");

        if (me.Security == "Aberta")
            add(Severidade.Critical, 20, "Rede sem senha",
                "Qualquer pessoa pode se conectar e ler o tráfego não criptografado. Ative WPA2 ou WPA3 no roteador.");
        else if (me.Security == "WEP")
            add(Severidade.Critical, 20, "Segurança WEP",
                "O WEP pode ser quebrado em minutos. Troque para WPA2 ou WPA3.");
        else if (me.Security.StartsWith("WPA-", StringComparison.Ordinal))
            add(Severidade.Warning, 8, "Segurança WPA antiga",
                "O WPA original (TKIP) é fraco. Prefira WPA2 ou WPA3.");

        var others = live.Where(n => n.Ssid != me.Ssid).ToList();
        var analysis = AnalisadorDeCanais.Analisar(others, me.Band, me.Channel);
        var best = analysis.Best is { } b ? analysis.Loads.FirstOrDefault(l => l.Channel == b) : null;

        if (analysis.CurrentOccupancy is { } cur && cur >= 70 && best is not null && best.Channel != me.Channel)
            add(Severidade.Warning, 10, "Canal congestionado",
                $"O canal {me.Channel} está com {cur:0}% de ocupação por redes vizinhas. O canal {best.Channel} está com {best.Occupancy:0}%. Troque o canal no roteador.");

        if (me.Band == FaixaWifi.Ghz24 && me.Channel is > 0 and not (1 or 6 or 11))
            add(Severidade.Info, 3, "Canal fora de 1, 6 e 11",
                $"O canal {me.Channel} se sobrepõe a canais vizinhos em 2,4 GHz. Só 1, 6 e 11 não se sobrepõem.");

        if (me.Band == FaixaWifi.Ghz24 && live.Any(n => n.Ssid == me.Ssid && n.Band is FaixaWifi.Ghz5 or FaixaWifi.Ghz6))
            add(Severidade.Info, 3, "Há sinal 5 GHz da mesma rede",
                "Você está em 2,4 GHz, mas a rede também existe em 5/6 GHz, que costuma ser mais rápida e menos disputada.");
    }

    private static void AnalyzeLatency(
        EstatisticasDeLatencia gw, EstatisticasDeLatencia net, bool hasGateway, Action<Severidade, int, string, string> add)
    {
        bool gatewayHealthy = false;

        if (!hasGateway)
        {
            add(Severidade.Warning, 10, "Gateway não encontrado",
                "Nenhum adaptador ativo com gateway IPv4. Verifique a conexão de rede.");
        }
        else if (gw.Samples >= 5)
        {
            if (gw.LossPercent >= 100)
                add(Severidade.Critical, 30, "Roteador não responde ao ping",
                    "Todos os pings ao gateway falharam. O roteador pode estar fora do ar ou bloqueando ICMP.");
            else if (gw.LossPercent > 5)
                add(Severidade.Critical, 20, "Perda de pacotes até o roteador",
                    $"{gw.LossPercent:0.#}% dos pacotes se perdem antes de sair da rede local. Isso aponta para Wi-Fi com interferência ou sinal ruim.");
            else if (gw.LossPercent > 1)
                add(Severidade.Warning, 8, "Perda de pacotes até o roteador",
                    $"{gw.LossPercent:0.#}% de perda no trecho Wi-Fi.");

            if (gw.Avg is > 50)
                add(Severidade.Critical, 18, "Latência alta até o roteador",
                    $"Média de {gw.Avg:0} ms só para chegar ao roteador (o normal é abaixo de 10 ms).");
            else if (gw.Avg is > 20)
                add(Severidade.Warning, 8, "Latência elevada até o roteador",
                    $"Média de {gw.Avg:0} ms até o roteador.");

            if (gw.Jitter is > 30)
                add(Severidade.Critical, 12, "Oscilação muito alta",
                    $"O tempo de resposta varia {gw.Jitter:0} ms entre pacotes, o que prejudica jogos e chamadas.");
            else if (gw.Jitter is > 15)
                add(Severidade.Warning, 6, "Oscilação alta",
                    $"O tempo de resposta varia {gw.Jitter:0} ms entre pacotes.");

            gatewayHealthy = gw.LossPercent <= 1 && gw.Avg is <= 20;
        }

        if (net.Samples < 5) return;

        if (gatewayHealthy && net.LossPercent >= 100)
            add(Severidade.Critical, 25, "Sem resposta da internet",
                "O roteador responde, mas 1.1.1.1 não. O problema está além da sua rede (provedor) ou o ICMP está bloqueado.");
        else if (gatewayHealthy && (net.LossPercent > 3 || net.Avg is > 100))
            add(Severidade.Warning, 10, "Problema além do roteador",
                $"A rede local está saudável, mas a internet mostra {net.LossPercent:0.#}% de perda e {net.Avg:0} ms de latência. Provavelmente é o provedor.");
    }
}
