namespace Netgatewaysaver.Models;

public sealed record MinutoDeFluxos(DateTimeOffset Minuto, long Registros, decimal Bytes, decimal Tcp,
    decimal Udp, decimal Ipv6, long Amostrados)
{
    public static DateTimeOffset Inicio(DateTimeOffset instante) =>
        new(instante.UtcTicks - instante.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero);

    public MinutoDeFluxos Somar(MinutoDeFluxos outro)
    {
        if (outro.Minuto != Minuto) throw new ArgumentException("Minutos distintos.", nameof(outro));
        return new(Minuto, checked(Registros + outro.Registros), Bytes + outro.Bytes, Tcp + outro.Tcp,
            Udp + outro.Udp, Ipv6 + outro.Ipv6, checked(Amostrados + outro.Amostrados));
    }
}
