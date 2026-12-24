using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Netgatewaysaver.Security;

public sealed class JanelaDeGerenciamentoDeUsuarios : Window
{
    private readonly UsuarioAutenticado _ator;
    private readonly DataGrid _grade = new();
    private readonly TextBox _nome = new();
    private readonly PasswordBox _senha = new();
    private readonly ComboBox _cargo = new();
    private readonly TextBlock _status = new();

    public JanelaDeGerenciamentoDeUsuarios(UsuarioAutenticado ator)
    {
        _ator = ator;
        if (ator.Cargo is not (CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes))
            throw new UnauthorizedAccessException("Somente NOC ou Administrador de redes pode gerenciar usuários.");
        Title = "Netgatewaysaver | Gestão de usuários"; Width = 760; Height = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(11,20,36)); Foreground = Brushes.White;
        var root = new StackPanel { Margin = new Thickness(22) };
        root.Children.Add(new TextBlock { Text = "Gestão de usuários", FontSize = 24, FontWeight = FontWeights.SemiBold });
        root.Children.Add(new TextBlock { Text = "O cargo é atribuído por operador autorizado, nunca pelo próprio usuário.", Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0,6,0,14) });
        _grade.Height = 230; _grade.AutoGenerateColumns = true; _grade.IsReadOnly = true; root.Children.Add(_grade);
        root.Children.Add(Label("Novo usuário")); _nome.Margin = new Thickness(0,0,0,8); root.Children.Add(_nome);
        root.Children.Add(Label("Senha inicial (mínimo 14 bytes)")); _senha.Margin = new Thickness(0,0,0,8); root.Children.Add(_senha);
        root.Children.Add(Label("Cargo")); _cargo.ItemsSource = Enum.GetValues<CargoUsuario>(); _cargo.SelectedItem = CargoUsuario.SuporteTecnico; root.Children.Add(_cargo);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,12,0,0) };
        actions.Children.Add(Botao("Criar usuário", Criar)); actions.Children.Add(Botao("Desativar selecionado", Desativar)); actions.Children.Add(Botao("Atualizar", (_,_) => Atualizar()));
        root.Children.Add(actions); _status.Margin = new Thickness(0,12,0,0); root.Children.Add(_status); Content = root; Atualizar();
    }

    private void Criar(object? sender, RoutedEventArgs e)
    {
        try
        {
            App.Autenticador.CriarUsuario(SessaoAplicacao.UsuarioAtual, _nome.Text, _senha.Password, (CargoUsuario)_cargo.SelectedItem!);
            _nome.Clear(); _senha.Clear(); Atualizar(); _status.Text = "Usuário cadastrado.";
        }
        catch (Exception ex) { _status.Text = ex.Message; }
    }

    private void Desativar(object? sender, RoutedEventArgs e)
    {
        if (_grade.SelectedItem is not UsuarioLinha linha) { _status.Text = "Selecione uma conta."; return; }
        try { App.Autenticador.DesativarUsuario(SessaoAplicacao.UsuarioAtual, linha.Id); Atualizar(); _status.Text = "Conta desativada."; }
        catch (Exception ex) { _status.Text = ex.Message; }
    }

    private void Atualizar() => _grade.ItemsSource = App.Autenticador.ListarUsuarios(SessaoAplicacao.UsuarioAtual)
        .Select(x => new UsuarioLinha(x.Id, x.NomeDeUsuario, x.Cargo.ToString(), x.Desativado)).ToArray();

    private sealed record UsuarioLinha(Guid Id, string NomeDeUsuario, string Cargo, bool Desativado);
    private static TextBlock Label(string text) => new() { Text = text, Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0,8,0,5) };
    private static Button Botao(string text, RoutedEventHandler click) { var b = new Button { Content = text, Padding = new Thickness(12,8,12,8), Margin = new Thickness(0,0,8,0), Background = new SolidColorBrush(Color.FromRgb(8,126,164)), Foreground = Brushes.White, BorderThickness = new Thickness(0) }; b.Click += click; return b; }
}
