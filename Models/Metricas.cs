namespace Netgatewaysaver.Models;

public sealed record EstatisticasDeLatencia(
    double? Avg,
    double? Min,
    double? Max,
    double? Jitter,
    double LossPercent,
    int Samples)
{
    public static readonly EstatisticasDeLatencia Empty = new(null, null, null, null, 0, 0);
}

public enum Severidade { Ok, Info, Warning, Critical }

public sealed record AchadoTecnico(Severidade Severidade, string Title, string Detail);

public sealed record RelatorioDeSaude(int Score, IReadOnlyList<AchadoTecnico> Findings);

public sealed record CargaDeCanal(int Channel, int Count, double Occupancy, bool IsBest, bool IsCurrent);

public sealed record AnaliseDeCanais(
    FaixaWifi Band,
    IReadOnlyList<CargaDeCanal> Loads,
    int? Best,
    double? CurrentOccupancy);

public sealed record ProgressoDeVelocidade(string Phase, double Mbps, double Fraction);

public sealed record ResultadoDeVelocidade(DateTime At, double DownMbps, double UpMbps, double? IdleMs = null, double? LoadedMs = null)
{

    public double? BloatMs => IdleMs is { } i && LoadedMs is { } l ? Math.Max(0, l - i) : null;

    public string BloatGrade => BloatMs switch
    {
        null => "—",
        < 30 => "A",
        < 60 => "B",
        < 200 => "C",
        _ => "D"
    };
}
