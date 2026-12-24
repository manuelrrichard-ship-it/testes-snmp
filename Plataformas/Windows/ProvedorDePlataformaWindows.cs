using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Plataformas.Windows;

public static class ProvedorDePlataformaWindows
{
    public static ILeitorDeRedesWifi CriarLeitorWifi() => new LeitorDeRedesWifi();
    public static ILeitorDePortasLocais CriarLeitorDePortas() => new LeitorDePortasLocaisWindows();
    public static IProtecaoSegredos CriarProtecaoDeSegredos() => new ProtecaoSegredosDpapi();
    public static IVerificadorDePermissoesElevadas CriarVerificadorDePermissoes() => new VerificadorDePermissoesDaPlataforma();
}
