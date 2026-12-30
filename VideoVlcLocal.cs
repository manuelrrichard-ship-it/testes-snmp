using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver;

internal sealed class SuperficieVlc : HwndHost
{
    internal IntPtr Janela {get;private set;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr CreateWindowEx(int ex,string classe,string titulo,int estilo,int x,int y,int w,int h,IntPtr pai,IntPtr menu,IntPtr instancia,IntPtr parametro);
    [DllImport("user32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hwnd);
    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        Janela=CreateWindowEx(0,"STATIC","",unchecked((int)0x56000000),0,0,Math.Max(1,(int)ActualWidth),Math.Max(1,(int)ActualHeight),hwndParent.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(Janela==IntPtr.Zero)throw new InvalidOperationException("Superfície de vídeo indisponível.");
        return new HandleRef(this,Janela);
    }
    protected override void DestroyWindowCore(HandleRef hwnd){if(hwnd.Handle!=IntPtr.Zero)DestroyWindow(hwnd.Handle);Janela=IntPtr.Zero;}
}
internal sealed class MotorVlcLocal : IDisposable
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr LoadLibraryEx(string nome,IntPtr arquivo,uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr Versao();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr Criar(int argc,IntPtr argv);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr Localizacao(IntPtr instancia,[MarshalAs(UnmanagedType.LPUTF8Str)]string uri);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void Opcao(IntPtr midia,[MarshalAs(UnmanagedType.LPUTF8Str)]string opcao);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate IntPtr CriarPlayer(IntPtr midia);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void DefinirJanela(IntPtr player,IntPtr janela);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int Inteiro(IntPtr obj);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate uint SemSinal(IntPtr obj);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate void Liberar(IntPtr obj);
    private static readonly Lazy<IntPtr> Biblioteca=new(Carregar);
    private readonly IntPtr dll;
    private IntPtr instancia,midia,player;
    private bool iniciou;
    private T Funcao<T>(string n) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(dll,n));
    private static IntPtr Carregar()
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        string pasta=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"VideoLAN","VLC");
        string core=Path.Combine(pasta,"libvlccore.dll"),vlc=Path.Combine(pasta,"libvlc.dll");
        if(!File.Exists(core)||!File.Exists(vlc)||!Directory.Exists(Path.Combine(pasta,"plugins")))throw new FileNotFoundException("Instale VLC 3.x da arquitetura do aplicativo.");
        const uint seguro=0x00000100|0x00001000;
        if(LoadLibraryEx(core,IntPtr.Zero,seguro)==IntPtr.Zero)throw new InvalidOperationException("VLC incompatível.");
        IntPtr h=LoadLibraryEx(vlc,IntPtr.Zero,seguro);
        if(h==IntPtr.Zero)throw new InvalidOperationException("VLC incompatível.");
        var v=Marshal.GetDelegateForFunctionPointer<Versao>(NativeLibrary.GetExport(h,"libvlc_get_version"));
        if(!(Marshal.PtrToStringUTF8(v())??"").StartsWith("3.",StringComparison.Ordinal))throw new InvalidOperationException("Exige VLC 3.x.");
        return h;
    }
    internal MotorVlcLocal(Uri uri,string usuario,string senha,IntPtr janela)
    {
        if(janela==IntPtr.Zero||uri.Scheme!="rtsp"||uri.UserInfo.Length!=0)throw new InvalidOperationException();
        dll=Biblioteca.Value;
        try
        {
            string[] args=["--quiet","--no-audio","--no-video-title-show","--no-interact","--no-osd","--rtsp-tcp","--network-caching=800"];
            var ponteiros=args.Select(Marshal.StringToCoTaskMemUTF8).ToArray();
            IntPtr argv=Marshal.AllocHGlobal(IntPtr.Size*ponteiros.Length);
            try{Marshal.Copy(ponteiros,0,argv,ponteiros.Length);instancia=Funcao<Criar>("libvlc_new")(ponteiros.Length,argv);}
            finally{Marshal.FreeHGlobal(argv);foreach(var ponteiro in ponteiros)Marshal.FreeCoTaskMem(ponteiro);}
            if(instancia==IntPtr.Zero)throw new InvalidOperationException("LibVLC não iniciou.");
            midia=Funcao<Localizacao>("libvlc_media_new_location")(instancia,uri.AbsoluteUri);
            if(midia==IntPtr.Zero)throw new InvalidOperationException();
            var opcao=Funcao<Opcao>("libvlc_media_add_option");
            opcao(midia,":rtsp-tcp");
            if(usuario.Length>0){opcao(midia,":rtsp-user="+usuario);opcao(midia,":rtsp-pwd="+senha);}
            player=Funcao<CriarPlayer>("libvlc_media_player_new_from_media")(midia);
            if(player==IntPtr.Zero)throw new InvalidOperationException();
            Funcao<DefinirJanela>("libvlc_media_player_set_hwnd")(player,janela);
            if(Funcao<Inteiro>("libvlc_media_player_play")(player)!=0)throw new InvalidOperationException("Decodificador não iniciou.");
            iniciou=true;
        }
        catch{Dispose();throw;}
    }
    internal int Estado=>player==IntPtr.Zero?0:Funcao<Inteiro>("libvlc_media_player_get_state")(player);
    internal bool TemVideo=>player!=IntPtr.Zero&&Funcao<SemSinal>("libvlc_media_player_has_vout")(player)>0;
    public void Dispose()
    {
        if(player!=IntPtr.Zero)
        {
            if(iniciou)Funcao<Liberar>("libvlc_media_player_stop")(player);
            Funcao<Liberar>("libvlc_media_player_release")(player);player=IntPtr.Zero;
        }
        if(midia!=IntPtr.Zero){Funcao<Liberar>("libvlc_media_release")(midia);midia=IntPtr.Zero;}
        if(instancia!=IntPtr.Zero){Funcao<Liberar>("libvlc_release")(instancia);instancia=IntPtr.Zero;}
    }
}
internal sealed class JanelaVideoVlc : Window
{
    private readonly SuperficieVlc superficie=new();
    private readonly TextBlock estado=new(){Text="Iniciando decodificador...",Margin=new Thickness(10),TextWrapping=TextWrapping.Wrap};
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    private MotorVlcLocal? motor;
    private bool encerrando,liberado;
    internal JanelaVideoVlc(DispositivoInventariado d,Uri uri,string usuario,string senha)
    {
        Title="Vídeo local · "+d.Name;Width=1024;Height=670;MinWidth=550;MinHeight=360;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"InkBrush");SetResourceReference(ForegroundProperty,"TextBrush");
        var p=new DockPanel();
        var barra=new StackPanel{Orientation=Orientation.Vertical};
        var sair=new Button{Content="Encerrar reprodução",Margin=new Thickness(10)};
        sair.SetResourceReference(StyleProperty,"Ghost");sair.Click+=(_,_)=>Close();
        barra.Children.Add(sair);barra.Children.Add(estado);DockPanel.SetDock(barra,Dock.Top);p.Children.Add(barra);p.Children.Add(superficie);Content=p;
        Loaded+=(_,_)=>{
            try
            {
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"cftv:{d.Id}");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,$"cftv:{d.Id}");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"cftv:{d.Id}");
                motor=new MotorVlcLocal(uri,usuario,senha,superficie.Janela);
                timer.Start();
            }
            catch(Exception){estado.Text="VLC 3.x não disponível ou reprodução recusada. Confira instalação oficial, arquitetura e acesso.";}
        };
        timer.Tick+=(_,_)=>{
            try
            {
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"cftv:{d.Id}");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,$"cftv:{d.Id}");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"cftv:{d.Id}");
                if(motor is not null)estado.Text=motor.Estado switch {1=>"Conectando",2=>"Buffering",3=>motor.TemVideo?"Decodificador reproduzindo vídeo":"Reprodução sem saída de vídeo confirmada",4=>"Pausado",5=>"Parado",6=>"Finalizado",7=>"Erro de reprodução",_=>"Aguardando mídia"};
            }
            catch{Close();}
        };
        Closing+=async(_,e)=>{
            if(liberado)return;
            e.Cancel=true;if(encerrando)return;encerrando=true;timer.Stop();estado.Text="Encerrando reprodução...";
            var atual=motor;motor=null;
            try{if(atual is not null)await Task.Run(atual.Dispose);}catch{}
            finally{liberado=true;Close();}
        };
    }
}
