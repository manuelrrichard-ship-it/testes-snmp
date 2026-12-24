using System.Diagnostics;
using System.Text;

namespace Netgatewaysaver.Plataformas.MacOS;

internal static class ExecucaoDeComandosMacOS
{
    public static async Task<(int Codigo, string Saida, string Erro)> ExecutarAsync(
        string executavel, IEnumerable<string> argumentos, string? entrada = null,
        CancellationToken cancellationToken = default, int tempoLimiteMs = 15000)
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
        foreach (string argumento in argumentos) inicio.ArgumentList.Add(argumento);
        using var processo = new Process { StartInfo = inicio };
        processo.Start();
        Task<string> saida = processo.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> erro = processo.StandardError.ReadToEndAsync(cancellationToken);
        if (entrada is not null)
        {
            await processo.StandardInput.WriteAsync(entrada.AsMemory(), cancellationToken).ConfigureAwait(false);
            processo.StandardInput.Close();
        }
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(tempoLimiteMs);
        try { await processo.WaitForExitAsync(limite.Token).ConfigureAwait(false); }
        catch { try { processo.Kill(true); } catch { } throw; }
        return (processo.ExitCode, await saida.ConfigureAwait(false), await erro.ConfigureAwait(false));
    }

    public static bool EstaDisponivel(string caminho) => File.Exists(caminho);
}
