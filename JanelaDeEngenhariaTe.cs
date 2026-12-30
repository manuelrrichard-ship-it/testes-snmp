using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver;

internal sealed class JanelaDeEngenhariaTe : Window
{
    private readonly DispositivoInventariado equipamento;
    private readonly TextBox porta=new(){Text="830"},usuario=new(),chave=new();
    private readonly PasswordBox senha=new();
    private readonly ComboBox modelo=new(){ItemsSource=new[]{"SR-MPLS","PCEP","Topologia IETF"},SelectedIndex=0};
    private readonly TextBlock estado=new(){TextWrapping=TextWrapping.Wrap};
    private readonly DataGrid tabela=new(){IsReadOnly=true,AutoGenerateColumns=true,MinHeight=220,MaxHeight=420,EnableRowVirtualization=true};
    private readonly Button consultar=new(){Content="Consultar modelo YANG"},importar=new(){Content="Importar UPDATE BGP-LS binário"};
    private readonly CancellationTokenSource fim=new();private bool ocupado;
    internal JanelaDeEngenhariaTe(DispositivoInventariado d)
    {
        equipamento=d;Title="Engenharia TE · "+d.Name;Width=1020;Height=750;MinWidth=620;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;SetResourceReference(BackgroundProperty,"InkBrush");SetResourceReference(ForegroundProperty,"TextBrush");
        var p=new StackPanel{Margin=new Thickness(18)};
        p.Children.Add(new TextBlock{Text="SR-MPLS · PCEP · BGP-LS",FontSize=24});
        p.Children.Add(new TextBlock{Text="Leitura NETCONF de modelos IETF ou decodificação offline de UPDATE BGP-LS completos. Sem anunciar rotas, delegar LSP ou alterar configurações.",TextWrapping=TextWrapping.Wrap});
        Adicionar(p,"Porta SSH/NETCONF",porta);Adicionar(p,"Usuário",usuario);Adicionar(p,"Senha (não armazenada)",senha);Adicionar(p,"SHA256 da chave do equipamento validada externamente",chave);Adicionar(p,"Modelo YANG",modelo);
        foreach(var b in new[]{consultar,importar}){b.SetResourceReference(StyleProperty,"Ghost");b.Margin=new Thickness(0,8,0,4);p.Children.Add(b);}
        p.Children.Add(estado);p.Children.Add(tabela);Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        consultar.Click+=async(_,_)=>await ConsultarAsync();importar.Click+=async(_,_)=>await ImportarAsync();
        Closed+=(_,_)=>{fim.Cancel();senha.Clear();};
    }
    private static void Adicionar(StackPanel p,string rotulo,Control c)
    {
        p.Children.Add(new TextBlock{Text=rotulo,Margin=new Thickness(0,7,0,3),TextWrapping=TextWrapping.Wrap});
        if(c is TextBox)c.SetResourceReference(StyleProperty,"Field");p.Children.Add(c);
    }
    private void Ocupado(bool valor){ocupado=valor;consultar.IsEnabled=!valor;importar.IsEnabled=!valor;}
    private async Task ConsultarAsync()
    {
        if(ocupado||!int.TryParse(porta.Text,out int p)||modelo.SelectedItem is not string m)return;
        Ocupado(true);tabela.ItemsSource=null;estado.Text="Consultando modelo...";
        string segredo=senha.Password;senha.Clear();
        try
        {
            var r=await LeitorNetconfDeEngenharia.ConsultarAsync(equipamento,p,usuario.Text.Trim(),segredo,chave.Text,m,fim.Token);
            if(!fim.IsCancellationRequested){tabela.ItemsSource=r;estado.Text=r.Length+" registros retornados. Topologia IETF não identifica a origem BGP-LS por si só.";}
        }
        catch{if(!fim.IsCancellationRequested)estado.Text="Consulta não concluída. Confira permissão, modelo YANG, credenciais e chave SSH.";}
        finally{Ocupado(false);}
    }
    private async Task ImportarAsync()
    {
        if(ocupado)return;
        try
        {
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"bgp-ls");
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"bgp-ls");
            var f=new OpenFileDialog{Filter="UPDATE BGP binário (*.bin)|*.bin|Todos os arquivos (*.*)|*.*",CheckFileExists=true,Multiselect=false};
            if(f.ShowDialog()!=true)return;
            Ocupado(true);tabela.ItemsSource=null;
            await using var fluxo=new FileStream(f.FileName,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(fluxo.Length is <19 or >2097152)throw new InvalidDataException();
            byte[] bytes=new byte[(int)fluxo.Length];await fluxo.ReadExactlyAsync(bytes,fim.Token);
            var linhas=await Task.Run(()=>LeitorBgpLs.Decodificar(bytes),fim.Token);
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"bgp-ls");
            if(!fim.IsCancellationRequested){tabela.ItemsSource=linhas;estado.Text=linhas.Length+" NLRIs BGP-LS AFI 16388 / SAFI 71. Captura histórica; não é LSDB atual. ADD-PATH e VPN não suportados.";}
        }
        catch{if(!fim.IsCancellationRequested)estado.Text="Arquivo não interpretado. Exporte mensagens BGP UPDATE completas, incluindo cabeçalho, sem ADD-PATH, não PCAP/MRT/TCP.";}
        finally{Ocupado(false);}
    }
}
