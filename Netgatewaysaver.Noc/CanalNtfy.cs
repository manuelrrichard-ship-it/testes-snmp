using Netgatewaysaver.Services.Notificacoes;

namespace Netgatewaysaver.Noc;

internal sealed class CanalNtfy(Uri destino,string token):ICanalDeNotificacao,IDisposable
{
    private readonly HttpClient http=new(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false,UseProxy=false})
        {Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=65536};

    public async Task EnviarAsync(NotificacaoOperacional aviso,CancellationToken cancellationToken=default)
    {
        if(aviso.Simulada) throw new InvalidDataException();
        using var req=new HttpRequestMessage(HttpMethod.Post,destino);
        req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
        req.Headers.Add("Title","Netgatewaysaver");
        req.Headers.Add("Priority",aviso.Severidade==SeveridadeDeNotificacao.Critica?"5":"3");
        req.Content=new StringContent("Evento "+aviso.Severidade+". Abra o painel de plantão para ver os detalhes.");
        using var res=await http.SendAsync(req,cancellationToken);
        res.EnsureSuccessStatusCode();
    }
    public void Dispose()=>http.Dispose();
}
