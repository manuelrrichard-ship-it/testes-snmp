using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.Services;

public static partial class DescobridorDeHosts
{
    private const int MinPrefix = 22;
    private const int PingTimeoutMs = 700;
    private const int Parallelism = 96;
    private const int MaximumNeighbourOutput = 2 * 1024 * 1024;

    [GeneratedRegex(@"(?<ip>\d{1,3}(?:\.\d{1,3}){3})\s+(?<mac>(?:[0-9a-fA-F]{2}[:-]){5}[0-9a-fA-F]{2})")]
    private static partial Regex ArpWindowsLine();

    [GeneratedRegex(@"(?<ip>\d{1,3}(?:\.\d{1,3}){3})\s+dev\s+(?<interface>\S+)\s+lladdr\s+(?<mac>(?:[0-9a-fA-F]{2}:){5}[0-9a-fA-F]{2})(?:\s+(?<state>\S+))?")]
    private static partial Regex ArpLinuxLine();

    [GeneratedRegex(@"\?\s+\((?<ip>\d{1,3}(?:\.\d{1,3}){3})\)\s+at\s+(?<mac>(?:[0-9a-fA-F]{2}:){5}[0-9a-fA-F]{2})\s+on\s+(?<interface>\S+)")]
    private static partial Regex ArpMacLine();

    [GeneratedRegex(@"(?<ip>[0-9a-fA-F:]{2,}(?:%[0-9A-Za-z_.-]+)?)")]
    private static partial Regex EnderecoIpv6Line();

    [GeneratedRegex(@"(?<mac>(?:[0-9a-fA-F]{2}[:-]){5}[0-9a-fA-F]{2})")]
    private static partial Regex ExpressaoEnderecoFisico();

    public static async Task<ResultadoDeDescoberta> DescobrirAsync(
        IPAddress local, int prefix, string selfMac, IProgress<double> progress, string authorizationScope, CancellationToken ct)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarDiagnostico, authorizationScope);
        if (local.AddressFamily != AddressFamily.InterNetwork || prefix >= 31 || prefix <= 0)
            return new ResultadoDeDescoberta([], false, prefix);

        bool clamped = prefix < MinPrefix;
        int used = Math.Max(prefix, MinPrefix);
        uint self = UtilitarioIp.ConverterParaInteiro(local);
        uint mask = uint.MaxValue << (32 - used);
        uint network = self & mask;
        uint broadcast = network | ~mask;
        var targets = new List<uint>();
        for (uint address = network + 1; address < broadcast; address++) targets.Add(address);

        var replies = new ConcurrentDictionary<uint, double>();
        int proximo = -1;
        int concluidos = 0;
        int quantidadeTrabalhadores = Math.Min(Parallelism, targets.Count);
        var trabalhadores = new Task[quantidadeTrabalhadores];

        for (int i = 0; i < trabalhadores.Length; i++)
            trabalhadores[i] = ExecutarTrabalhadorAsync();

        await Task.WhenAll(trabalhadores).ConfigureAwait(false);

        async Task ExecutarTrabalhadorAsync()
        {
            while (!ct.IsCancellationRequested)
            {
                int indice = Interlocked.Increment(ref proximo);
                if (indice >= targets.Count) return;

                uint address = targets[indice];
                if (address != self)
                {
                    double rtt = await SondaDeLatencia.TestarPingAsync(
                        UtilitarioIp.ConverterDeInteiro(address), PingTimeoutMs).ConfigureAwait(false);
                    if (!double.IsNaN(rtt)) replies[address] = rtt;
                }

                int totalConcluido = Interlocked.Increment(ref concluidos);
                if (totalConcluido % 8 == 0 || totalConcluido == targets.Count)
                    progress.Report((double)totalConcluido / targets.Count);
            }
        }
        ct.ThrowIfCancellationRequested();
        var neighbours = await LerTabelaDeVizinhosAsync(ct).ConfigureAwait(false);
        var addresses = new SortedSet<uint>(replies.Keys) { self };
        foreach (uint address in neighbours.Keys)
            if (address > network && address < broadcast) addresses.Add(address);

        var hosts = addresses.Select(address => new InformacaoDeHost(
            UtilitarioIp.ConverterDeInteiro(address),
            address == self ? selfMac : neighbours.GetValueOrDefault(address).Mac,
            address == self ? 0 : replies.TryGetValue(address, out double rtt) ? rtt : null)).ToList();

        return new ResultadoDeDescoberta(hosts, clamped, used);
    }

    public static async Task<IReadOnlyList<VizinhoDeRede>> ConsultarVizinhosAsync(CancellationToken cancellationToken)
    {
        var tabelaIpv4 = await LerTabelaDeVizinhosAsync(cancellationToken).ConfigureAwait(false);
        var resultado = tabelaIpv4.Select(item => new VizinhoDeRede(
            UtilitarioIp.ConverterDeInteiro(item.Key),
            item.Value.Mac,
            item.Value.Interface,
            "Desconhecido")).ToList();

        resultado.AddRange(await LerTabelaDeVizinhosIpv6Async(cancellationToken).ConfigureAwait(false));
        return resultado
            .GroupBy(vizinho => (vizinho.Endereco, vizinho.EnderecoFisico, vizinho.Interface))
            .Select(grupo => grupo.First())
            .ToArray();
    }

    private static async Task<IReadOnlyList<VizinhoDeRede>> LerTabelaDeVizinhosIpv6Async(CancellationToken ct)
    {
        var comando = MontarComandoDaTabelaDeVizinhosIpv6();
        if (comando is null) return [];

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var inicio = new ProcessStartInfo(comando.Value.Executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = false,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (string argumento in comando.Value.Arguments) inicio.ArgumentList.Add(argumento);
            using var processo = Process.Start(inicio);
            if (processo is null) return [];

            string? saida;
            try
            {
                saida = await LerSaidaLimitadaAsync(processo.StandardOutput, timeout.Token).ConfigureAwait(false);
                if (saida is null)
                {
                    EncerrarProcessoSeAtivo(processo);
                    return [];
                }
                await processo.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                EncerrarProcessoSeAtivo(processo);
                return [];
            }

            if (processo.ExitCode != 0) return [];

            var resultado = new List<VizinhoDeRede>();
            string interfaceAtual = "desconhecida";
            foreach (string linha in saida.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var interfaceWindows = Regex.Match(linha, @"^\s*Interface\s+(?<id>\d+)", RegexOptions.IgnoreCase);
                if (interfaceWindows.Success) interfaceAtual = $"Interface {interfaceWindows.Groups["id"].Value}";

                Match correspondenciaIp = EnderecoIpv6Line().Match(linha);
                Match correspondenciaMac = ExpressaoEnderecoFisico().Match(linha);
                if (!correspondenciaIp.Success || !correspondenciaMac.Success) continue;

                string enderecoTexto = correspondenciaIp.Groups["ip"].Value;
                int zona = enderecoTexto.IndexOf('%');
                if (zona >= 0) enderecoTexto = enderecoTexto[..zona];
                if (!IPAddress.TryParse(enderecoTexto, out var endereco)
                    || endereco.AddressFamily != AddressFamily.InterNetworkV6) continue;

                string mac = correspondenciaMac.Groups["mac"].Value.ToUpperInvariant().Replace('-', ':');
                if (mac is "00:00:00:00:00:00" or "FF:FF:FF:FF:FF:FF") continue;

                string interfaceNome = Regex.Match(linha, @"\bdev\s+(?<nome>\S+)").Groups["nome"].Value;
                if (interfaceNome.Length == 0)
                {
                    Match depoisDoMac = Regex.Match(linha, @"(?:[0-9a-fA-F]{2}[:-]){5}[0-9a-fA-F]{2}\s+(?<nome>(?:en|eth|wlan|wlp|ens|eno|bond|br)[A-Za-z0-9_.-]*)");
                    if (depoisDoMac.Success) interfaceNome = depoisDoMac.Groups["nome"].Value;
                }
                if (interfaceNome.Length == 0) interfaceNome = interfaceAtual;

                resultado.Add(new VizinhoDeRede(endereco, mac, interfaceNome, "Desconhecido"));
            }
            return resultado;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return [];
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (InvalidOperationException)
        {
            return [];
        }
    }

    private static async Task<string?> LerSaidaLimitadaAsync(StreamReader leitor, CancellationToken cancellationToken)
    {
        var saida = new StringBuilder();
        var buffer = new char[8192];
        int total = 0;

        while (true)
        {
            int lidos = await leitor.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (lidos == 0) return saida.ToString();

            total = checked(total + lidos);
            if (total > MaximumNeighbourOutput) return null;
            saida.Append(buffer, 0, lidos);
        }
    }

    private static void EncerrarProcessoSeAtivo(Process processo)
    {
        try
        {
            if (!processo.HasExited) processo.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
        }
    }

    private static async Task<Dictionary<uint, (string Mac, string Interface)>> LerTabelaDeVizinhosAsync(CancellationToken ct)
    {
        var result = new Dictionary<uint, (string Mac, string Interface)>();
        var command = MontarComandoDaTabelaDeVizinhos();
        if (command is null) return result;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var start = new ProcessStartInfo(command.Value.Executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = false,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (string argument in command.Value.Arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            if (process is null) return result;

            string? output;
            try
            {
                output = await LerSaidaLimitadaAsync(process.StandardOutput, timeout.Token).ConfigureAwait(false);
                if (output is null)
                {
                    EncerrarProcessoSeAtivo(process);
                    return result;
                }
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                EncerrarProcessoSeAtivo(process);
                return result;
            }

            if (process.ExitCode != 0) return result;

            Regex parser = OperatingSystem.IsWindows() ? ArpWindowsLine()
                : OperatingSystem.IsLinux() ? ArpLinuxLine()
                : ArpMacLine();

            foreach (Match match in parser.Matches(output))
            {
                if (!IPAddress.TryParse(match.Groups["ip"].Value, out var ip)
                    || ip.AddressFamily != AddressFamily.InterNetwork) continue;

                string mac = match.Groups["mac"].Value.ToUpperInvariant().Replace('-', ':');
                if (mac.StartsWith("FF:FF", StringComparison.Ordinal)
                    || mac.StartsWith("01:00:5E", StringComparison.Ordinal)
                    || mac == "00:00:00:00:00:00") continue;

                string interfaceName = match.Groups["interface"].Success ? match.Groups["interface"].Value : "";
                result[UtilitarioIp.ConverterParaInteiro(ip)] = (mac, interfaceName);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        return result;
    }

    private static (string Executable, string[] Arguments)? MontarComandoDaTabelaDeVizinhosIpv6()
    {
        if (OperatingSystem.IsWindows())
        {
            string executavel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "netsh.exe");
            return File.Exists(executavel) ? (executavel, ["interface", "ipv6", "show", "neighbors"]) : null;
        }

        if (OperatingSystem.IsLinux())
        {
            string? executavel = new[] { "/usr/sbin/ip", "/sbin/ip", "/usr/bin/ip" }.FirstOrDefault(File.Exists);
            return executavel is null ? null : (executavel, ["-6", "neigh", "show"]);
        }

        if (OperatingSystem.IsMacOS())
            return File.Exists("/usr/sbin/ndp") ? ("/usr/sbin/ndp", ["-an"]) : null;

        return null;
    }

    private static (string Executable, string[] Arguments)? MontarComandoDaTabelaDeVizinhos()
    {
        if (OperatingSystem.IsWindows())
        {
            string executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "arp.exe");
            return File.Exists(executable) ? (executable, ["-a"]) : null;
        }

        if (OperatingSystem.IsLinux())
        {
            string? executable = new[] { "/usr/sbin/ip", "/sbin/ip", "/usr/bin/ip" }.FirstOrDefault(File.Exists);
            return executable is null ? null : (executable, ["-4", "neigh", "show"]);
        }

        if (OperatingSystem.IsMacOS())
            return File.Exists("/usr/sbin/arp") ? ("/usr/sbin/arp", ["-an"]) : null;

        return null;
    }
}


public sealed class LeitorDeVizinhosDaPlataforma : ILeitorDeVizinhosDeRede
{
    public Task<IReadOnlyList<VizinhoDeRede>> ConsultarAsync(CancellationToken cancellationToken) =>
        DescobridorDeHosts.ConsultarVizinhosAsync(cancellationToken);
}
