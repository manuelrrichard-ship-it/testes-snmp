using System.Windows;
using System.Windows.Controls;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver;

internal sealed class JanelaDeNmsOptico : Window
{
    private readonly CancellationTokenSource fim=new();
    private readonly DispositivoInventariado alvo;
    private readonly IReadOnlyList<DispositivoInventariado> inventario;
    private readonly ComboBox perfil=new(){ItemsSource=ConectorNmsOptico.Perfis,SelectedIndex=0};
    private readonly ComboBox operacao=new(),auth=new();
    private readonly TextBox porta=new(){Text="443"},usuario=new(),topologia=new();
    private readonly PasswordBox credencial=new();
    private readonly TextBlock estado=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};
    private readonly DataGrid tabela=new(){IsReadOnly=true,AutoGenerateColumns=true,MaxHeight=390};
    private readonly Button consultar=new(){Content="Consultar NMS (somente leitura)"};
    internal JanelaDeNmsOptico(DispositivoInventariado d,IReadOnlyList<DispositivoInventariado> ativos)
    {
        alvo=d;inventario=ativos;
        Title="NMS óptico · "+d.Name;Width=1000;Height=760;MinWidth=650;MinHeight=500;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"InkBrush");SetResourceReference(ForegroundProperty,"TextBrush");
        var p=new StackPanel{Margin=new Thickness(22)};
        p.Children.Add(new TextBlock{Text="Controlador óptico · "+d.Address,FontSize=22});
        Adicionar(p,"Perfil de integração",perfil);Adicionar(p,"Recurso",operacao);Adicionar(p,"Porta HTTPS",porta);
        Adicionar(p,"Autenticação",auth);Adicionar(p,"Usuário (Basic)",usuario);Adicionar(p,"Senha ou token (não armazenado)",credencial);
        Adicionar(p,"UUID de topologia (quando exigido pelo recurso TAPI)",topologia);
        consultar.Margin=new Thickness(0,14,0,0);consultar.SetResourceReference(StyleProperty,"Primary");
        p.Children.Add(consultar);p.Children.Add(estado);p.Children.Add(tabela);
        tabela.SetResourceReference(StyleProperty,"Table");
        Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        perfil.SelectionChanged+=(_,_)=>AtualizarPerfil();AtualizarPerfil();
        consultar.Click+=async (_,_)=>await ConsultarAsync();
        Closed+=(_,_)=>{credencial.Clear();fim.Cancel();};
    }
    private void AtualizarPerfil()
    {
        if(perfil.SelectedItem is not string p)return;
        operacao.ItemsSource=ConectorNmsOptico.Operacoes(p);operacao.SelectedIndex=0;
        auth.ItemsSource=p==ConectorNmsOptico.Perfis[0]?new[]{"Basic"}:new[]{"X-Auth-Token","Basic"};auth.SelectedIndex=0;
        porta.Text=p==ConectorNmsOptico.Perfis[1]?"26335":"443";
        credencial.Clear();
    }
    private static void Adicionar(StackPanel p,string rotulo,Control c)
    {
        p.Children.Add(new TextBlock{Text=rotulo,Margin=new Thickness(0,8,0,3)});
        if(c is TextBox)c.SetResourceReference(StyleProperty,"Field");
        p.Children.Add(c);
    }
    private async Task ConsultarAsync()
    {
        if(perfil.SelectedItem is not string p||operacao.SelectedItem is not string o||auth.SelectedItem is not string a||!int.TryParse(porta.Text,out int num))
        {estado.Text="Preencha perfil, recurso, autenticação e porta.";return;}
        consultar.IsEnabled=false;tabela.ItemsSource=null;estado.Text="Consultando a API registrada...";
        string segredo=credencial.Password;credencial.Clear();
        try
        {
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"nms:{alvo.Id}");
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,$"nms:{alvo.Id}");
            SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"nms:{alvo.Id}");
            using var prazo=CancellationTokenSource.CreateLinkedTokenSource(fim.Token);prazo.CancelAfter(TimeSpan.FromSeconds(45));
            var r=await ConectorNmsOptico.ConsultarAsync(p,o,alvo.Address.Trim(),num,a,usuario.Text.Trim(),segredo,topologia.Text.Trim(),inventario,prazo.Token);
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"nms:{alvo.Id}");
            estado.Text=r.Http is >=200 and <300?$"HTTP {r.Http} · {r.Milissegundos:F0} ms · {r.Bytes} bytes · {r.Campos.Length} campos reconhecidos. "+
                "Resposta consultada, não inventário completo; paginação e versão do fabricante podem limitar a cobertura. "+(r.Parcial?"Exibição limitada.":""):
                $"HTTP {r.Http} · consulta recusada ou indisponível.";
            tabela.ItemsSource=r.Campos;
        }
        catch(Exception){if(!fim.IsCancellationRequested)estado.Text="Consulta não concluída. Confira certificado TLS, versão do controlador, credencial, UUID, porta e permissões.";}
        finally{consultar.IsEnabled=true;}
    }
}
