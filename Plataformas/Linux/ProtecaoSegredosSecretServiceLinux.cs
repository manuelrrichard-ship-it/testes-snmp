using System.Security.Cryptography;
using System.Text;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.Linux;

public sealed class ProtecaoSegredosSecretServiceLinux : IProtecaoSegredos
{
    private const string Aplicacao = "Netgatewaysaver";

    public byte[] Proteger(ReadOnlySpan<byte> dados, ReadOnlySpan<byte> contexto = default)
    {
        ExigirLinux();
        string secretTool = ExecucaoDeComandosLinux.Localizar("secret-tool")
            ?? throw new InvalidOperationException("O utilitário secret-tool não foi encontrado. Instale libsecret-tools e configure um chaveiro Secret Service.");
        string id = Guid.NewGuid().ToString("N");
        string hashContexto = HashContexto(contexto);
        string segredo = Convert.ToBase64String(dados);
        var resultado = ExecucaoDeComandosLinux.ExecutarAsync(secretTool,
            ["store", "--label=Netgatewaysaver", "application", Aplicacao, "id", id, "context", hashContexto],
            segredo, tempoLimiteMs: 15000).GetAwaiter().GetResult();
        if (resultado.Codigo != 0)
            throw new CryptographicException($"O Secret Service não aceitou o segredo: {resultado.Erro.Trim()}");
        return Encoding.UTF8.GetBytes($"secret-service:v1:{id}:{hashContexto}");
    }

    public byte[] Desproteger(ReadOnlySpan<byte> dadosProtegidos, ReadOnlySpan<byte> contexto = default)
    {
        ExigirLinux();
        string[] partes = Encoding.UTF8.GetString(dadosProtegidos).Split(':');
        if (partes.Length != 4 || partes[0] != "secret-service" || partes[1] != "v1")
            throw new CryptographicException("Referência Secret Service inválida.");
        string hashContexto = HashContexto(contexto);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(hashContexto), Encoding.ASCII.GetBytes(partes[3])))
            throw new CryptographicException("O contexto não corresponde ao segredo protegido.");
        string secretTool = ExecucaoDeComandosLinux.Localizar("secret-tool")
            ?? throw new InvalidOperationException("O utilitário secret-tool não foi encontrado.");
        var resultado = ExecucaoDeComandosLinux.ExecutarAsync(secretTool,
            ["lookup", "application", Aplicacao, "id", partes[2], "context", hashContexto],
            tempoLimiteMs: 15000).GetAwaiter().GetResult();
        if (resultado.Codigo != 0 || string.IsNullOrWhiteSpace(resultado.Saida))
            throw new CryptographicException("O segredo não foi encontrado no chaveiro Secret Service.");
        try { return Convert.FromBase64String(resultado.Saida.Trim()); }
        catch (FormatException erro) { throw new CryptographicException("O segredo armazenado está corrompido.", erro); }
    }

    private static string HashContexto(ReadOnlySpan<byte> contexto) => Convert.ToHexString(SHA256.HashData(contexto));
    private static void ExigirLinux()
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Secret Service está disponível neste provedor Linux.");
    }
}
