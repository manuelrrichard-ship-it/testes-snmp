using System.Runtime.InteropServices;
using System.Security.Principal;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Services;

public static class VerificadorDeElevacao
{
    public static bool EstaElevado()
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var identidade = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator);
    }
}

public sealed class VerificadorDePermissoesDaPlataforma : IVerificadorDePermissoesElevadas
{
    public bool EstaElevado() => VerificadorDeElevacao.EstaElevado();
}
