using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Networking;

namespace Netgatewaysaver.Movel;

internal sealed partial class Painel
{
    private Button botaoIncidentes=null!,botaoSensores=null!;
    private bool modoIncidentes;
    private int? ultimoHttp;
    private long? ultimaLatencia;
    private DateTimeOffset? ultimaConsulta;
    private string ultimoResultado="Nenhuma consulta registrada";
    private static readonly string[] EstadosIncidente=["Aberto","Reconhecido","Em atendimento","Resolvido","Encerrado"];

    private async Task CopiarDiagnosticoAsync()
    {
        try
        {
            string texto=$"NGS Plantão {AppInfo.Current.VersionString} (build {AppInfo.Current.BuildString})\n"+
                $"Plataforma: {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}\n"+
                $"Rede: {Connectivity.Current.NetworkAccess}\n"+
                $"Modo: {(modoCentral?"Central":"POP / sem sessão")}\n"+
                $"Última consulta (UTC): {ultimaConsulta:O}\n"+
                $"HTTP: {ultimoHttp?.ToString()??"—"} | latência até resposta: {ultimaLatencia?.ToString()??"—"} ms\n"+
                ultimoResultado+"\nSem endereço, token, identificadores de sensores ou dados de incidentes.";
            await Clipboard.Default.SetTextAsync(texto);
            status.Text="Diagnóstico sanitizado copiado.";
        }
        catch{status.Text="Não foi possível copiar o diagnóstico.";}
    }

    private async Task<JsonDocument?> LerApiCentralAsync(string rota,CancellationToken ct)
    {
        if(destino==null||!modoCentral)throw new InvalidOperationException();
        using var req=new HttpRequestMessage(HttpMethod.Get,new Uri(destino,rota));
        req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        using var res=await http.SendAsync(req,ct);
        if(res.StatusCode==HttpStatusCode.Unauthorized)
        {Encerrar(false);status.Text="Sessão expirada.";return null;}
        if(res.StatusCode==HttpStatusCode.Forbidden)
        {status.Text="Perfil sem acesso aos incidentes.";return null;}
        res.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
    }

    private async Task ConsultarIncidentesAsync(int geracaoAtual,CancellationToken ct)
    {
        lista.Children.Clear();status.Text="Consultando incidentes…";
        using var identidade=await LerApiCentralAsync("/v1/eu",ct);
        if(geracaoAtual!=geracao||identidade==null)return;
        var eu=identidade.RootElement;
        if(eu.TryGetProperty("pop",out var pop)&&pop.ValueKind!=JsonValueKind.Null||
            eu.TryGetProperty("sensor",out var sensor)&&sensor.ValueKind!=JsonValueKind.Null)
        {status.Text="Incidentes globais exigem acesso sem restrição de POP ou sensor.";return;}
        string perfil=eu.GetProperty("perfil").GetString()??"";
        if(perfil is not ("leitura" or "operacao" or "administracao"))return;
        using var doc=await LerApiCentralAsync("/v1/incidentes",ct);
        if(geracaoAtual!=geracao||doc==null)return;
        if(doc.RootElement.ValueKind!=JsonValueKind.Array||doc.RootElement.GetArrayLength()>100)throw new InvalidDataException();
        foreach(var x in doc.RootElement.EnumerateArray())
        {
            int estado=x.GetProperty("estado").GetInt32();
            if(estado<0||estado>=EstadosIncidente.Length)throw new InvalidDataException();
            var id=x.GetProperty("id").GetGuid();long versao=x.GetProperty("versao").GetInt64();
            string titulo=x.GetProperty("titulo").GetString()??"Incidente";
            var cartao=new VerticalStackLayout{Spacing=7,Children={
                new Label{Text=titulo,FontAttributes=FontAttributes.Bold,FontSize=18},
                new Label{Text=EstadosIncidente[estado]+" · "+x.GetProperty("atualizadoEmUtc").GetDateTimeOffset().ToLocalTime().ToString("g"),
                    TextColor=estado is 0 or 1 or 2?Alerta:Acento},
                new Label{Text=x.GetProperty("descricao").GetString()??""}
            }};
            lista.Children.Add(Modulo(cartao,estado is 0 or 1 or 2?Alerta:Acento));
            if(perfil=="leitura"||estado==4)continue;
            var opcoes=estado switch {0=>new[]{1,2},1=>new[]{2,3},2=>new[]{3},3=>new[]{4,0},_=>Array.Empty<int>()};
            foreach(var novo in opcoes)
            {
                var botao=new Button{Text=EstadosIncidente[novo]};
                botao.Clicked+=async (_,_)=>await AlterarIncidenteAsync(id,versao,novo);
                cartao.Children.Add(botao);
            }
        }
        if(lista.Children.Count==0)lista.Children.Add(new Label{Text="Sem incidentes."});
        status.Text=doc.RootElement.GetArrayLength()+" incidentes · "+perfil+" · atualização manual";
    }

    private async Task AlterarIncidenteAsync(Guid incidente,long versao,int estado)
    {
        if(!modoCentral||!modoIncidentes||destino==null||emCurso!=null)return;
        int atual=geracao;
        string? obs=await DisplayPromptAsync("Atualizar incidente",EstadosIncidente[estado]+": registre a observação.",
            "Confirmar","Cancelar",maxLength:500);
        if(atual!=geracao||string.IsNullOrWhiteSpace(obs)||emCurso!=null||destino==null||!modoIncidentes)return;
        using var cancelar=emCurso=new CancellationTokenSource();
        bool recarregar=false;
        try
        {
            using var req=new HttpRequestMessage(HttpMethod.Post,new Uri(destino,"/v1/incidentes"));
            req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
            req.Content=JsonContent.Create(new {id=incidente,versao,estado,observacao=obs.Trim()});
            using var res=await http.SendAsync(req,cancelar.Token);
            if(atual!=geracao)return;
            if(res.StatusCode==HttpStatusCode.Unauthorized){Encerrar(false);status.Text="Sessão expirada.";return;}
            if(res.StatusCode==HttpStatusCode.Conflict)
            {status.Text="Incidente alterado por outra sessão. Atualize antes de alterar novamente.";return;}
            if(res.StatusCode==HttpStatusCode.Forbidden){status.Text="Operação não autorizada.";return;}
            res.EnsureSuccessStatusCode();recarregar=true;
        }
        catch(OperationCanceledException) when(atual!=geracao){}
        catch
        {
            if(atual==geracao)status.Text="Não foi possível confirmar a alteração. Atualize e confira o estado antes de repetir.";
        }
        finally{if(emCurso==cancelar)emCurso=null;}
        if(recarregar&&atual==geracao)await AtualizarAsync();
    }
}
