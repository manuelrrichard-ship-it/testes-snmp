using System.Windows;
using System.Windows.Controls;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Armazenamento;

namespace Netgatewaysaver;

internal sealed class JanelaDeConfiguracoes : Window
{
    private readonly CancellationTokenSource fim = new();
    private readonly DispositivoInventariado equipamento;
    private readonly ComboBox perfil = new() { ItemsSource = RepositorioDeConfiguracoes.Perfis, SelectedIndex = 0 };
    private readonly TextBox porta = new() { Text = "22" };
    private readonly TextBox usuario = new();
    private readonly PasswordBox senha = new();
    private readonly TextBox chave = new();
    private readonly TextBlock estado = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ListBox historico = new() { MinHeight = 125 };
    private readonly Button capturar = new() { Content = "Salvar cópia protegida" };

    internal JanelaDeConfiguracoes(DispositivoInventariado dispositivo)
    {
        equipamento = dispositivo;
        Title = "NCM · " + dispositivo.Name;
        Width = 720; Height = 650; MinWidth = 550; MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "InkBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        var painel = new StackPanel { Margin = new Thickness(22) };
        painel.Children.Add(new TextBlock { Text = "Configurações de rede · " + dispositivo.Address, FontSize = 21, TextWrapping = TextWrapping.Wrap });
        Adicionar(painel, "Perfil de CLI (somente leitura)", perfil);
        Adicionar(painel, "Porta SSH", porta);
        Adicionar(painel, "Usuário SSH", usuario);
        Adicionar(painel, "Senha SSH (não será armazenada)", senha);
        Adicionar(painel, "SHA256 da chave SSH verificada por fonte confiável", chave);
        capturar.SetResourceReference(StyleProperty, "Primary");
        capturar.Margin = new Thickness(0, 18, 0, 12);
        painel.Children.Add(capturar);
        var mudancas=new Button {Content="NETCONF · mudança controlada"};
        mudancas.SetResourceReference(StyleProperty,"Ghost");
        mudancas.Margin=new Thickness(0,0,0,12);
        mudancas.Click+=(_,_)=>new JanelaDeMudancasNetconf(equipamento){Owner=this}.ShowDialog();
        painel.Children.Add(mudancas);
        var engenhariaTe=new Button{Content="Engenharia TE · SR-MPLS / PCEP / BGP-LS",Margin=new Thickness(0,0,0,12)};
        engenhariaTe.SetResourceReference(StyleProperty,"Ghost");
        engenhariaTe.Click+=(_,_)=>new JanelaDeEngenhariaTe(equipamento){Owner=this}.ShowDialog();
        painel.Children.Add(engenhariaTe);painel.Children.Add(estado);
        Adicionar(painel, "Histórico local · alterações de linhas em relação à versão anterior do mesmo perfil", historico);
        Content = new ScrollViewer { Content = painel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        capturar.Click += async (_, _) => await CapturarAsync();
        Loaded += async (_, _) => await AtualizarAsync();
        Closed += (_, _) => { senha.Clear(); fim.Cancel(); };
    }

    private static void Adicionar(StackPanel painel, string rotulo, Control controle)
    {
        painel.Children.Add(new TextBlock { Text = rotulo, Margin = new Thickness(0, 12, 0, 4), TextWrapping = TextWrapping.Wrap });
        if (controle is TextBox) controle.SetResourceReference(StyleProperty, "Field");
        painel.Children.Add(controle);
    }

    private async Task AtualizarAsync()
    {
        try
        {
            var registros = await RepositorioDeConfiguracoes.ConsultarAsync(equipamento.Id, fim.Token);
            historico.ItemsSource = registros.Select(x => $"{x.Instante.ToLocalTime():g} · {x.Perfil} · {x.Operador} · {x.Linhas} linhas · " +
                (x.Mudou ? $"+{x.Acrescentadas} / -{x.Removidas} (ou reordenação)" : "primeira versão ou sem mudança")).ToArray();
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!fim.IsCancellationRequested) estado.Text = "Histórico indisponível ou acesso não autorizado."; }
    }

    private async Task CapturarAsync()
    {
        if (!int.TryParse(porta.Text, out int p) || perfil.SelectedItem is not string selecionado) { estado.Text = "Informe perfil e porta válidos."; return; }
        capturar.IsEnabled = false;
        estado.Text = "Consultando a configuração por SSH...";
        string segredo = senha.Password;
        senha.Clear();
        try
        {
            await RepositorioDeConfiguracoes.CapturarAsync(equipamento, selecionado, p, usuario.Text.Trim(), segredo, chave.Text, fim.Token);
            estado.Text = "Cópia local criptografada salva.";
            await AtualizarAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception) { estado.Text = "Não foi possível salvar. Confira permissões, chave SSH, credenciais, perfil, resposta e limite do histórico (100)."; }
        finally { capturar.IsEnabled = true; }
    }
}
