using System.Security.Cryptography;
using Netgatewaysaver.Core.Contratos;

sealed class CofreTemporario : IProtecaoSegredos
{
    private readonly byte[] chave = RandomNumberGenerator.GetBytes(32);
    public byte[] Proteger(ReadOnlySpan<byte> dados, ReadOnlySpan<byte> contexto = default)
    {
        using var aes = new AesGcm(chave, 16);
        var pacote = new byte[dados.Length + 28];
        RandomNumberGenerator.Fill(pacote.AsSpan(0, 12));
        aes.Encrypt(pacote.AsSpan(0, 12), dados, pacote.AsSpan(28), pacote.AsSpan(12, 16), contexto);
        return pacote;
    }
    public byte[] Desproteger(ReadOnlySpan<byte> pacote, ReadOnlySpan<byte> contexto = default)
    {
        using var aes = new AesGcm(chave, 16);
        var dados = new byte[pacote.Length - 28];
        aes.Decrypt(pacote[..12], pacote[28..], pacote[12..28], dados, contexto);
        return dados;
    }
}
