using System.Net;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public static class MotorDeRoteamento
{
    public static CaminhoDeRoteamento? CalcularCaminhoMinimo(IEnumerable<LigacaoDeRoteamento> source, string origin, string destination)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (string.IsNullOrWhiteSpace(origin) || string.IsNullOrWhiteSpace(destination)) return null;

        var edges = source
            .Where(edge => edge is not null
                && edge.Cost >= 0
                && !string.IsNullOrWhiteSpace(edge.From)
                && !string.IsNullOrWhiteSpace(edge.To))
            .ToList();

        if (origin.Equals(destination, StringComparison.OrdinalIgnoreCase))
            return new CaminhoDeRoteamento([origin], 0, 0, "Local");

        var adjacency = edges
            .GroupBy(edge => edge.From, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);

        var distances = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            [origin] = 0
        };
        var previous = new Dictionary<string, LigacaoDeRoteamento>(StringComparer.OrdinalIgnoreCase);
        var filaPrioridade = new PriorityQueue<string, long>();
        filaPrioridade.Enqueue(origin, 0);

        while (filaPrioridade.TryDequeue(out string? atual, out long custoAtual))
        {
            if (atual is null) continue;
            if (!distances.TryGetValue(atual, out long melhorCusto) || custoAtual != melhorCusto)
                continue;

            if (atual.Equals(destination, StringComparison.OrdinalIgnoreCase))
                break;

            if (!adjacency.TryGetValue(atual, out var saidas))
                continue;

            foreach (var enlace in saidas)
            {
                if (custoAtual > long.MaxValue - enlace.Cost)
                    continue;

                long novoCusto = custoAtual + enlace.Cost;
                if (distances.TryGetValue(enlace.To, out long custoConhecido) && novoCusto >= custoConhecido)
                    continue;

                distances[enlace.To] = novoCusto;
                previous[enlace.To] = enlace;
                filaPrioridade.Enqueue(enlace.To, novoCusto);
            }
        }

        if (!distances.TryGetValue(destination, out long custoTotal))
            return null;

        var caminho = new List<string> { destination };
        var enlacesUtilizados = new List<LigacaoDeRoteamento>();
        string cursor = destination;
        while (!cursor.Equals(origin, StringComparison.OrdinalIgnoreCase))
        {
            if (!previous.TryGetValue(cursor, out var enlaceAnterior))
                return null;

            enlacesUtilizados.Add(enlaceAnterior);
            cursor = enlaceAnterior.From;
            caminho.Add(cursor);
        }

        caminho.Reverse();
        enlacesUtilizados.Reverse();

        double[] capacidadesConhecidas = enlacesUtilizados
            .Where(edge => edge.CapacityBps > 0 && double.IsFinite(edge.CapacityBps))
            .Select(edge => edge.CapacityBps)
            .ToArray();
        double gargalo = capacidadesConhecidas.Length == 0 ? 0 : capacidadesConhecidas.Min();

        string[] protocolos = enlacesUtilizados.Select(edge => edge.Protocol)
            .Where(protocol => !string.IsNullOrWhiteSpace(protocol))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        string protocolo = protocolos.Length switch
        {
            0 => "Desconhecido",
            1 => protocolos[0],
            _ => "Misto"
        };

        return new CaminhoDeRoteamento(caminho, custoTotal, gargalo, protocolo);
    }

    public static bool EhEnderecoIp(string value) => IPAddress.TryParse(value, out _);

    public static bool EhIpv4(string value) => IPAddress.TryParse(value, out var address)
        && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;

    public static string NormalizarMac(string value) => new(value.Where(Uri.IsHexDigit).Select(char.ToLowerInvariant).ToArray());

    public static int ObterPrefixoIpv4(string mask)
    {
        if (!IPAddress.TryParse(mask, out var enderecoMascara)
            || enderecoMascara.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return -1;

        int prefixLength = 0;
        bool encontrouBitZero = false;
        foreach (byte octeto in enderecoMascara.GetAddressBytes())
        {
            for (int bit = 7; bit >= 0; bit--)
            {
                bool ligado = (octeto & (1 << bit)) != 0;
                if (ligado && encontrouBitZero) return -1;
                if (ligado) prefixLength++;
                else encontrouBitZero = true;
            }
        }

        return prefixLength;
    }

    public static bool EnderecoPertenceAoPrefixo(string address, string destination, string mask)
    {
        if (!IPAddress.TryParse(address, out var ip) || !IPAddress.TryParse(destination, out var net)
            || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork
            || net.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork
            || ObterPrefixoIpv4(mask) < 0)
            return false;

        var a = ip.GetAddressBytes();
        var n = net.GetAddressBytes();
        var b = IPAddress.Parse(mask).GetAddressBytes();
        for (int i = 0; i < 4; i++)
            if ((a[i] & b[i]) != (n[i] & b[i])) return false;

        return true;
    }
}
