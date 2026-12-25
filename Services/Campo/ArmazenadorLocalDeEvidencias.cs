using System.Security.Cryptography;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Campo;

public sealed record ArquivoDeEvidenciaArmazenado(string NomeOriginal, string NomeArmazenado,
    string ContentType, long TamanhoBytes, string Sha256);

public interface IArmazenadorDeEvidenciasDeCampo
{
    Task<ArquivoDeEvidenciaArmazenado> ArmazenarAsync(string nomeOriginal, string contentType,
        Stream conteudo, CancellationToken cancellationToken = default);
    Task<Stream> AbrirLeituraAsync(string nomeArmazenado, CancellationToken cancellationToken = default);
}

public sealed class ArmazenadorLocalDeEvidencias : IArmazenadorDeEvidenciasDeCampo
{
    private const long TamanhoMaximo = 50L * 1024 * 1024;
    private static readonly IReadOnlyDictionary<string, string> TiposPermitidos =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png",
            [".webp"] = "image/webp", [".pdf"] = "application/pdf", [".txt"] = "text/plain",
            [".csv"] = "text/csv", [".json"] = "application/json"
        };
    private readonly string _diretorio;

    public ArmazenadorLocalDeEvidencias(string diretorio)
    {
        if (string.IsNullOrWhiteSpace(diretorio)) throw new ArgumentException("Diretório obrigatório.", nameof(diretorio));
        _diretorio = Path.GetFullPath(diretorio);
        Directory.CreateDirectory(_diretorio);
    }

    public async Task<ArquivoDeEvidenciaArmazenado> ArmazenarAsync(string nomeOriginal, string contentType,
        Stream conteudo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        if (!conteudo.CanRead) throw new ArgumentException("O fluxo precisa permitir leitura.", nameof(conteudo));
        if (string.IsNullOrWhiteSpace(nomeOriginal) || nomeOriginal.Length > 255 || nomeOriginal.Any(char.IsControl))
            throw new ArgumentException("Nome de arquivo inválido.", nameof(nomeOriginal));
        var extensao = Path.GetExtension(Path.GetFileName(nomeOriginal));
        if (!TiposPermitidos.TryGetValue(extensao, out var tipoEsperado) ||
            !string.Equals(tipoEsperado, contentType, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Tipo de arquivo não permitido ou incompatível com a extensão.");

        var nomeArmazenado = $"{Guid.NewGuid():N}{extensao.ToLowerInvariant()}";
        var caminho = Path.Combine(_diretorio, nomeArmazenado);
        long total = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var destino = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
        {
            var buffer = new byte[81920];
            var cabecalho = new byte[16];
            var tamanhoCabecalho = 0;
            try
            {
                int lidos;
                while ((lidos = await conteudo.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
                {
                    if (tamanhoCabecalho < cabecalho.Length)
                    {
                        var copiar = Math.Min(cabecalho.Length - tamanhoCabecalho, lidos);
                        buffer.AsSpan(0, copiar).CopyTo(cabecalho.AsSpan(tamanhoCabecalho));
                        tamanhoCabecalho += copiar;
                    }
                    total += lidos;
                    if (total > TamanhoMaximo) throw new InvalidDataException("Evidência excede 50 MiB.");
                    hash.AppendData(buffer, 0, lidos);
                    await destino.WriteAsync(buffer.AsMemory(0, lidos), cancellationToken);
                }
                if (total == 0) throw new InvalidDataException("Arquivo vazio não pode ser anexado.");
                ValidarAssinatura(extensao, cabecalho.AsSpan(0, tamanhoCabecalho));
                await destino.FlushAsync(cancellationToken);
            }
            catch
            {
                await destino.DisposeAsync();
                File.Delete(caminho);
                throw;
            }
        }
        return new ArquivoDeEvidenciaArmazenado(Path.GetFileName(nomeOriginal), nomeArmazenado,
            tipoEsperado, total, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
    }

    private static void ValidarAssinatura(string extensao, ReadOnlySpan<byte> cabecalho)
    {
        bool valido = extensao.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => cabecalho.Length >= 3 && cabecalho[0] == 0xFF && cabecalho[1] == 0xD8 && cabecalho[2] == 0xFF,
            ".png" => cabecalho.Length >= 8 && cabecalho[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".webp" => cabecalho.Length >= 12 && cabecalho[..4].SequenceEqual("RIFF"u8) && cabecalho[8..12].SequenceEqual("WEBP"u8),
            ".pdf" => cabecalho.Length >= 5 && cabecalho[..5].SequenceEqual("%PDF-"u8),
            ".txt" or ".csv" or ".json" => !cabecalho.Contains((byte)0),
            _ => false
        };
        if (!valido) throw new InvalidDataException("A assinatura do conteúdo não corresponde ao tipo de arquivo declarado.");
    }

    public Task<Stream> AbrirLeituraAsync(string nomeArmazenado, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(nomeArmazenado) || nomeArmazenado != Path.GetFileName(nomeArmazenado) ||
            nomeArmazenado.Contains("..", StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Identificador de arquivo inválido.");
        var caminho = Path.Combine(_diretorio, nomeArmazenado);
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(caminho)), _diretorio, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Caminho fora do diretório de evidências.");
        Stream fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read,
            81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult(fluxo);
    }
}
