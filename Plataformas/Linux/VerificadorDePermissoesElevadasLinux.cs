using System.Runtime.InteropServices;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.Linux;

public sealed class VerificadorDePermissoesElevadasLinux : IVerificadorDePermissoesElevadas
{
    [DllImport("libc", EntryPoint = "geteuid", SetLastError = false)]
    private static extern uint ObterUidEfetivo();

    public bool EstaElevado()
    {
        if (!OperatingSystem.IsLinux()) return false;
        try { return ObterUidEfetivo() == 0; }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
    }
}
