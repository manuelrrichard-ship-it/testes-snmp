using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Storage;
using Microsoft.Maui.Dispatching;
using System.Net;
using System.Text.Json;

namespace Netgatewaysaver.Movel;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()=>MauiApp.CreateBuilder().UseMauiApp<Aplicativo>().Build();
}

public sealed class Aplicativo:Microsoft.Maui.Controls.Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var tela=new Painel();
        var janela=new Window(tela);
        janela.Stopped+=(_,_)=>tela.Suspender();
        janela.Resumed+=async (_,_)=>await tela.AtualizarAsync();
        return janela;
    }
}

internal sealed partial class Painel:ContentPage
{
    private const string Cofre="ngs.plantao.v1";
    private static readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
        {Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=2097152};
    private readonly Entry endereco=new(){Placeholder="https://painel.interno:8443",Keyboard=Keyboard.Url,IsSpellCheckEnabled=false};
    private readonly Entry chave=new(){Placeholder="Chave de leitura",IsPassword=true,MaxLength=64,IsSpellCheckEnabled=false};
    private readonly CheckBox salvar=new(),filtrar=new(),central=new();
    private readonly Label status=new(){FontSize=16};
    private readonly Entry busca=new(){Placeholder="Filtrar por sensor"};
    private readonly VerticalStackLayout lista=new(){Spacing=12};
    private readonly VerticalStackLayout acesso=new(){Spacing=10},dados=new(){Spacing=10,IsVisible=false};
    private readonly List<(string Id,string Detalhe,bool Falha)> itens=[];
    private readonly IDispatcherTimer timer;
    private CancellationTokenSource? emCurso;
    private Uri? destino;
    private string token="";
    private bool modoCentral;
    private int geracao;

    private static HorizontalStackLayout Opcao(CheckBox caixa,string nome)=>new(){Spacing=8,Children={
        caixa,new Label{Text=nome,VerticalOptions=LayoutOptions.Center}}};

    private static readonly Color Tinta=Color.FromArgb("#080B0A"),PainelCor=Color.FromArgb("#101715"),
        Linha=Color.FromArgb("#365344"),Texto=Color.FromArgb("#F0F7F2"),Suave=Color.FromArgb("#A8B9AE"),
        Acento=Color.FromArgb("#35D6A0"),Alerta=Color.FromArgb("#FF7777");

    private static Border Modulo(View conteudo, Color? borda=null)=>new()
    {
        BackgroundColor=PainelCor,Stroke=new SolidColorBrush(borda??Linha),StrokeThickness=1,
        StrokeShape=new Microsoft.Maui.Controls.Shapes.RoundRectangle{CornerRadius=new Microsoft.Maui.CornerRadius(10)},
        Padding=new Thickness(14),Content=conteudo
    };

    private static Label Rotulo(string texto)=>new(){Text=texto,TextColor=Suave,FontSize=13};

    private void AplicarTema()
    {
        BackgroundColor=Tinta;
        Resources.Add(new Style(typeof(Label)){Setters={
            new Setter{Property=Label.TextColorProperty,Value=Texto},
            new Setter{Property=Label.FontSizeProperty,Value=15}
        }});
        Resources.Add(new Style(typeof(Button)){Setters={
            new Setter{Property=Button.BackgroundColorProperty,Value=PainelCor},
            new Setter{Property=Button.TextColorProperty,Value=Texto},
            new Setter{Property=Button.BorderColorProperty,Value=Linha},
            new Setter{Property=Button.BorderWidthProperty,Value=1d},
            new Setter{Property=Button.CornerRadiusProperty,Value=8},
            new Setter{Property=Button.MinimumHeightRequestProperty,Value=46d}
        }});
        Resources.Add(new Style(typeof(Entry)){Setters={
            new Setter{Property=Entry.BackgroundColorProperty,Value=PainelCor},
            new Setter{Property=Entry.TextColorProperty,Value=Texto},
            new Setter{Property=Entry.PlaceholderColorProperty,Value=Suave},
            new Setter{Property=Entry.MinimumHeightRequestProperty,Value=46d}
        }});
        Resources.Add(new Style(typeof(CheckBox)){Setters={new Setter{Property=CheckBox.ColorProperty,Value=Acento}}});
    }

    internal Painel()
    {
        AplicarTema();
        status.TextColor=Color.FromArgb("#E6B86B");
        var entrar=new Button{Text="Consultar",BackgroundColor=Acento,TextColor=Tinta,FontAttributes=FontAttributes.Bold};
        var usar=new Button{Text="Usar conexão salva"};
        var apagar=new Button{Text="Apagar conexão salva"};
        var atualizar=new Button{Text="Atualizar"};
        var sair=new Button{Text="Sair e apagar conexão"};
        var diagnostico=new Button{Text="Copiar diagnóstico de conexão"};
        var incidentes=botaoIncidentes=new Button{Text="Consultar incidentes",IsVisible=false};
        var sensores=botaoSensores=new Button{Text="Voltar aos sensores",IsVisible=false};
        diagnostico.Clicked+=async (_,_)=>await CopiarDiagnosticoAsync();
        incidentes.Clicked+=async (_,_)=>{
            if(!modoCentral||destino==null||emCurso!=null)return;
            modoIncidentes=true;timer.Stop();await AtualizarAsync();
        };
        sensores.Clicked+=async (_,_)=>{
            if(emCurso!=null)return;
            modoIncidentes=false;await AtualizarAsync();
        };
        entrar.Clicked+=async (_,_)=>await AbrirAsync(endereco.Text,chave.Text,salvar.IsChecked,central.IsChecked);
        usar.Clicked+=async (_,_)=>{
            var id=geracao;
            try
            {
                var valor=await SecureStorage.Default.GetAsync(Cofre);
                if(id!=geracao)return;
                if(valor?.Split('\n') is [var url,var credencial]) {central.IsChecked=false;await AbrirAsync(url,credencial,false,false);}
                else status.Text="Nenhuma conexão salva.";
            }
            catch {status.Text="Não foi possível ler o cofre do aparelho.";}
        };
        apagar.Clicked+=(_,_)=>Fechar();
        sair.Clicked+=(_,_)=>Fechar();
        atualizar.Clicked+=async (_,_)=>await AtualizarAsync();
        filtrar.CheckedChanged+=(_,_)=>Mostrar();
        busca.TextChanged+=(_,_)=>Mostrar();
        central.CheckedChanged+=(_,e)=>{
            chave.Text="";
            chave.MaxLength=e.Value?8185:64;
            chave.Placeholder=e.Value?"Chave ou access token":"Chave de leitura";
            salvar.IsChecked=false;salvar.IsEnabled=!e.Value;
        };
        foreach(var x in new View[]{
            new Label{Text="Acessar plantão",FontSize=27,FontAttributes=FontAttributes.Bold},
            Opcao(central,"Consultar central (v1)"),Rotulo("Endereço HTTPS"),endereco,
            Rotulo("Credencial de acesso"),chave,Opcao(salvar,"Guardar no cofre do aparelho"),entrar,usar,apagar,diagnostico})acesso.Children.Add(x);
#if NGS_FCM || NGS_APNS
        var registrarPush=new Button{Text="Autorizar e copiar identificador push"};
        registrarPush.Clicked+=async (_,_)=>{
            if(!await DisplayAlertAsync("Notificações","A autorização permite avisos genéricos no aparelho. O identificador copiado deve ser entregue somente ao administrador NOC.","Continuar","Cancelar"))return;
            registrarPush.IsEnabled=false;
            try
            {
                string identificador=await PushDoAparelho.RegistrarAsync();
                await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.Default.SetTextAsync(identificador);
                status.Text="Identificador push copiado. Entregue ao administrador por canal seguro.";
            }
            catch{status.Text="Não foi possível registrar. Confira a permissão, rede e configuração do aplicativo.";}
            finally{registrarPush.IsEnabled=true;}
        };
        acesso.Children.Add(registrarPush);
#endif
        foreach(var x in new View[]{new Label{Text="Operação",FontSize=26,FontAttributes=FontAttributes.Bold},
            atualizar,incidentes,sensores,Rotulo("Localizar sensor"),busca,Opcao(filtrar,"Somente pendências"),lista,
            new Button{Text="Copiar diagnóstico",Command=new Command(async ()=>await CopiarDiagnosticoAsync())},sair})dados.Children.Add(x);
        var marca=new Label{Text="LINKVIA_",FontSize=20,FontAttributes=FontAttributes.Bold,TextColor=Tinta,
            BackgroundColor=Acento,Padding=new Thickness(12,8)};
        Content=new ScrollView{Content=new VerticalStackLayout{Padding=new Thickness(16,28,16,24),Spacing=14,Children={
            Modulo(new VerticalStackLayout{Spacing=8,Children={marca,Rotulo("Netgatewaysaver · Plantão")}},Acento),
            status,acesso,dados}}};
        timer=Dispatcher.CreateTimer();
        timer.Interval=TimeSpan.FromSeconds(30);
        timer.Tick+=async (_,_)=>await AtualizarAsync();
    }

    private async Task AbrirAsync(string? url,string? valor,bool guardar,bool usarCentral)
    {
        if(emCurso!=null)return;
        chave.Text="";
        if(!Uri.TryCreate(url?.Trim(),UriKind.Absolute,out var uri) || uri.Scheme!="https" ||
            uri.AbsolutePath!="/" || uri.UserInfo!="" || uri.Fragment!="" || uri.Query!="" ||
            (usarCentral ? valor is not {Length:>=13 and <=8185} || valor.Any(c=>c<=32||c>126)
                : valor is not {Length:64} || !valor.All(char.IsAsciiHexDigit)))
        { status.Text=usarCentral?"Confira a raiz HTTPS e o access token ou chave da API.":"Confira a raiz HTTPS e os 64 caracteres da chave."; return; }
        modoIncidentes=false;modoCentral=usarCentral;botaoIncidentes.IsVisible=botaoSensores.IsVisible=usarCentral;destino=new Uri(uri,usarCentral?"/v1/sondas":"/resumo");token=valor!;
        if(usarCentral)guardar=false;
        var id=++geracao;
        await AtualizarAsync();
        if(id!=geracao || !dados.IsVisible || !guardar) return;
        try
        {
            await SecureStorage.Default.SetAsync(Cofre,uri.AbsoluteUri+"\n"+valor);
            if(id!=geracao)SecureStorage.Default.Remove(Cofre);
        }
        catch {status.Text+=" · Não foi possível salvar a conexão.";}
    }
    internal void Suspender()
    {
        ++geracao;modoIncidentes=false;timer.Stop();emCurso?.Cancel();emCurso=null;
        itens.Clear();lista.Children.Clear();status.Text="";chave.Text="";
        if(modoCentral)
        {
            destino=null;token="";modoCentral=false;acesso.IsVisible=true;dados.IsVisible=false;
            status.Text="Sessão da central encerrada ao sair do aplicativo.";
        }
    }
    private void Fechar()=>Encerrar(true);
    private void Encerrar(bool removerCofre)
    {
        Suspender();destino=null;token="";acesso.IsVisible=true;dados.IsVisible=false;
        busca.Text="";filtrar.IsChecked=false;salvar.IsChecked=false;
        if(!removerCofre){status.Text="Sessão encerrada.";return;}
        try {SecureStorage.Default.Remove(Cofre);status.Text="Conexão removida.";}
        catch {status.Text="Sessão encerrada. Verifique a remoção da chave no aparelho.";}
    }
    private void Mostrar()
    {
        if(modoIncidentes)return;
        lista.Children.Clear();
        var filtrados=itens.Where(x=>(!filtrar.IsChecked||x.Falha) &&
            x.Id.Contains(busca.Text??"",StringComparison.OrdinalIgnoreCase)).OrderByDescending(x=>x.Falha).ToArray();
        if(filtrados.Length>500)lista.Children.Add(new Label{Text="Exibindo 500 de "+filtrados.Length+" itens. Filtre por POP ou sensor."});
        foreach(var x in filtrados.Take(500))
        {
            lista.Children.Add(Modulo(new VerticalStackLayout{Spacing=6,Children={
                new Label{Text=x.Id,FontAttributes=FontAttributes.Bold,FontSize=17},
                new Label{Text=x.Detalhe,TextColor=x.Falha?Alerta:Color.FromArgb("#54E6AE")}
            }},x.Falha?Alerta:Acento));
        }
        if(lista.Children.Count==0)lista.Children.Add(new Label{Text="Nenhum sensor para exibir."});
    }
    private static string Percentual(JsonElement item,string campo)=>
        item.ValueKind==JsonValueKind.Object && item.TryGetProperty(campo,out var p) && p.ValueKind==JsonValueKind.Number?
            p.GetDouble().ToString("0.##")+"%":"—";

    private void MostrarCentral(JsonElement raiz)
    {
        if(raiz.ValueKind!=JsonValueKind.Array || raiz.GetArrayLength()>256)throw new InvalidDataException();
        itens.Clear();
        int total=0;
        foreach(var ciclo in raiz.EnumerateArray())
        {
            string pop=ciclo.GetProperty("pop").GetString()??"—";
            string no=ciclo.GetProperty("no").GetString()??"—";
            var em=ciclo.GetProperty("instante").GetDateTimeOffset();
            int intervalo=ciclo.GetProperty("intervalo").GetInt32();
            double idade=(DateTimeOffset.UtcNow-em).TotalSeconds;
            bool atrasado=intervalo is <15 or >3600 || idade < -10 || idade>3*intervalo;
            foreach(var x in ciclo.GetProperty("leituras").EnumerateArray())
            {
                total++;
                if(itens.Count>=20000)continue;
                string nome=x.GetProperty("id").GetString()??"—";
                string estado=x.GetProperty("estado").GetString()??"—";
                string leitura=!atrasado && x.GetProperty("valor").ValueKind==JsonValueKind.Number?
                    x.GetProperty("valor").GetDouble().ToString("G6"):"—";
                itens.Add((pop+" / "+nome,no+" · "+em.ToLocalTime().ToString("g")+" · "+(atrasado?"Sem contato":estado)+" · "+
                    leitura+" "+x.GetProperty("unidade").GetString(),atrasado||estado!="OK"));
            }
        }
        status.Text=raiz.GetArrayLength()+" POP(s) na central · "+total+" leituras"+
            (total>itens.Count?" · limite de "+itens.Count+" itens; use uma credencial por POP":"");
    }

    internal async Task AtualizarAsync()
    {
        if(destino==null || emCurso!=null)return;
        using var cancelar=emCurso=new CancellationTokenSource();
        int id=geracao;
        try
        {
            if(modoCentral&&modoIncidentes)
            {
                await ConsultarIncidentesAsync(id,cancelar.Token);return;
            }
            bool consultaCentral=modoCentral;
            status.Text=consultaCentral?"Consultando a central…":"Consultando o POP…";
            using var req=new HttpRequestMessage(HttpMethod.Get,destino);
            req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
            var cronometro=System.Diagnostics.Stopwatch.StartNew();
            using var res=await http.SendAsync(req,cancelar.Token);
            ultimoHttp=(int)res.StatusCode;ultimaLatencia=cronometro.ElapsedMilliseconds;ultimaConsulta=DateTimeOffset.UtcNow;ultimoResultado="Resposta HTTPS recebida";
            if(geracao!=id)return;
            if(res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {Encerrar(!consultaCentral && res.StatusCode==HttpStatusCode.Unauthorized);status.Text="Chave inválida, expirada ou acesso não autorizado.";return;}
            res.EnsureSuccessStatusCode();
            using var doc=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(cancelar.Token));
            if(geracao!=id)return;
            var raiz=doc.RootElement;
            if(consultaCentral)
            {
                MostrarCentral(raiz);
                acesso.IsVisible=false;dados.IsVisible=true;Mostrar();timer.Start();
                return;
            }
            var ciclo=raiz.GetProperty("ciclo");
            itens.Clear();
            status.Text="POP "+raiz.GetProperty("pop").GetString();
            if(ciclo.ValueKind==JsonValueKind.Object)
            {
                var em=ciclo.GetProperty("instante").GetDateTimeOffset();
                var idade=(raiz.GetProperty("fim").GetDateTimeOffset()-em).TotalSeconds;
                var atrasado=idade < -10 || idade>3*ciclo.GetProperty("intervalo").GetInt32();
                status.Text+=" · "+em.ToLocalTime().ToString("g")+(atrasado?" · Sem contato recente":"");
                var sla=raiz.GetProperty("indicadores").EnumerateArray().ToDictionary(x=>x.GetProperty("id").GetString()!);
                foreach(var x in ciclo.GetProperty("leituras").EnumerateArray())
                {
                    string nome=x.GetProperty("id").GetString()!;
                    sla.TryGetValue(nome,out var s);
                    string estado=x.GetProperty("estado").GetString()??"—";
                    string leitura=!atrasado && x.GetProperty("valor").ValueKind==JsonValueKind.Number?x.GetProperty("valor").GetDouble().ToString("G6"):"—";
                    itens.Add((nome,(atrasado?"Sem contato":estado)+" · "+leitura+" "+x.GetProperty("unidade").GetString()+
                        " · SLA "+Percentual(s,"disponibilidade")+" · Cobertura "+Percentual(s,"cobertura"),atrasado||estado!="OK"));
                }
            }
            else status.Text+=" · Sem ciclo na última hora";
            acesso.IsVisible=false;dados.IsVisible=true;
            Mostrar();timer.Start();
        }
        catch(OperationCanceledException) when(geracao!=id){}
        catch
        {
            if(geracao!=id)return;
            ultimoResultado="Consulta não concluída";ultimaConsulta=DateTimeOffset.UtcNow;ultimoHttp=null;ultimaLatencia=null;
            itens.Clear();lista.Children.Clear();status.Text="Sem atualização. Confira a rede, o certificado e o acesso.";
            if(acesso.IsVisible){destino=null;token="";}
        }
        finally {if(emCurso==cancelar)emCurso=null;}
    }
}
