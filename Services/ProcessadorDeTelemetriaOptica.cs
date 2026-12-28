using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class ProcessadorDeTelemetriaOptica
{
    private const int CapacidadeMaximaDeDeduplicacao = 100_000;
    private readonly HashSet<string> _amostrasProcessadas = new(StringComparer.Ordinal);
    private readonly Queue<string> _ordemDeDeduplicacao = new();
    private readonly object _sincronizacao = new();

    public ResultadoDeIngestaoOptica ValidarLote(
        IEnumerable<LeituraOpticaRecebida> amostras,
        DateTime agoraUtc,
        TimeSpan idadeMaxima,
        TimeSpan toleranciaFutura)
    {
        ArgumentNullException.ThrowIfNull(amostras);
        if (agoraUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("O instante de referência deve estar em UTC.", nameof(agoraUtc));
        if (idadeMaxima <= TimeSpan.Zero || toleranciaFutura < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(idadeMaxima));

        var aceitas = new List<LeituraOpticaRecebida>();
        var rejeitadas = new List<(LeituraOpticaRecebida, EstadoDaLeituraOptica, string)>();
        int duplicadas = 0;
        var idsDoLote = new HashSet<string>(StringComparer.Ordinal);

        foreach (var amostra in amostras)
        {
            if (amostra is null || amostra.Leitura is null)
                continue;
            if (string.IsNullOrWhiteSpace(amostra.IdentificadorDaFonte) ||
                string.IsNullOrWhiteSpace(amostra.IdentificadorDaAmostra))
            {
                rejeitadas.Add((amostra, EstadoDaLeituraOptica.Rejeitada, "Fonte e identificador da amostra são obrigatórios."));
                continue;
            }

            var leitura = amostra.Leitura;
            if (leitura.ElementoOpticoId == Guid.Empty || !double.IsFinite(leitura.Valor) ||
                !leitura.ValorValido || leitura.ColetadoEmUtc.Kind != DateTimeKind.Utc ||
                amostra.RecebidaEmUtc.Kind != DateTimeKind.Utc)
            {
                rejeitadas.Add((amostra, EstadoDaLeituraOptica.Rejeitada, "Amostra inválida, não finita ou sem timestamps UTC."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(leitura.Unidade) || !UnidadeCompativel(leitura.Metrica, leitura.Unidade))
            {
                rejeitadas.Add((amostra, EstadoDaLeituraOptica.UnidadeIncompativel, "Unidade incompatível com a métrica; conversão implícita não é permitida."));
                continue;
            }

            var idade = agoraUtc - leitura.ColetadoEmUtc;
            if (idade < -toleranciaFutura || idade > idadeMaxima)
            {
                rejeitadas.Add((amostra, EstadoDaLeituraOptica.ForaDaJanelaTemporal, "Amostra fora da janela temporal aceita."));
                continue;
            }

            string chave = $"{amostra.IdentificadorDaFonte}\u001f{amostra.IdentificadorDaAmostra}";
            lock (_sincronizacao)
            {
                if (!idsDoLote.Add(chave) || !_amostrasProcessadas.Add(chave))
                {
                    duplicadas++;
                    continue;
                }
                _ordemDeDeduplicacao.Enqueue(chave);
                if (_ordemDeDeduplicacao.Count > CapacidadeMaximaDeDeduplicacao)
                    _amostrasProcessadas.Remove(_ordemDeDeduplicacao.Dequeue());
            }
            aceitas.Add(amostra);
        }

        return new ResultadoDeIngestaoOptica(aceitas, rejeitadas, duplicadas);
    }

    public EstadoDeTelemetriaOptica AvaliarAtualidade(
        Guid elementoOpticoId,
        TipoDeMetricaOptica metrica,
        IEnumerable<LeituraOptica> historico,
        DateTime agoraUtc,
        TimeSpan limiteDeDesatualizacao,
        TimeSpan janelaDeTendencia)
    {
        ArgumentNullException.ThrowIfNull(historico);
        if (agoraUtc.Kind != DateTimeKind.Utc || limiteDeDesatualizacao <= TimeSpan.Zero || janelaDeTendencia <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(agoraUtc));

        var amostras = historico
            .Where(x => x.ElementoOpticoId == elementoOpticoId && x.Metrica == metrica && x.ValorValido &&
                        double.IsFinite(x.Valor) && x.ColetadoEmUtc.Kind == DateTimeKind.Utc && x.ColetadoEmUtc <= agoraUtc)
            .OrderBy(x => x.ColetadoEmUtc)
            .ToArray();

        if (amostras.Length == 0)
            return new EstadoDeTelemetriaOptica(elementoOpticoId, metrica, null, true,
                TimeSpan.MaxValue, 0, null, null);

        var ultima = amostras[^1];
        var recentes = amostras.Where(x => x.ColetadoEmUtc >= agoraUtc - janelaDeTendencia).ToArray();
        double? variacao = recentes.Length >= 2 ? recentes[^1].Valor - recentes[0].Valor : null;
        double? percentual = recentes.Length >= 2 && recentes[0].Valor != 0
            ? variacao / Math.Abs(recentes[0].Valor) * 100
            : null;
        var idade = agoraUtc - ultima.ColetadoEmUtc;

        return new EstadoDeTelemetriaOptica(elementoOpticoId, metrica, ultima.ColetadoEmUtc,
            idade > limiteDeDesatualizacao, idade, recentes.Length, variacao, percentual);
    }

    private static bool UnidadeCompativel(TipoDeMetricaOptica metrica, string unidade)
    {
        string u = unidade.Trim().ToLowerInvariant();
        return metrica switch
        {
            TipoDeMetricaOptica.PotenciaTxDbm or TipoDeMetricaOptica.PotenciaRxDbm or TipoDeMetricaOptica.PotenciaTotalDbm => u == "dbm",
            TipoDeMetricaOptica.TemperaturaCelsius => u is "°c" or "c" or "celsius",
            TipoDeMetricaOptica.CorrenteBiasMilliampere => u == "ma",
            TipoDeMetricaOptica.TensaoVolts => u == "v",
            TipoDeMetricaOptica.ComprimentoDeOndaNanometros => u == "nm",
            TipoDeMetricaOptica.FrequenciaTerahertz => u == "thz",
            TipoDeMetricaOptica.OsnrDb or TipoDeMetricaOptica.QFactorDb or TipoDeMetricaOptica.AtenuacaoDb => u == "db",
            TipoDeMetricaOptica.BerPreFec or TipoDeMetricaOptica.BerPosFec => u is "ratio" or "1",
            TipoDeMetricaOptica.FecCorrigidos or TipoDeMetricaOptica.FecNaoCorrigiveis => u is "count" or "contagem",
            TipoDeMetricaOptica.DispersaoPsNm => u == "ps/nm",
            TipoDeMetricaOptica.CapacidadeBitsPorSegundo => u == "bit/s",
            _ => false
        };
    }
}
