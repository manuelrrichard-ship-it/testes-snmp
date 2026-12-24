using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public static class AnalisadorDeCanais
{
    private static readonly int[] Channels5 =
        [36, 40, 44, 48, 52, 56, 60, 64, 100, 104, 108, 112, 116, 120, 124, 128, 132, 136, 140, 144, 149, 153, 157, 161, 165];

    private static readonly int[] NonOverlapping24 = [1, 6, 11];

    public static AnaliseDeCanais Analisar(IEnumerable<RedeWifi> networks, FaixaWifi band, int? currentChannel = null)
    {
        var inBand = networks.Where(n => n.Band == band && n.Channel > 0).ToList();

        IEnumerable<int> candidates = band switch
        {
            FaixaWifi.Ghz24 => Enumerable.Range(1, 13),
            FaixaWifi.Ghz5 => Channels5,
            FaixaWifi.Ghz6 => inBand.Select(n => n.Channel),
            _ => []
        };

        var channels = candidates;
        if (currentChannel is { } cur) channels = channels.Append(cur);
        var list = channels.Distinct().Order().ToList();

        var loads = list.Select(ch =>
        {
            double score = inBand.Sum(n => Weight(n.Rssi) * Overlap(band, ch, n.Channel));
            int count = inBand.Count(n => Overlap(band, ch, n.Channel) > 0);
            double occupancy = 100 * (1 - Math.Exp(-score / 1.5));
            return (Channel: ch, Count: count, Occupancy: occupancy);
        }).ToList();

        var eligible = band == FaixaWifi.Ghz24
            ? loads.Where(l => NonOverlapping24.Contains(l.Channel))
            : loads.AsEnumerable();

        int? best = eligible.Any()
            ? eligible.OrderBy(l => l.Occupancy).ThenBy(l => l.Count).First().Channel
            : null;

        double? currentOccupancy = currentChannel is { } c
            ? loads.FirstOrDefault(l => l.Channel == c).Occupancy
            : null;

        var result = loads
            .Select(l => new CargaDeCanal(l.Channel, l.Count, l.Occupancy, l.Channel == best, l.Channel == currentChannel))
            .ToList();

        return new AnaliseDeCanais(band, result, best, currentOccupancy);
    }

    private static double Weight(int rssi)
    {
        double w = Math.Clamp((rssi + 100) / 60.0, 0, 1);
        return w * w;
    }

    private static double Overlap(FaixaWifi band, int a, int b)
    {
        int d = Math.Abs(a - b);
        return band == FaixaWifi.Ghz24
            ? (d >= 5 ? 0 : 1 - d / 5.0)
            : (d == 0 ? 1 : d <= 4 ? 0.25 : 0);
    }
}
