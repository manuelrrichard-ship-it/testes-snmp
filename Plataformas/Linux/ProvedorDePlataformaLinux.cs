using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.Linux;

public static class ProvedorDePlataformaLinux
{
    public static ILeitorDeRedesWifi CriarLeitorWifi() => new LeitorDeRedesWifiLinux();
    public static ILeitorDePortasLocais CriarLeitorDePortas() => new LeitorDePortasLocaisLinux();
    public static IProtecaoSegredos CriarProtecaoDeSegredos() => new ProtecaoSegredosSecretServiceLinux();
    public static IVerificadorDePermissoesElevadas CriarVerificadorDePermissoes() => new VerificadorDePermissoesElevadasLinux();
}
