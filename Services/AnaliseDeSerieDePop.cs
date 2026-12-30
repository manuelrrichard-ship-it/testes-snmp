using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public static class AnaliseDeSerieDePop
{
    public static IReadOnlyList<IndicadorDePop> Calcular(IEnumerable<CicloDePop> fonte, DateTimeOffset inicio, DateTimeOffset fim)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fim,inicio);
        var ciclos = fonte.Where(c => c.Instante >= inicio && c.Instante < fim).OrderBy(c => c.Instante).ToArray();
        var serie = ciclos.SelectMany((c,i) => c.Leituras.Select(l => new
        {
            L = l, C = c, Hora = (c.Instante-inicio).TotalHours,
            Duracao = Math.Min(c.Intervalo, ((i+1 == ciclos.Length ? fim : ciclos[i+1].Instante)-c.Instante).TotalSeconds)
        }));
        return serie.GroupBy(x => x.L.Id).OrderBy(g => g.Key).Select(g =>
        {
            var ultimo = g.Last();
            var validos = g.Where(x => x.L.Estado is "OK" or "Crítico").ToArray();
            var tempo = validos.Sum(x => x.Duracao);
            var saudavel = validos.Where(x => x.L.Estado == "OK").Sum(x => x.Duracao);
            var pontos = validos.Where(x => x.L.Valor.HasValue).Select(x => (x.Hora,V:x.L.Valor!.Value)).ToArray();
            double? taxa = null, horas = null;
            bool uniforme = validos.Where(x => x.L.Valor.HasValue).All(x => x.L.Unidade == ultimo.L.Unidade && x.L.Tipo == ultimo.L.Tipo);
            if (uniforme && pontos.Length >= 12 && pontos[^1].Hora - pontos[0].Hora >= 1 && ultimo.C.Atual(fim)
                && tempo >= (fim-inicio).TotalSeconds * .6 && ultimo.L.Valor is double v)
            {
                double t = pontos.Average(x => x.Hora), m = pontos.Average(x => x.V);
                double xx = 0, xy = 0, yy = 0;
                foreach (var p in pontos)
                {
                    xx += (p.Hora-t)*(p.Hora-t);
                    xy += (p.Hora-t)*(p.V-m);
                    yy += (p.V-m)*(p.V-m);
                }
                if (xx > 0 && yy > 0 && xy*xy/xx/yy >= .65 && double.IsFinite(xy/xx))
                {
                    taxa = xy/xx;
                    if (taxa > 0 && ultimo.L.Maximo is double limite)
                    {
                        var estimativa = Math.Max(0,(limite-v)/taxa.Value);
                        if (estimativa <= 720) horas = estimativa;
                    }
                }
            }
            return new IndicadorDePop(g.Key,g.Count(),tempo == 0 || !uniforme ? null : 100*(saudavel/tempo),
                100*Math.Min(1,tempo/(fim-inicio).TotalSeconds),ultimo.L.Valor,ultimo.L.Unidade,horas,taxa);
        }).ToArray();
    }
}
