using Android.App;
using Android.Runtime;
using Android.Content.PM;
using Microsoft.Maui;
using Microsoft.Maui.Hosting;

namespace Netgatewaysaver.Movel;

[Android.App.Application]
public sealed class MainApplication(IntPtr handle,JniHandleOwnership ownership):MauiApplication(handle,ownership)
{
    protected override MauiApp CreateMauiApp()=>MauiProgram.CreateMauiApp();
#if NGS_FCM
    public override void OnCreate()
    {
        base.OnCreate();
        PushDoAparelho.PrepararCanal(this);
    }
#endif
}

[Activity(Theme="@style/Maui.MainTheme",MainLauncher=true,Exported=true,
    ConfigurationChanges=ConfigChanges.ScreenSize|ConfigChanges.Orientation|ConfigChanges.UiMode|
        ConfigChanges.ScreenLayout|ConfigChanges.SmallestScreenSize|ConfigChanges.Density)]
public class MainActivity:MauiAppCompatActivity {}
