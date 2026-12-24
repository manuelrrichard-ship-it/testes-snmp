using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.Services;

public sealed record InformacaoPortaNmap(int Port, string Protocol, string State, string Service, string Version);

public sealed class ResultadoHostNmap
{
    public required string Ip { get; init; }
    public string Mac { get; init; } = "";
    public string Vendor { get; init; } = "";
    public string Hostname { get; init; } = "";
    public string OsName { get; init; } = "";
    public int OsAccuracy { get; init; }
    public double? LatencyMs { get; init; }
    public IReadOnlyList<InformacaoPortaNmap> Ports { get; init; } = [];

    public string Label => Hostname.Length > 0 ? Hostname : "—";
    public string MacText => Mac.Length == 0 ? "—" : Vendor.Length > 0 ? $"{Mac} ({Vendor})" : Mac;
    public string OsText => OsName.Length == 0 ? "—" : OsAccuracy > 0 ? $"{OsName} ({OsAccuracy}%)" : OsName;
    public string OpenPortsText
    {
        get
        {
            int open = Ports.Count(p => p.State == "open");
            return open == 0 ? "—" : $"{open} abertas";
        }
    }
    public string LatencyText => LatencyMs is { } ms ? $"{ms:0.#} ms" : "—";
}

public sealed record ResumoExecucaoNmap(int HostsUp, TimeSpan Elapsed, string? Warnings, int ExitCode);

public static class LocalizadorNmap
{
    public static string? Localizar(string? configured)
    {
        string executable = OperatingSystem.IsWindows() ? "nmap.exe" : "nmap";
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (!string.IsNullOrWhiteSpace(configured))
        {
            string path = configured.Trim().Trim('"');
            if (Path.IsPathFullyQualified(path) && File.Exists(path)
                && string.Equals(Path.GetFileName(path), executable, comparison))
                return Path.GetFullPath(path);

            if (Path.IsPathFullyQualified(path) && Directory.Exists(path))
            {
                string candidate = Path.Combine(path, executable);
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
        }

        IEnumerable<string> candidates;
        if (OperatingSystem.IsWindows())
        {
            string[] roots =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            ];
            candidates = roots.Where(root => !string.IsNullOrWhiteSpace(root))
                .Select(root => Path.Combine(root, "Nmap", executable));
        }
        else if (OperatingSystem.IsMacOS())
        {
            candidates = ["/opt/homebrew/bin/nmap", "/usr/local/bin/nmap", "/usr/bin/nmap"];
        }
        else if (OperatingSystem.IsLinux())
        {
            candidates = ["/usr/bin/nmap", "/usr/local/bin/nmap", "/snap/bin/nmap"];
        }
        else
        {
            return null;
        }

        return candidates.FirstOrDefault(File.Exists) is { } found ? Path.GetFullPath(found) : null;
    }
}

public sealed class LocalizadorDeNmapDaPlataforma : ILocalizadorDeNmap
{
    public string? Localizar(string? caminhoConfigurado) => LocalizadorNmap.Localizar(caminhoConfigurado);
}

public static class PerfisNmap
{
    public const int Count = 6;

    private static readonly string EquipmentPorts =
        string.Join(',', ListaDePortas.Equipment.Concat([161, 2000, 4786]).Distinct().Order());

    public static List<string> MontarArgumentos(int profile, string customPorts, string target)
    {
        var args = new List<string> { "-T4", "--host-timeout", "90s", "--stats-every", "2s", "-oX", "-" };

        string? ports = string.IsNullOrWhiteSpace(customPorts) ? null : string.Join(',', ListaDePortas.Analisar(customPorts));
        void PortsOr(string fallbackFlag, string? fallbackValue = null)
        {
            if (ports is not null) args.AddRange(["-p", ports]);
            else if (fallbackValue is not null) args.AddRange([fallbackFlag, fallbackValue]);
            else args.Add(fallbackFlag);
        }

        switch (profile)
        {
            case 0:
                args.Add("-sn");
                break;
            case 1:
                PortsOr("-F");
                args.Add("--open");
                break;
            case 2:
                args.AddRange(["-p", ports ?? EquipmentPorts, "--open"]);
                break;
            case 3:
                args.AddRange(["-sU", "-p", ports ?? "161", "--open", "--max-retries", "1"]);
                break;
            case 4:
                args.AddRange(["-sV", "--version-light"]);
                PortsOr("-F");
                args.Add("--open");
                break;
            case 5:
                args.AddRange(["-O", "--osscan-limit"]);
                PortsOr("-F");
                args.Add("--open");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(profile));
        }

        args.Add(target);
        return args;
    }
}

public static class AlvosNmap
{

    public static async Task<string> ResolverAlvoAsync(string input, CancellationToken ct)
    {
        input = input.Trim();
        if (input.Length == 0) throw new InvalidOperationException("Informe um IP, nome ou rede (ex.: 192.168.0.0/24).");

        int slash = input.IndexOf('/');
        if (slash < 0) return (await PoliticaDeAlvos.ResolverAsync(input, ct)).ToString();

        if (!IPAddress.TryParse(input[..slash], out var baseIp) || baseIp.AddressFamily != AddressFamily.InterNetwork
            || !int.TryParse(input[(slash + 1)..], out int prefix) || prefix is < 20 or > 32)
            throw new InvalidOperationException("Rede inválida. Use IPv4 com prefixo de /20 a /32, como 192.168.0.0/24.");

        uint mask = uint.MaxValue << (32 - prefix);
        uint network = UtilitarioIp.ConverterParaInteiro(baseIp) & mask;
        uint last = network | ~mask;

        var primeiro = UtilitarioIp.ConverterDeInteiro(network);
        var ultimo = UtilitarioIp.ConverterDeInteiro(last);
        if (!PoliticaDeAlvos.EhPermitido(primeiro) || !PoliticaDeAlvos.EhPermitido(ultimo))
            throw new InvalidOperationException("A faixa deve conter somente endereços IPv4 unicast válidos.");
        string faixa = $"{primeiro}/{prefix}";
        if (PoliticaDeAlvos.EhPublico(primeiro) || PoliticaDeAlvos.EhPublico(ultimo))
            SessaoAplicacao.Exigir(PermissaoAplicacao.AlterarConfiguracaoDeRede, $"alvo-publico:{faixa}");
        return faixa;
    }
}

public sealed class ExecutorNmap
{
    public async Task<ResumoExecucaoNmap> ExecutarAsync(
        string nmapPath, IReadOnlyList<string> arguments,
        IProgress<double> progress, IProgress<ResultadoHostNmap> hostFound, string authorizationScope, CancellationToken ct)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarDiagnostico, authorizationScope);
        string executavelEsperado = OperatingSystem.IsWindows() ? "nmap.exe" : "nmap";
        StringComparison comparacao = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.IsNullOrWhiteSpace(nmapPath) || !Path.IsPathFullyQualified(nmapPath)
            || !string.Equals(Path.GetFileName(nmapPath), executavelEsperado, comparacao)
            || !File.Exists(nmapPath))
            throw new InvalidOperationException($"O Nmap deve ser iniciado por um caminho absoluto para um executável '{executavelEsperado}' existente e selecionado pelo operador.");

        var sw = Stopwatch.StartNew();

        var psi = new ProcessStartInfo(Path.GetFullPath(nmapPath))
        {
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(nmapPath))!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in arguments) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        if (!process.Start()) throw new InvalidOperationException("Não foi possível iniciar o nmap.");

        using var registration = ct.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) {                   }
        });

        var stderr = process.StandardError.ReadToEndAsync(ct);
        int hosts = 0;

        await Task.Run(() =>
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            try
            {
                using var reader = XmlReader.Create(process.StandardOutput, settings);
                reader.MoveToContent();

                while (!reader.EOF)
                {
                    if (reader.NodeType == XmlNodeType.Element && reader.Name == "host")
                    {
                        var element = (XElement)XNode.ReadFrom(reader);
                        if (ParseHost(element) is { } host)
                        {
                            hosts++;
                            hostFound.Report(host);
                        }
                    }
                    else if (reader.NodeType == XmlNodeType.Element && reader.Name == "taskprogress")
                    {
                        if (double.TryParse(reader.GetAttribute("percent"), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out double percent))
                            progress.Report(Math.Clamp(percent / 100.0, 0, 1));
                        reader.Read();
                    }
                    else
                    {
                        reader.Read();
                    }
                }
            }
            catch (XmlException)
            {

            }
        }, CancellationToken.None);

        await process.WaitForExitAsync(CancellationToken.None);
        string errors = await stderr.WaitAsync(TimeSpan.FromSeconds(2)).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : "");

        ct.ThrowIfCancellationRequested();
        progress.Report(1);

        string? warning = string.IsNullOrWhiteSpace(errors)
            ? null
            : string.Join(' ', errors.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(3));

        return new ResumoExecucaoNmap(hosts, sw.Elapsed, warning, process.ExitCode);
    }

    private static ResultadoHostNmap? ParseHost(XElement host)
    {
        if ((string?)host.Element("status")?.Attribute("state") != "up") return null;

        var addresses = host.Elements("address").ToList();
        var ip = addresses.FirstOrDefault(a => (string?)a.Attribute("addrtype") is "ipv4" or "ipv6");
        if (ip is null) return null;
        var mac = addresses.FirstOrDefault(a => (string?)a.Attribute("addrtype") == "mac");

        string hostname = host.Element("hostnames")?.Elements("hostname")
            .Select(h => (string?)h.Attribute("name"))
            .FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? "";

        var ports = new List<InformacaoPortaNmap>();
        foreach (var p in host.Element("ports")?.Elements("port") ?? [])
        {
            if (!int.TryParse((string?)p.Attribute("portid"), out int number)) continue;

            var service = p.Element("service");
            string version = string.Join(' ', new[]
            {
                (string?)service?.Attribute("product"),
                (string?)service?.Attribute("version"),
                (string?)service?.Attribute("extrainfo")
            }.Where(x => !string.IsNullOrWhiteSpace(x)));

            ports.Add(new InformacaoPortaNmap(
                number,
                (string?)p.Attribute("protocol") ?? "tcp",
                (string?)p.Element("state")?.Attribute("state") ?? "?",
                (string?)service?.Attribute("name") ?? "",
                version));
        }

        var os = host.Element("os")?.Elements("osmatch").FirstOrDefault();
        double? latency = double.TryParse((string?)host.Element("times")?.Attribute("srtt"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double micro)
            ? micro / 1000.0
            : null;

        return new ResultadoHostNmap
        {
            Ip = (string)ip.Attribute("addr")!,
            Mac = (string?)mac?.Attribute("addr") ?? "",
            Vendor = (string?)mac?.Attribute("vendor") ?? "",
            Hostname = hostname,
            OsName = (string?)os?.Attribute("name") ?? "",
            OsAccuracy = int.TryParse((string?)os?.Attribute("accuracy"), out int acc) ? acc : 0,
            LatencyMs = latency,
            Ports = ports.OrderBy(x => x.Port).ToList()
        };
    }
}
