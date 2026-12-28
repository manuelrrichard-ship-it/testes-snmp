using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Descoberta;

public sealed class CalculadorDeTaxaDeInterface
{
    private const ulong LimiteCounter32 = uint.MaxValue;
    private readonly object trava = new();
    private readonly Dictionary<string, EstadoAnterior> anteriores = new(StringComparer.Ordinal);
    private readonly Queue<(string Chave, Guid Token)> ordem = new();
    private readonly Queue<string> avisos = new();
    private readonly int maximoDeInterfaces;
    private readonly TimeSpan intervaloMaximo;

    public CalculadorDeTaxaDeInterface(int maximoDeInterfaces = 100_000, TimeSpan? intervaloMaximo = null)
    {
        if (maximoDeInterfaces is < 1 or > 500_000) throw new ArgumentOutOfRangeException(nameof(maximoDeInterfaces));
        this.intervaloMaximo = intervaloMaximo ?? TimeSpan.FromMinutes(15);
        if (this.intervaloMaximo < TimeSpan.FromSeconds(2) || this.intervaloMaximo > TimeSpan.FromHours(1))
            throw new ArgumentOutOfRangeException(nameof(intervaloMaximo));
        this.maximoDeInterfaces = maximoDeInterfaces;
    }

    public IReadOnlyList<AmostraDeMetricaNormalizada> Atualizar(string identificadorDoDispositivo,
        InterfaceNormalizada atual)
    {
        if (string.IsNullOrWhiteSpace(identificadorDoDispositivo) || identificadorDoDispositivo.Length > 256)
            throw new ArgumentException("Identificador do dispositivo inválido.", nameof(identificadorDoDispositivo));
        ArgumentNullException.ThrowIfNull(atual);
        if (string.IsNullOrWhiteSpace(atual.Identificador) || atual.Identificador.Length > 256
            || atual.ColetadoEmUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Amostra de interface inválida.", nameof(atual));

        string chave = identificadorDoDispositivo + "|" + atual.Identificador;
        lock (trava)
        {
            if (!anteriores.TryGetValue(chave, out var anterior))
            {
                RegistrarNova(chave, atual);
                return [];
            }

            double segundos = (atual.ColetadoEmUtc - anterior.Interface.ColetadoEmUtc).TotalSeconds;
            if (segundos <= 0)
            {
                if (segundos < 0)
                    RegistrarAviso($"{identificadorDoDispositivo}/{atual.Identificador}: amostra atrasada ignorada; baseline mais recente preservado.");
                return [];
            }
            if (segundos > intervaloMaximo.TotalSeconds)
            {
                anteriores[chave] = anterior with { Interface = atual };
                RegistrarAviso($"{identificadorDoDispositivo}/{atual.Identificador}: intervalo excedeu o limite; baseline atualizado sem calcular delta.");
                return [];
            }
            if (atual.DescontinuidadeContadoresTicks.HasValue
                && anterior.Interface.DescontinuidadeContadoresTicks.HasValue
                && atual.DescontinuidadeContadoresTicks.Value != anterior.Interface.DescontinuidadeContadoresTicks.Value)
            {
                RegistrarAviso($"{identificadorDoDispositivo}/{atual.Identificador}: ifCounterDiscontinuityTime mudou; delta descartado.");
                anteriores[chave] = anterior with { Interface = atual };
                return [];
            }

            var amostras = new List<AmostraDeMetricaNormalizada>(2);
            AdicionarAmostra(amostras, identificadorDoDispositivo, atual,
                atual.OctetosRecebidos, anterior.Interface.OctetosRecebidos,
                atual.Contador64Entrada, anterior.Interface.Contador64Entrada, atual.VelocidadeBps,
            !atual.VelocidadeSaturada, segundos, "entrada");
            AdicionarAmostra(amostras, identificadorDoDispositivo, atual,
                atual.OctetosTransmitidos, anterior.Interface.OctetosTransmitidos,
                atual.Contador64Saida, anterior.Interface.Contador64Saida, atual.VelocidadeBps,
            !atual.VelocidadeSaturada, segundos, "saida");
            anteriores[chave] = anterior with { Interface = atual };
            return amostras;
        }
    }

    public int QuantidadeDeInterfacesMonitoradas
    {
        get { lock (trava) return anteriores.Count; }
    }

    public IReadOnlyList<string> DrenarAvisos()
    {
        lock (trava)
        {
            string[] resultado = avisos.ToArray();
            avisos.Clear();
            return resultado;
        }
    }

    private void RegistrarNova(string chave, InterfaceNormalizada atual)
    {
        while (anteriores.Count >= maximoDeInterfaces && ordem.TryDequeue(out var antiga))
        {
            if (anteriores.TryGetValue(antiga.Chave, out var estado) && estado.Token == antiga.Token)
                anteriores.Remove(antiga.Chave);
        }
        Guid token = Guid.NewGuid();
        anteriores[chave] = new EstadoAnterior(atual, token);
        ordem.Enqueue((chave, token));
    }

    private void AdicionarAmostra(List<AmostraDeMetricaNormalizada> destino,
        string dispositivo, InterfaceNormalizada atual, ulong? contadorAtual, ulong? contadorAnterior, bool contador64Atual, bool contador64Anterior,
        long? velocidadeBps, bool velocidadeConfiavel, double segundos, string direcao)
    {
        if (contadorAtual is null || contadorAnterior is null || contador64Atual != contador64Anterior) return;
        if (!TentarCalcularDelta(contadorAnterior.Value, contadorAtual.Value, contador64Atual,
            velocidadeBps, velocidadeConfiavel, segundos, out ulong delta, out string? motivo))
        {
            if (motivo is not null) RegistrarAviso($"{dispositivo}/{atual.Identificador}/{direcao}: {motivo}");
            return;
        }
        double bitsPorSegundo = delta * 8d / segundos;
        bool qualidadeValida = velocidadeBps is not > 0 || !velocidadeConfiavel
            || bitsPorSegundo <= velocidadeBps.Value * 1.25d;
        string? observacao = qualidadeValida ? null : "Taxa calculada acima de 125% da velocidade nominal; revisar contador, velocidade e intervalo de polling.";
        if (!qualidadeValida && motivo is not null) observacao += " " + motivo;
        string identificador = $"{dispositivo}:{atual.Identificador}:{direcao}-bps";
        destino.Add(new AmostraDeMetricaNormalizada(identificador,
            $"Tráfego {direcao} — {atual.Nome}", bitsPorSegundo, UnidadeDeMedida.BitsPorSegundo,
            atual.ColetadoEmUtc, "SNMPv3/IF-MIB/delta", qualidadeValida, observacao));
    }

    private void RegistrarAviso(string aviso)
    {
        if (avisos.Count >= 1000) avisos.Dequeue();
        avisos.Enqueue(aviso.Length > 512 ? aviso[..512] : aviso);
    }

    private static bool TentarCalcularDelta(ulong anterior, ulong atual, bool contador64,
        long? velocidadeBps, bool velocidadeConfiavel, double segundos, out ulong delta, out string? motivo)
    {
        delta = 0;
        motivo = null;
        if (contador64)
        {
            if (atual < anterior) { motivo = "Counter64 diminuiu; considerado reset do agente/contador."; return false; }
            delta = atual - anterior;
            return true;
        }
        if (anterior > LimiteCounter32 || atual > LimiteCounter32)
        {
            motivo = "Valor fora do intervalo Counter32.";
            return false;
        }
        if (!velocidadeConfiavel || velocidadeBps is not > 0)
        {
            motivo = "Velocidade nominal ausente ou saturada; wrap Counter32 não pode ser validado.";
            return false;
        }
        if (velocidadeBps is > 0)
        {
            double periodoDeVolta = (LimiteCounter32 + 1d) * 8d / velocidadeBps.Value;
            if (segundos >= periodoDeVolta)
            {
                motivo = "Intervalo de polling permite mais de uma volta de Counter32; taxa não confiável.";
                return false;
            }
        }
        if (atual >= anterior)
        {
            delta = atual - anterior;
            return true;
        }
        if (anterior >= 0xF0000000UL && atual <= 0x0FFFFFFFUL)
        {
            delta = (LimiteCounter32 - anterior) + 1UL + atual;
            return true;
        }
        motivo = "Counter32 diminuiu sem padrão de wrap; considerado reset do agente/contador.";
        return false;
    }

    private sealed record EstadoAnterior(InterfaceNormalizada Interface, Guid Token);
}
