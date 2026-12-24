using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.MacOS;

public static class ProvedorDePlataformaMacOS
{
    public static ILeitorDeRedesWifi CriarLeitorWifi() => new LeitorDeRedesWifiMacOS();
    public static ILeitorDePortasLocais CriarLeitorDePortas() => new LeitorDePortasLocaisMacOS();
    public static IProtecaoSegredos CriarProtecaoDeSegredos() => new ProtecaoSegredosKeychainMacOS();
    public static IVerificadorDePermissoesElevadas CriarVerificadorDePermissoes() => new VerificadorDePermissoesElevadasMacOS();
}
