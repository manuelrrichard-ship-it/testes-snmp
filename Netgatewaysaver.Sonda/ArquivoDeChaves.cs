using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class ArquivoDeChaves
{
    private sealed record Registro(string Id, DateTimeOffset Ate, string? TokenHash = null,
        string? Token = null, string? Perfil = null, string? Pop = null, string? Sensor = null);

    private static readonly JsonSerializerOptions Json = new(PlanoDeColeta.Json)
    { MaxDepth = 8, PropertyNameCaseInsensitive = false };

    internal static bool HexValido(string? valor) => valor is { Length: 64 } && valor.All(char.IsAsciiHexDigit);

    internal static byte[] CalcularHash(string valor)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(valor);
        try { return SHA256.HashData(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static byte[]? ExtrairHash(string cabecalho) =>
        cabecalho.Length == 71 && cabecalho.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        && HexValido(cabecalho[7..]) ? CalcularHash(cabecalho[7..]) : null;

    internal static ApiDeOperacao.Chave? Autorizar(string? caminho, string cabecalho, bool painel, bool permitirLegado)
    {
        if (string.IsNullOrEmpty(caminho)) return null;
        byte[]? recebido = ExtrairHash(cabecalho);
        if (recebido == null) return null;
        byte[]? bytes = null;
        try
        {
            using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);
            long tamanho = arquivo.Length;
            if (tamanho < 1 || tamanho > (painel ? 65536 : 131072)) return null;
            bytes = new byte[(int)tamanho];
            arquivo.ReadExactly(bytes);
            if (arquivo.ReadByte() != -1) return null;
            var registros = JsonSerializer.Deserialize<Registro[]>(bytes, Json);
            if (registros is not { Length: > 0 and <= 256 }) return null;
            HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> hashes = new(StringComparer.Ordinal);
            ApiDeOperacao.Chave? resultado = null;
            var agora = DateTimeOffset.UtcNow;
            foreach (var item in registros)
            {
                if (item == null || item.Id == null || !Regex.IsMatch(item.Id, @"\A[a-zA-Z0-9._-]{1,80}\z") ||
                    !ids.Add(item.Id) || item.Ate == default ||
                    (painel ? item.Perfil != null || item.Pop != null || item.Sensor != null :
                     !ApiDeOperacao.EscopoValido(item.Perfil ?? "", item.Pop, item.Sensor)))
                    return null;
                byte[] hash;
                if (HexValido(item.TokenHash) && item.Token == null)
                    hash = Convert.FromHexString(item.TokenHash!);
                else if (permitirLegado && item.TokenHash == null && HexValido(item.Token))
                    hash = CalcularHash(item.Token!);
                else return null;
                try
                {
                    if (!hashes.Add(Convert.ToHexString(hash))) return null;
                    if (CryptographicOperations.FixedTimeEquals(recebido, hash) && item.Ate > agora)
                        resultado = new(item.Id, painel ? "leitura" : item.Perfil!, item.Ate, item.Pop, item.Sensor);
                }
                finally { CryptographicOperations.ZeroMemory(hash); }
            }
            return resultado;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
        finally
        {
            if (bytes != null) CryptographicOperations.ZeroMemory(bytes);
            CryptographicOperations.ZeroMemory(recebido);
        }
    }
}
