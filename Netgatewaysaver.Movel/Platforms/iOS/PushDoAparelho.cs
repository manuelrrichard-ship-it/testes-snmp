#if NGS_APNS
using UIKit;
using UserNotifications;
using Microsoft.Maui.ApplicationModel;

namespace Netgatewaysaver.Movel;

internal static class PushDoAparelho
{
    private static TaskCompletionSource<string>? atual;
    private static readonly SemaphoreSlim trava=new(1,1);

    internal static async Task<string> RegistrarAsync()
    {
        await trava.WaitAsync();
        try
        {
            var permissao=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            UNUserNotificationCenter.Current.RequestAuthorization(UNAuthorizationOptions.Alert|UNAuthorizationOptions.Sound,
                (aprovada,erro)=>permissao.TrySetResult(aprovada&&erro==null));
            if(!await permissao.Task.WaitAsync(TimeSpan.FromMinutes(2)))throw new InvalidOperationException("Permissão de notificações ausente.");
            var resultado=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref atual,resultado);
            await MainThread.InvokeOnMainThreadAsync(()=>UIApplication.SharedApplication.RegisterForRemoteNotifications());
            try{return await resultado.Task.WaitAsync(TimeSpan.FromSeconds(45));}
            finally{Interlocked.CompareExchange(ref atual,null,resultado);}
        }
        finally{trava.Release();}
    }
    internal static void Receber(string token)=>Volatile.Read(ref atual)?.TrySetResult(token);
    internal static void Falhar()=>Volatile.Read(ref atual)?.TrySetException(new InvalidOperationException("Registro APNs recusado."));
}
#endif
