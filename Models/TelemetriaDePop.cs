namespace Netgatewaysaver.Models;

public sealed record LeituraDePop(string Id, string Tipo, double? Valor, string Unidade, string Estado, string? Causa = null, double? Maximo = null);
public sealed record CicloDePop(string Pop, string No, int Intervalo, DateTimeOffset Instante, LeituraDePop[] Leituras)
{
    public bool Atual(DateTimeOffset agora) => Instante <= agora.AddSeconds(10) && agora - Instante <= TimeSpan.FromSeconds(Intervalo * 3);
}
public sealed record IndicadorDePop(string Id, int Amostras, double? Disponibilidade, double Cobertura, double? Ultimo,
    string Unidade, double? HorasAteLimite, double? TendenciaPorHora);
