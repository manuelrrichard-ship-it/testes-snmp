using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver;

internal sealed record PerfilDeVideo(string Token,string Nome)
{
    public override string ToString()=>Nome;
}

internal sealed class JanelaDePerfisCftv : Window
{
    private static readonly XNamespace Dispositivo="http://www.onvif.org/ver10/device/wsdl",Media="http://www.onvif.org/ver10/media/wsdl",Schema="http://www.onvif.org/ver10/schema";
    private readonly DispositivoInventariado d;
    private readonly CancellationTokenSource fim=new();
    private readonly TextBox porta=new(){Text="443"},portaRtsp=new(){Text="554"},usuario=new(),usuarioRtsp=new();
    private readonly PasswordBox senha=new(),senhaRtsp=new();
    private readonly CheckBox ws=new(){Content="UsernameToken WS-Security",IsChecked=true},isolado=new(){Content="Rede de câmeras isolada; autorizo RTSP sem criptografia",IsChecked=false};
    private readonly ComboBox perfis=new();
    private readonly Button carregar=new(){Content="Consultar perfis"},foto=new(){Content="Snapshot HTTPS"},video=new(){Content="Reproduzir RTSP com VLC 3.x"};
    private readonly Image imagem=new(){MaxHeight=360,Stretch=System.Windows.Media.Stretch.Uniform};
    private readonly TextBlock estado=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};
    private Uri? media;
    private int portaConsultada;
    private bool ocupado;

    internal JanelaDePerfisCftv(DispositivoInventariado dispositivo)
    {
        d=dispositivo;Title="CFTV · perfis e vídeo · "+d.Name;Width=780;Height=780;MinWidth=520;MinHeight=500;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;SetResourceReference(BackgroundProperty,"InkBrush");SetResourceReference(ForegroundProperty,"TextBrush");
        var p=new StackPanel{Margin=new Thickness(18)};
        p.Children.Add(new TextBlock{Text=d.Name+" · "+d.Address,FontSize=22});
        Adicionar(p,"Porta HTTPS ONVIF",porta);Adicionar(p,"Usuário ONVIF",usuario);Adicionar(p,"Senha ONVIF (reinsira a cada operação)",senha);
        p.Children.Add(ws);AdicionarBotao(p,carregar);Adicionar(p,"Perfil Media1",perfis);AdicionarBotao(p,foto);
        Adicionar(p,"Porta RTSP",portaRtsp);Adicionar(p,"Conta de visualização RTSP (opcional e distinta de admin)",usuarioRtsp);
        Adicionar(p,"Senha de visualização RTSP",senhaRtsp);p.Children.Add(isolado);AdicionarBotao(p,video);
        p.Children.Add(estado);p.Children.Add(imagem);
        Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        carregar.Click+=async(_,_)=>await ExecutarAsync("perfis");foto.Click+=async(_,_)=>await ExecutarAsync("foto");video.Click+=async(_,_)=>await ExecutarAsync("video");
        Closed+=(_,_)=>{fim.Cancel();senha.Clear();senhaRtsp.Clear();imagem.Source=null;};
    }
    private static void Adicionar(StackPanel p,string rotulo,Control c)
    {
        p.Children.Add(new TextBlock{Text=rotulo,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,3)});
        if(c is TextBox)c.SetResourceReference(StyleProperty,"Field");
        p.Children.Add(c);
    }
    private static void AdicionarBotao(StackPanel p,Button b)
    {
        b.SetResourceReference(StyleProperty,"Ghost");b.Margin=new Thickness(0,8,0,4);p.Children.Add(b);
    }
    private void Autorizar()
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"cftv:{d.Id}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,$"cftv:{d.Id}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"cftv:{d.Id}");
    }
    private static bool MesmoHost(Uri a,Uri b)=>string.Equals(a.IdnHost.Trim('[',']'),b.IdnHost.Trim('[',']'),StringComparison.OrdinalIgnoreCase);
    private static Uri LerUri(string? texto,Uri origem,string esquema,int porta)
    {
        if(texto is null||texto.Length>2048||!Uri.TryCreate(texto,UriKind.Absolute,out var uri)||
            uri.Scheme!=esquema||(uri.Port<0&&esquema=="rtsp"?554:uri.Port)!=porta||!MesmoHost(uri,origem)||uri.UserInfo.Length!=0||uri.Fragment.Length!=0)
            throw new InvalidDataException("URI fora do destino autorizado.");
        return uri;
    }
    private static bool Privado(string host)
    {
        if(!IPAddress.TryParse(host.Trim('[',']'),out var ip))return false;
        byte[] b=ip.GetAddressBytes();
        return b.Length==4&&(b[0]==10||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&b[1]==168)||b.Length==16&&(b[0]&0xfe)==0xfc;
    }
    private async Task ExecutarAsync(string acao)
    {
        if(ocupado)return;
        if(!int.TryParse(porta.Text,out int p)||p is <1 or >65535||usuario.Text.Trim().Length is <1 or >128||senha.Password.Length is <1 or >1024)
        {estado.Text="Informe HTTPS e credenciais ONVIF.";return;}
        if(acao!="perfis"&&(media is null||portaConsultada!=p||perfis.SelectedItem is not PerfilDeVideo))
        {estado.Text="Consulte os perfis para este destino primeiro.";return;}
        int r=0;
        if(acao=="video"&&(!int.TryParse(portaRtsp.Text,out r)||r is <1 or >65535||isolado.IsChecked!=true||!Privado(d.Address)||
            usuarioRtsp.Text.Length>128||senhaRtsp.Password.Length>1024||usuarioRtsp.Text.Any(char.IsControl)||senhaRtsp.Password.Any(char.IsControl)||
            (usuarioRtsp.Text.Length==0)!=(senhaRtsp.Password.Length==0)))
        {estado.Text="RTSP exige IP privado cadastrado, autorização de rede isolada, porta válida e conta de visualização consistente.";return;}
        ocupado=true;carregar.IsEnabled=false;foto.IsEnabled=false;video.IsEnabled=false;estado.Text="Consultando câmera...";
        string segredo=senha.Password,streamSenha=senhaRtsp.Password;senha.Clear();senhaRtsp.Clear();
        try
        {
            Autorizar();
            using var prazo=CancellationTokenSource.CreateLinkedTokenSource(fim.Token);prazo.CancelAfter(TimeSpan.FromSeconds(35));
            string host=d.Address.Trim();
            if(Uri.CheckHostName(host) is not (UriHostNameType.IPv4 or UriHostNameType.IPv6 or UriHostNameType.Dns))throw new InvalidDataException();
            var origem=new UriBuilder("https",host,p,"/onvif/device_service").Uri;
            string u=usuario.Text.Trim();bool token=ws.IsChecked==true;
            using var handler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false,MaxResponseHeadersLength=32,
                Credentials=token?null:new NetworkCredential(u,segredo)};
            using var cliente=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(15)};
            if(acao=="perfis")
            {
                media=null;perfis.ItemsSource=null;
                var servicos=await JanelaDeCftv.SolicitarAsync(cliente,origem,"GetServices",u,segredo,token,prazo.Token,new XElement(Dispositivo+"GetServices",new XElement(Dispositivo+"IncludeCapability",false)));
                var endpoint=servicos.Elements(Dispositivo+"Service").FirstOrDefault(x=>x.Element(Dispositivo+"Namespace")?.Value==Media.NamespaceName)?.Element(Dispositivo+"XAddr")?.Value;
                var destino=LerUri(endpoint,origem,"https",p);
                var dados=await JanelaDeCftv.SolicitarAsync(cliente,destino,"GetProfiles",u,segredo,token,prazo.Token,new XElement(Media+"GetProfiles"));
                var lista=dados.Elements(Media+"Profiles").Where(x=>x.Attribute("token")?.Value is {Length:>0 and <=256})
                    .Take(64).Select(x=>new PerfilDeVideo(x.Attribute("token")!.Value,new string((x.Element(Schema+"Name")?.Value??"Perfil").Where(c=>!char.IsControl(c)).Take(100).ToArray())))
                    .DistinctBy(x=>x.Token,StringComparer.Ordinal).ToArray();
                Autorizar();media=destino;portaConsultada=p;perfis.ItemsSource=lista;if(lista.Length>0)perfis.SelectedIndex=0;
                estado.Text=lista.Length+" perfis retornados pelo dispositivo.";return;
            }
            var perfil=(PerfilDeVideo)perfis.SelectedItem;
            if(acao=="foto")
            {
                var resposta=await JanelaDeCftv.SolicitarAsync(cliente,media!,"GetSnapshotUri",u,segredo,token,prazo.Token,
                    new XElement(Media+"GetSnapshotUri",new XElement(Media+"ProfileToken",perfil.Token)));
                var uri=LerUri(resposta.Element(Media+"MediaUri")?.Element(Schema+"Uri")?.Value,origem,"https",p);
                using var fotosHandler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false,Credentials=new NetworkCredential(u,segredo),MaxResponseHeadersLength=32};
                using var fotosCliente=new HttpClient(fotosHandler){Timeout=TimeSpan.FromSeconds(12)};
                using var resp=await fotosCliente.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,prazo.Token);
                resp.EnsureSuccessStatusCode();
                const int limite=3_145_728;
                if(resp.Content.Headers.ContentLength>limite||resp.Content.Headers.ContentType?.MediaType is not ("image/jpeg" or "image/png"))throw new InvalidDataException();
                await using var fluxo=await resp.Content.ReadAsStreamAsync(prazo.Token);
                using var memoria=new MemoryStream();byte[] b=new byte[8192];int n;
                while((n=await fluxo.ReadAsync(b.AsMemory(),prazo.Token))>0){if(memoria.Length+n>limite)throw new InvalidDataException();memoria.Write(b,0,n);}
                memoria.Position=0;
                var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelWidth=1280;bitmap.StreamSource=memoria;bitmap.EndInit();bitmap.Freeze();
                Autorizar();imagem.Source=bitmap;estado.Text="Snapshot HTTPS recebido. Não é vídeo contínuo.";return;
            }
            var dadosVideo=await JanelaDeCftv.SolicitarAsync(cliente,media!,"GetStreamUri",u,segredo,token,prazo.Token,
                new XElement(Media+"GetStreamUri",new XElement(Media+"StreamSetup",new XElement(Schema+"Stream","RTP-Unicast"),
                    new XElement(Schema+"Transport",new XElement(Schema+"Protocol","RTSP"))),new XElement(Media+"ProfileToken",perfil.Token)));
            var rtsp=LerUri(dadosVideo.Element(Media+"MediaUri")?.Element(Schema+"Uri")?.Value,origem,"rtsp",r);
            Autorizar();
            if(fim.IsCancellationRequested)return;
            estado.Text="Abrindo reprodução local. RTSP não é criptografado.";
            new JanelaVideoVlc(d,rtsp,usuarioRtsp.Text.Trim(),streamSenha){Owner=this}.ShowDialog();
            estado.Text="Reprodução encerrada.";
        }
        catch(Exception){if(!fim.IsCancellationRequested)estado.Text="Operação indisponível. Confira HTTPS, credenciais, perfil Media1, endereço retornado, VLAN e VLC 3.x.";}
        finally{ocupado=false;carregar.IsEnabled=true;foto.IsEnabled=true;video.IsEnabled=true;}
    }
}
