using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.Services;

public sealed class VerificadorDePortas
{
    public async Task<ResumoDaVerificacao> VerificarAsync(
        IPAddress target,
        IReadOnlyList<int> ports,
        IProgress<(int Done, int Total, int Open)> progress,
        IProgress<PortaAberta> found,
        string authorizationScope,
        CancellationToken ct,
        int concurrency = 256,
        int timeoutMs = 800)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(ports);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(found);
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarDiagnostico, authorizationScope);
        if (concurrency is < 1 or > 512) throw new ArgumentOutOfRangeException(nameof(concurrency), "A concorrência deve estar entre 1 e 512.");
        if (timeoutMs is < 100 or > 30000) throw new ArgumentOutOfRangeException(nameof(timeoutMs), "O timeout deve estar entre 100 e 30000 ms.");

        int[] alvos = ports.Distinct().ToArray();
        if (alvos.Any(porta => porta is < 1 or > 65535))
            throw new ArgumentOutOfRangeException(nameof(ports), "Todas as portas devem estar entre 1 e 65535.");

        var sw = Stopwatch.StartNew();
        if (alvos.Length == 0)
        {
            progress.Report((0, 0, 0));
            return new ResumoDaVerificacao(0, 0, 0, 0, sw.Elapsed);
        }

        int proximo = -1;
        int concluidos = 0;
        int abertas = 0;
        int fechadas = 0;
        int filtradas = 0;
        int quantidadeTrabalhadores = Math.Min(concurrency, alvos.Length);
        var trabalhadores = new Task[quantidadeTrabalhadores];

        for (int i = 0; i < trabalhadores.Length; i++)
            trabalhadores[i] = ExecutarTrabalhadorAsync();

        await Task.WhenAll(trabalhadores).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        progress.Report((concluidos, alvos.Length, Volatile.Read(ref abertas)));
        return new ResumoDaVerificacao(alvos.Length, abertas, fechadas, filtradas, sw.Elapsed);

        async Task ExecutarTrabalhadorAsync()
        {
            while (!ct.IsCancellationRequested)
            {
                int indice = Interlocked.Increment(ref proximo);
                if (indice >= alvos.Length) return;

                int porta = alvos[indice];
                try
                {
                    var (estado, rtt, banner) = await TestarPortaAsync(target, porta, timeoutMs, ct).ConfigureAwait(false);
                    switch (estado)
                    {
                        case EstadoDaPorta.Open:
                            Interlocked.Increment(ref abertas);
                            found.Report(new PortaAberta(porta, NomesDeServicos.ObterNome(porta), banner, NomesDeServicos.ObterNota(porta), rtt));
                            break;
                        case EstadoDaPorta.Closed:
                            Interlocked.Increment(ref fechadas);
                            break;
                        default:
                            Interlocked.Increment(ref filtradas);
                            break;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                finally
                {
                    int totalConcluido = Interlocked.Increment(ref concluidos);
                    if (totalConcluido % 16 == 0 || totalConcluido == alvos.Length)
                        progress.Report((totalConcluido, alvos.Length, Volatile.Read(ref abertas)));
                }
            }
        }
    }

    private static async Task<(EstadoDaPorta State, double RttMs, string? Banner)> TestarPortaAsync(
        IPAddress ip, int port, int timeoutMs, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        using var client = new TcpClient(ip.AddressFamily);
        var sw = Stopwatch.StartNew();

        try
        {
            await client.ConnectAsync(ip, port, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return (EstadoDaPorta.Filtered, 0, null);
        }
        catch (SocketException ex)
        {
            return (ex.SocketErrorCode == SocketError.ConnectionRefused ? EstadoDaPorta.Closed : EstadoDaPorta.Filtered, 0, null);
        }
        catch
        {
            return (EstadoDaPorta.Filtered, 0, null);
        }

        sw.Stop();
        string? banner = await LerIdentificacaoDoServicoAsync(client, ip, port, ct).ConfigureAwait(false);
        return (EstadoDaPorta.Open, sw.Elapsed.TotalMilliseconds, banner);
    }

    private static readonly int[] HttpPorts = [80, 81, 8000, 8080, 8081, 8888, 9090];
    private static readonly int[] TlsPorts = [443, 465, 636, 993, 995, 8443];

    private static async Task<string?> LerIdentificacaoDoServicoAsync(TcpClient client, IPAddress ip, int port, CancellationToken ct)
    {
        if (TlsPorts.Contains(port)) return null;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(900);
            var stream = client.GetStream();

            bool http = HttpPorts.Contains(port);
            if (http)
            {
                var request = Encoding.ASCII.GetBytes($"HEAD / HTTP/1.0\r\nHost: {ip}\r\nUser-Agent: Netgatewaysaver\r\n\r\n");
                await stream.WriteAsync(request, cts.Token).ConfigureAwait(false);
            }

            var buffer = new byte[512];
            int read = await stream.ReadAsync(buffer, cts.Token).ConfigureAwait(false);
            return SanitizarResposta(buffer, read, http);
        }
        catch
        {
            return null;
        }
    }

    private static string? SanitizarResposta(byte[] buffer, int count, bool http)
    {
        if (count <= 0) return null;

        var lines = Encoding.Latin1.GetString(buffer, 0, count)
            .Split('\n')
            .Select(l => new string(l.Where(c => c is >= ' ' and <= '~').ToArray()).Trim())
            .Where(l => l.Length > 0)
            .ToList();
        if (lines.Count == 0) return null;

        string pick = lines[0];
        if (http)
        {
            var server = lines.FirstOrDefault(l => l.StartsWith("Server:", StringComparison.OrdinalIgnoreCase));
            if (server is not null) pick = server;
        }
        return pick.Length > 90 ? pick[..90] : pick;
    }
}

public static class ListaDePortas
{
    public static readonly int[] Quick = [21, 22, 23, 25, 53, 80, 110, 135, 139, 143, 443, 445, 3389, 8080, 8443];

    public static readonly int[] Equipment =
        [21, 22, 23, 25, 53, 80, 81, 179, 443, 514, 830, 2000, 4786, 5900, 7547, 8000, 8080, 8081, 8443, 8888, 9090];

    public static IReadOnlyList<int> ObterPredefinicao(int index, string custom) => index switch
    {
        0 => Quick,
        1 => Equipment,
        2 => Enumerable.Range(1, 1024).ToArray(),
        3 => Enumerable.Range(1, 65535).ToArray(),
        _ => Analisar(custom)
    };

    public static IReadOnlyList<int> Analisar(string text)
    {
        var set = new SortedSet<int>();
        foreach (var token in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = token.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length == 1 && int.TryParse(parts[0], out int single) && single is >= 1 and <= 65535)
            {
                set.Add(single);
            }
            else if (parts.Length == 2
                     && int.TryParse(parts[0], out int a) && int.TryParse(parts[1], out int b)
                     && a is >= 1 and <= 65535 && b is >= 1 and <= 65535 && a <= b)
            {
                for (int p = a; p <= b; p++) set.Add(p);
            }
            else
            {
                throw new FormatException($"Porta ou intervalo inválido: \"{token}\". Use números de 1 a 65535, como 22,80,8000-8100.");
            }
        }

        if (set.Count == 0) throw new FormatException("Informe ao menos uma porta.");
        return set.ToList();
    }
}

public static class NomesDeServicos
{
    private static readonly Dictionary<int, string> Names = new()
    {
        [20] = "FTP-data", [21] = "FTP", [22] = "SSH", [23] = "Telnet", [25] = "SMTP", [53] = "DNS",
        [69] = "TFTP", [80] = "HTTP", [81] = "HTTP-alt", [110] = "POP3", [111] = "RPC", [123] = "NTP",
        [135] = "MS-RPC", [139] = "NetBIOS", [143] = "IMAP", [161] = "SNMP", [179] = "BGP", [389] = "LDAP",
        [443] = "HTTPS", [445] = "SMB", [465] = "SMTPS", [514] = "Syslog/RSH", [515] = "LPD", [587] = "SMTP",
        [636] = "LDAPS", [830] = "NETCONF", [873] = "rsync", [993] = "IMAPS", [995] = "POP3S", [1080] = "SOCKS",
        [1433] = "SQL Server", [1521] = "Oracle", [1723] = "PPTP", [2000] = "Cisco SCCP", [2049] = "NFS",
        [3306] = "MySQL", [3389] = "RDP", [4786] = "Cisco Smart Install", [5060] = "SIP", [5432] = "PostgreSQL",
        [5900] = "VNC", [5985] = "WinRM", [6379] = "Redis", [7547] = "TR-069", [8000] = "HTTP-alt",
        [8080] = "HTTP-alt", [8081] = "HTTP-alt", [8443] = "HTTPS-alt", [8888] = "HTTP-alt", [9090] = "HTTP-alt",
        [9100] = "JetDirect", [27017] = "MongoDB"
    };

    private static readonly Dictionary<int, string> Notes = new()
    {
        [21] = "FTP sem criptografia; prefira SFTP",
        [23] = "Telnet sem criptografia; prefira SSH",
        [80] = "HTTP sem TLS",
        [81] = "HTTP sem TLS",
        [8000] = "HTTP sem TLS",
        [8080] = "HTTP sem TLS",
        [8081] = "HTTP sem TLS",
        [8888] = "HTTP sem TLS",
        [9090] = "HTTP sem TLS",
        [135] = "Serviço do Windows exposto",
        [139] = "Serviço do Windows exposto",
        [445] = "SMB exposto",
        [3389] = "Área de trabalho remota exposta",
        [4786] = "Smart Install ativo; desative se não for usado",
        [5900] = "VNC costuma ter autenticação fraca",
        [7547] = "Gerência remota TR-069"
    };

    public static string ObterNome(int port) => Names.GetValueOrDefault(port, "—");

    public static string? ObterNota(int port) => Notes.GetValueOrDefault(port);
}

public static class PoliticaDeAlvos
{

    public static bool EhPermitido(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        if (b[0] == 0 || b[0] >= 224) return false;
        if (b[0] == 255 && b[1] == 255 && b[2] == 255 && b[3] == 255) return false;
        return true;
    }

    public static bool EhPublico(IPAddress ip)
    {
        if (!EhPermitido(ip) || IPAddress.IsLoopback(ip)) return false;
        var b = ip.GetAddressBytes();
        bool privado = b[0] == 10
            || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 100 && b[1] is >= 64 and <= 127);
        return !privado;
    }

    public static async Task<IPAddress> ResolverAsync(string input, CancellationToken ct)
    {
        input = input.Trim();
        if (input.Length == 0)
            throw new InvalidOperationException("Informe o IP ou o nome do equipamento.");

        if (!IPAddress.TryParse(input, out var ip))
        {
            try
            {
                var addresses = await Dns.GetHostAddressesAsync(input, ct).ConfigureAwait(false);
                ip = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            }
            catch (SocketException) { ip = null; }
            if (ip is null) throw new InvalidOperationException($"Não foi possível resolver \"{input}\" para um IPv4.");
        }

        if (!EhPermitido(ip))
            throw new InvalidOperationException("O destino precisa ser um endereço IPv4 unicast válido.");
        if (EhPublico(ip))
            SessaoAplicacao.Exigir(PermissaoAplicacao.AlterarConfiguracaoDeRede, $"alvo-publico:{ip}");
        return ip;
    }
}

