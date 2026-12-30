using UIKit;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Hosting;

namespace Netgatewaysaver.Movel;

[Register("AppDelegate")]
public class AppDelegate:MauiUIApplicationDelegate
{
    protected override MauiApp CreateMauiApp()=>MauiProgram.CreateMauiApp();
#if NGS_APNS
    [Export("application:didRegisterForRemoteNotificationsWithDeviceToken:")]
    public void Registrado(UIApplication application,NSData token)=>PushDoAparelho.Receber(Convert.ToHexString(token.ToArray()).ToLowerInvariant());
    [Export("application:didFailToRegisterForRemoteNotificationsWithError:")]
    public void RegistroFalhou(UIApplication application,NSError erro)=>PushDoAparelho.Falhar();
#endif
}
internal static class Program
{
    private static void Main(string[] args)=>UIApplication.Main(args,null,typeof(AppDelegate));
}
