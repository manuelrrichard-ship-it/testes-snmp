using System.Diagnostics;
using System.Text;

namespace Netgatewaysaver.Plataformas.Linux;

internal static class ExecucaoDeComandosLinux
{
    public static async Task<(int Codigo, string Saida, string Erro)> ExecutarAsync(
        string executavel,
        IEnumerable<string> argumentos,
        string? entrada = null,
        CancellationToken cancellationToken = default,
        int tempoLimiteMs = 10000)
    {
        var inicio = new ProcessStartInfo(executavel)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = entrada is not null,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (string argumento in argumentos)
            inicio.ArgumentList.Add(argumento);

        using var processo = new Process { StartInfo = inicio };
        processo.Start();

        Task<string> leituraSaida = processo.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> leituraErro = processo.StandardError.ReadToEndAsync(cancellationToken);
        if (entrada is not null)
        {
            await processo.StandardInput.WriteAsync(entrada.AsMemory(), cancellationToken).ConfigureAwait(false);
            processo.StandardInput.Close();
        }

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(tempoLimiteMs);
        try
        {
            await processo.WaitForExitAsync(limite.Token).ConfigureAwait(false);
        }
        catch
        {
            try { processo.Kill(true); } catch { }
            throw;
        }

        return (processo.ExitCode,
            await leituraSaida.ConfigureAwait(false),
            await leituraErro.ConfigureAwait(false));
    }

    public static string? Localizar(string nome)
    {
        string? caminho = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(caminho)) return null;
        foreach (string pasta in caminho.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidato = Path.Combine(pasta, nome);
            if (File.Exists(candidato)) return candidato;
        }
        return null;
    }
}
