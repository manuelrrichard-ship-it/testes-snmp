using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class ValidadorDeInventarioPon
{
    public ResultadoDeValidacaoGeografica ValidarCto(CtoInventariada cto)
    {
        ArgumentNullException.ThrowIfNull(cto);
        var erros = new List<string>();
        if (cto.Id == Guid.Empty) erros.Add("CTO sem identificador interno.");
        if (string.IsNullOrWhiteSpace(cto.Identificador)) erros.Add("Identificador da CTO obrigatório.");
        if (!double.IsFinite(cto.Latitude) || cto.Latitude is < -90 or > 90) erros.Add("Latitude inválida.");
        if (!double.IsFinite(cto.Longitude) || cto.Longitude is < -180 or > 180) erros.Add("Longitude inválida.");
        if (cto.CapacidadeDePortas < 0 || cto.PortasOcupadas < 0 || cto.PortasOcupadas > cto.CapacidadeDePortas)
            erros.Add("Ocupação da CTO incompatível com a capacidade cadastrada.");
        if (cto.PotenciaEntradaDbm is double entrada && !double.IsFinite(entrada)) erros.Add("Potência de entrada inválida.");
        if (cto.PotenciaSaidaDbm is double saida && !double.IsFinite(saida)) erros.Add("Potência de saída inválida.");
        return new(erros.Count == 0, erros);
    }

    public IReadOnlyList<CtoInventariada> DentroDoRetangulo(IEnumerable<CtoInventariada> ctos,
        double latitudeSul, double longitudeOeste, double latitudeNorte, double longitudeLeste)
    {
        ArgumentNullException.ThrowIfNull(ctos);
        if (!double.IsFinite(latitudeSul) || !double.IsFinite(latitudeNorte) ||
            !double.IsFinite(longitudeOeste) || !double.IsFinite(longitudeLeste) ||
            latitudeSul < -90 || latitudeNorte > 90 || longitudeOeste < -180 || longitudeLeste > 180 ||
            latitudeSul > latitudeNorte || longitudeOeste > longitudeLeste)
            throw new ArgumentOutOfRangeException(nameof(latitudeSul), "Retângulo geográfico inválido.");
        return ctos.Where(c => c.Latitude >= latitudeSul && c.Latitude <= latitudeNorte &&
                               c.Longitude >= longitudeOeste && c.Longitude <= longitudeLeste).ToArray();
    }
}
