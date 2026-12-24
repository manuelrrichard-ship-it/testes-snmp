using Avalonia;

namespace Netgatewaysaver.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => ConstruirAplicacao().StartWithClassicDesktopLifetime(args);

    private static AppBuilder ConstruirAplicacao() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .LogToTrace();
}
