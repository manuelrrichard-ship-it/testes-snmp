using System.Windows;
using System.Windows.Controls;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Security;

namespace Netgatewaysaver;

internal sealed class JanelaDeMudancasNetconf : Window
{
    private readonly DispositivoInventariado equipamento;
    private readonly CancellationTokenSource fim=new();
    private readonly TextBox porta=new(){Text="830"},usuario=new(),chave=new(),ordem=new(),config=new(){AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=165,MaxLength=524288,TextWrapping=TextWrapping.Wrap};
    private readonly PasswordBox senha=new();
    private readonly ComboBox planos=new(){MinHeight=32};
    private readonly TextBlock detalhePlano=new(){TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock estado=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,6)};
    private readonly Button validar=new(){Content="Validar e descartar"},aplicar=new(){Content="Iniciar commit provisório"},
        confirmar=new(){Content="Confirmar após validar serviço",IsEnabled=false},cancelar=new(){Content="Solicitar rollback",IsEnabled=false};
    private TaskCompletionSource<bool>? decisao;
    private bool emCurso,fechando;
    internal JanelaDeMudancasNetconf(DispositivoInventariado d)
    {
        equipamento=d;Title="NETCONF · "+d.Name;Width=840;Height=790;MinWidth=560;MinHeight=550;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"InkBrush");SetResourceReference(ForegroundProperty,"TextBrush");
        var p=new StackPanel{Margin=new Thickness(20)};
        p.Children.Add(new TextBlock{Text="Mudança controlada · "+d.Address,FontSize=22});
        p.Children.Add(new TextBlock{Text="Exige janela autorizada e acesso alternativo ao equipamento. O commit é temporário até confirmação explícita. Não use em equipamento sem homologação.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)});
        Adicionar(p,"Plano temporário de contingência (opcional)",planos);
        var atualizar=new Button{Content="Atualizar planos do NOC",Margin=new Thickness(0,6,0,3)};
        atualizar.SetResourceReference(StyleProperty,"Ghost");atualizar.Click+=(_,_)=>AtualizarPlanos();
        p.Children.Add(atualizar);p.Children.Add(detalhePlano);
        planos.SelectionChanged+=(_,_)=>{if(planos.SelectedItem is PlanoMudancaBackbone x)detalhePlano.Text=x.Prefixo+" · "+x.Peer+" → "+x.NextHop+" · "+x.LivreMbps.ToString(System.Globalization.CultureInfo.InvariantCulture)+" Mbps livres no cálculo. "+x.Justificativa+" · Revise o XML YANG e a política, o plano não valida sua semântica.";else detalhePlano.Text="Mudança manual sem vínculo com plano de contingência.";};
        Loaded+=(_,_)=>AtualizarPlanos();
        Adicionar(p,"Porta NETCONF SSH",porta);Adicionar(p,"Usuário",usuario);Adicionar(p,"Senha (não armazenada)",senha);
        Adicionar(p,"SHA256 da chave SSH validada externamente",chave);
        Adicionar(p,"XML config (merge YANG; não cole RPCs)",config);
        Adicionar(p,"Para aplicar, digite exatamente APLICAR "+d.Address,ordem);
        p.Children.Add(estado);
        foreach(var b in new[]{validar,aplicar,confirmar,cancelar}){b.Margin=new Thickness(0,7,0,0);b.SetResourceReference(StyleProperty,b==aplicar?"Primary":"Ghost");p.Children.Add(b);}
        Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        validar.Click+=async (_,_)=>await ExecutarAsync(false);aplicar.Click+=async (_,_)=>await ExecutarAsync(true);
        confirmar.Click+=(_,_)=>{confirmar.IsEnabled=false;cancelar.IsEnabled=false;decisao?.TrySetResult(true);};
        cancelar.Click+=(_,_)=>{confirmar.IsEnabled=false;cancelar.IsEnabled=false;decisao?.TrySetResult(false);};
        Closing+=(_,e)=>{if(emCurso){e.Cancel=true;fechando=true;decisao?.TrySetResult(false);fim.Cancel();estado.Text="Encerrando com rollback, aguarde o resultado."; }};
        Closed+=(_,_)=>{senha.Clear();fim.Cancel();};
    }
    private void AtualizarPlanos()
    {
        if(emCurso)return;
        try{planos.ItemsSource=RegistroDePlanosBackbone.Consultar(equipamento.Id,equipamento.Address);planos.SelectedIndex=-1;detalhePlano.Text="Selecione um plano ou mantenha a operação manual.";}
        catch(UnauthorizedAccessException){planos.ItemsSource=null;detalhePlano.Text="Sem autorização para consultar planos.";}
    }
    private static void Adicionar(StackPanel p,string rotulo,Control c)
    {
        p.Children.Add(new TextBlock{Text=rotulo,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,3)});
        if(c is TextBox)c.SetResourceReference(StyleProperty,"Field");
        p.Children.Add(c);
    }
    private async Task<bool> PedirConfirmacaoAsync(Guid id)
    {
        var tcs=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await Dispatcher.InvokeAsync(()=>
        {
            decisao=tcs;
            if(fim.IsCancellationRequested){tcs.TrySetResult(false);return;}
            estado.Text="Commit provisório "+id.ToString("N")+" · você tem até 65 segundos para verificar serviço e confirmar. Sem confirmação, rollback. Use acesso de contingência.";
            confirmar.IsEnabled=true;cancelar.IsEnabled=true;
        });
        return await tcs.Task;
    }
    private async Task ExecutarAsync(bool efetivar)
    {
        if(emCurso||!int.TryParse(porta.Text,out int p)){estado.Text="Informe a porta.";return;}
        if(efetivar&&(ordem.Text!="APLICAR "+equipamento.Address||
            MessageBox.Show("Confirmar mudança provisória exclusivamente no equipamento "+equipamento.Address+"? Garanta janela e acesso alternativo.","NETCONF",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes))
        {estado.Text="Mudança não autorizada.";return;}
        Guid? planoId=(planos.SelectedItem as PlanoMudancaBackbone)?.Id;
        if(efetivar&&planoId.HasValue&&MessageBox.Show("Confirme que o XML manual foi revisado para o prefixo e alvo do plano. A aplicação não valida a semântica da política BGP.","Plano de contingência",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        emCurso=true;validar.IsEnabled=false;aplicar.IsEnabled=false;planos.IsEnabled=false;
        string segredo=senha.Password;senha.Clear();
        try
        {
            var r=await TransacaoNetconf.ExecutarAsync(equipamento,p,usuario.Text.Trim(),segredo,chave.Text,config.Text,efetivar,
                PedirConfirmacaoAsync,s=>{_ = Dispatcher.InvokeAsync(()=>estado.Text=s);},fim.Token,planoId);
            estado.Text=r.Situacao+" · Transação "+r.Id.ToString("N");
        }
        catch(Exception){estado.Text="Não iniciado: verifique permissão, XML, parâmetros e chave SSH.";}
        finally
        {
            decisao?.TrySetResult(false);decisao=null;confirmar.IsEnabled=false;cancelar.IsEnabled=false;
            emCurso=false;planos.IsEnabled=!fim.IsCancellationRequested;if(efetivar)AtualizarPlanos();validar.IsEnabled=!fim.IsCancellationRequested;aplicar.IsEnabled=!fim.IsCancellationRequested;
            if(fechando)Close();
        }
    }
}
