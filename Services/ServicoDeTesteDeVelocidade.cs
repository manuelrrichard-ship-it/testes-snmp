using System.Diagnostics;
using System.Net.Http;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed partial class ServicoDeTesteDeVelocidade
{
    private const string DownUrl = "https://speed.cloudflare.com/__down?bytes=25000000";
    private const string UpUrl = "https://speed.cloudflare.com/__up";
    private const int Streams = 4;
    private static readonly TimeSpan PhaseLength = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan Warmup = TimeSpan.FromSeconds(1);

    private static readonly HttpClient Http = CriarClienteHttp();

    private static HttpClient CriarClienteHttp()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Netgatewaysaver/2.0");
        return client;
    }

    private sealed class ContadorDeBytes { public long Bytes; }

    private delegate Task Trabalhador(ContadorDeBytes counter, CancellationToken ct);

    public async Task<ResultadoDeVelocidade> ExecutarAsync(IProgress<ProgressoDeVelocidade> progress, CancellationToken ct)
    {
        double down = await MedirAsync("Baixando", 0.0, TrabalhadorDeDownload, progress, ct);
        double up = await MedirAsync("Enviando", 0.5, TrabalhadorDeEnvio, progress, ct);
        return new ResultadoDeVelocidade(DateTime.Now, down, up);
    }

    private static async Task<double> MedirAsync(
        string phase, double baseFraction, Trabalhador worker, IProgress<ProgressoDeVelocidade> progress, CancellationToken ct)
    {
        var counter = new ContadorDeBytes();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(PhaseLength);

        var sw = Stopwatch.StartNew();
        var tasks = Enumerable.Range(0, Streams).Select(_ => ExecutarComSeguranca(worker, counter, cts)).ToArray();

        long warmBytes = 0;
        TimeSpan warmAt = TimeSpan.Zero;
        bool warmed = false;

        double Rate(long bytes)
        {
            if (warmed && sw.Elapsed > warmAt)
                return (bytes - warmBytes) * 8 / 1e6 / (sw.Elapsed - warmAt).TotalSeconds;
            return sw.Elapsed.TotalSeconds > 0 ? bytes * 8 / 1e6 / sw.Elapsed.TotalSeconds : 0;
        }

        while (!cts.IsCancellationRequested)
        {
            try { await Task.Delay(250, cts.Token); }
            catch (OperationCanceledException) { break; }

            long bytes = Interlocked.Read(ref counter.Bytes);
            if (!warmed && sw.Elapsed >= Warmup)
            {
                warmed = true;
                warmBytes = bytes;
                warmAt = sw.Elapsed;
            }

            double fraction = baseFraction + 0.5 * Math.Min(1.0, sw.Elapsed / PhaseLength);
            progress.Report(new ProgressoDeVelocidade(phase, Rate(bytes), fraction));
        }

        await Task.WhenAll(tasks);
        ct.ThrowIfCancellationRequested();

        long total = Interlocked.Read(ref counter.Bytes);
        if (total == 0)
            throw new InvalidOperationException("O servidor de teste não respondeu. Verifique a conexão e o firewall.");

        return Rate(total);
    }

    private static async Task ExecutarComSeguranca(Trabalhador worker, ContadorDeBytes counter, CancellationTokenSource cts)
    {
        try
        {
            await worker(counter, cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch
        {
            cts.Cancel();
            throw;
        }
    }

    private static async Task TrabalhadorDeDownload(ContadorDeBytes counter, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        while (!ct.IsCancellationRequested)
        {
            using var response = await Http.GetAsync(DownUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
                Interlocked.Add(ref counter.Bytes, read);
        }
    }

    private static async Task TrabalhadorDeEnvio(ContadorDeBytes counter, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var content = new ConteudoContabilizador(5_000_000, counter);
            using var response = await Http.PostAsync(UpUrl, content, ct);
            response.EnsureSuccessStatusCode();
        }
    }
}
