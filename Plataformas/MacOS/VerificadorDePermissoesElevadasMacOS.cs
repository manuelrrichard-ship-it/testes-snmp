using System.Runtime.InteropServices;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.MacOS;

public sealed class VerificadorDePermissoesElevadasMacOS : IVerificadorDePermissoesElevadas
{
    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "geteuid")]
    private static extern uint ObterUidEfetivo();

    public bool EstaElevado()
    {
        if (!OperatingSystem.IsMacOS()) return false;
        try { return ObterUidEfetivo() == 0; }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
    }
}
