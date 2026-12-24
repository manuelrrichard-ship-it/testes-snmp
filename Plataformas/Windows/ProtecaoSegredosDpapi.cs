using System.Security.Cryptography;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.Windows;

public sealed class ProtecaoSegredosDpapi : IProtecaoSegredos
{
    public byte[] Proteger(ReadOnlySpan<byte> dados, ReadOnlySpan<byte> contexto = default)
    {
        ExigirWindows();
        byte[] dadosTemporarios = dados.ToArray();
        byte[]? contextoTemporario = contexto.IsEmpty ? null : contexto.ToArray();
        try
        {
            return ProtectedData.Protect(
                dadosTemporarios,
                contextoTemporario,
                DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dadosTemporarios);
            if (contextoTemporario is not null)
                CryptographicOperations.ZeroMemory(contextoTemporario);
        }
    }

    public byte[] Desproteger(ReadOnlySpan<byte> dadosProtegidos, ReadOnlySpan<byte> contexto = default)
    {
        ExigirWindows();
        byte[] dadosTemporarios = dadosProtegidos.ToArray();
        byte[]? contextoTemporario = contexto.IsEmpty ? null : contexto.ToArray();
        try
        {
            return ProtectedData.Unprotect(
                dadosTemporarios,
                contextoTemporario,
                DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dadosTemporarios);
            if (contextoTemporario is not null)
                CryptographicOperations.ZeroMemory(contextoTemporario);
        }
    }

    private static void ExigirWindows()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("DPAPI está disponível somente no Windows. Configure o provedor de segredos da plataforma.");
    }
}

