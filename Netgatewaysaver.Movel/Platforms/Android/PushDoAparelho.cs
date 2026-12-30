#if NGS_FCM
using Android.App;
using Android.Content;
using Android.Gms.Tasks;
using Firebase.Messaging;
using Microsoft.Maui.ApplicationModel;

namespace Netgatewaysaver.Movel;

internal static class PushDoAparelho
{
    internal const string Canal="ngs-plantao";
    internal static void PrepararCanal(Context contexto)
    {
        if(OperatingSystem.IsAndroidVersionAtLeast(26)&&contexto.GetSystemService(Context.NotificationService) is NotificationManager m)
        {
            using var canal=new NotificationChannel(Canal,"NGS Plantão",NotificationImportance.High){Description="Avisos operacionais sem informações dos equipamentos."};
            m.CreateNotificationChannel(canal);
        }
    }
    private sealed class Ouvinte(TaskCompletionSource<string> resultado):Java.Lang.Object,IOnCompleteListener
    {
        public void OnComplete(Android.Gms.Tasks.Task tarefa)
        {
            if(tarefa.IsSuccessful&&tarefa.Result?.ToString() is {Length:>0} token)resultado.TrySetResult(token);
            else resultado.TrySetException(new InvalidOperationException("Registro FCM recusado."));
        }
    }

    internal static async System.Threading.Tasks.Task<string> RegistrarAsync()
    {
        if(await Permissions.RequestAsync<Permissions.PostNotifications>()!=PermissionStatus.Granted)
            throw new InvalidOperationException("Permissão de notificações ausente.");
        PrepararCanal(Android.App.Application.Context);
        var resultado=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ouvinte=new Ouvinte(resultado);
        FirebaseMessaging.Instance.AutoInitEnabled=true;
        FirebaseMessaging.Instance.GetToken().AddOnCompleteListener(ouvinte);
        string token=await resultado.Task.WaitAsync(TimeSpan.FromSeconds(45));
        GC.KeepAlive(ouvinte);
        return token;
    }
}

[Service(Exported=false)]
[IntentFilter(new[] {"com.google.firebase.MESSAGING_EVENT"})]
public sealed class AvisoFirebase:FirebaseMessagingService
{
    public override void OnMessageReceived(RemoteMessage message)
    {
        if(!OperatingSystem.IsAndroidVersionAtLeast(26)||
            OperatingSystem.IsAndroidVersionAtLeast(33)&&CheckSelfPermission(Android.Manifest.Permission.PostNotifications)!=Android.Content.PM.Permission.Granted)
            return;
        PushDoAparelho.PrepararCanal(this);
        if(GetSystemService(NotificationService) is not NotificationManager gerente)return;
        using var intent=new Intent(this,typeof(MainActivity));
        intent.SetFlags(ActivityFlags.ClearTop|ActivityFlags.SingleTop);
        using var pendente=PendingIntent.GetActivity(this,0,intent,PendingIntentFlags.Immutable|PendingIntentFlags.UpdateCurrent);
        using var builder=new Notification.Builder(this,PushDoAparelho.Canal);
        using var aviso=builder.SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)!
            .SetContentTitle("NGS Plantão")!.SetContentText("Há uma notificação operacional. Consulte o painel.")!
            .SetAutoCancel(true)!.SetContentIntent(pendente)!.Build();
        gerente.Notify("ngs-plantao",Interlocked.Increment(ref sequencia),aviso);
    }
    private static int sequencia;
}
#endif
