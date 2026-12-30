using System.Net;

namespace Netgatewaysaver.Services.Eventos;

public sealed record ConfiguracaoDoReceptorSnmpUdp(
    IPEndPoint EnderecoDeEscuta,
    int TamanhoMaximoDoDatagrama = 8192,
    IReadOnlySet<IPAddress>? OrigensPermitidas = null,
    int CapacidadeDaFila = 512,
    int LimiteDePacotesPorSegundoPorOrigem = 250,
    int CapacidadeDeRajadaPorOrigem = 500,
    int MaximoDeOrigensMonitoradas = 4096)
{
    public void Validar()
    {
        ArgumentNullException.ThrowIfNull(EnderecoDeEscuta);
        if (TamanhoMaximoDoDatagrama is < 484 or > 65507)
            throw new ArgumentOutOfRangeException(nameof(TamanhoMaximoDoDatagrama));
        if (EnderecoDeEscuta.Port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(EnderecoDeEscuta));
        if (CapacidadeDaFila is < 1 or > 65536)
            throw new ArgumentOutOfRangeException(nameof(CapacidadeDaFila));
        if (LimiteDePacotesPorSegundoPorOrigem is < 1 or > 10000)
            throw new ArgumentOutOfRangeException(nameof(LimiteDePacotesPorSegundoPorOrigem));
        if (CapacidadeDeRajadaPorOrigem is < 1 or > 100000)
            throw new ArgumentOutOfRangeException(nameof(CapacidadeDeRajadaPorOrigem));
        if (MaximoDeOrigensMonitoradas is < 16 or > 65536)
            throw new ArgumentOutOfRangeException(nameof(MaximoDeOrigensMonitoradas));
        if (OrigensPermitidas is null || OrigensPermitidas.Count is < 1 or > 4096)
            throw new ArgumentException("Lista explícita de origens SNMP permitidas é obrigatória.", nameof(OrigensPermitidas));
        if (MaximoDeOrigensMonitoradas < OrigensPermitidas.Count)
            throw new ArgumentException("Cache do limitador deve cobrir todas as origens autorizadas.", nameof(MaximoDeOrigensMonitoradas));
        foreach (var origem in OrigensPermitidas)
        {
            if (origem is null) throw new ArgumentException("Origem SNMP inválida.", nameof(OrigensPermitidas));
            var normalizada = origem.IsIPv4MappedToIPv6 ? origem.MapToIPv4() : origem;
            byte[] bytes = normalizada.GetAddressBytes();
            bool multicastOuReservado = normalizada.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                ? bytes[0] >= 224
                : normalizada.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && bytes[0] == 0xFF;
            if (normalizada.Equals(IPAddress.Any) || normalizada.Equals(IPAddress.IPv6Any) || multicastOuReservado)
                throw new ArgumentException("Origem SNMP deve ser endereço unicast específico.", nameof(OrigensPermitidas));
        }
    }
}
