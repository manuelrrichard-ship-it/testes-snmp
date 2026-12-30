using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Netgatewaysaver.Security;

public sealed class JanelaDeAprovacoes : Window
{
    private readonly UsuarioAutenticado _usuario;
    private readonly ComboBox _permissao = new();
    private readonly TextBox _escopo = new();
    private readonly TextBox _justificativa = new();
    private readonly DataGrid _pendentes = new();
    private readonly DataGrid _auditoria = new();
    private readonly TextBox _observacao = new();
    private readonly TextBlock _status = new();

    public JanelaDeAprovacoes(UsuarioAutenticado usuario)
    {
        _usuario = usuario;
        Title = "Netgatewaysaver | Aprovações operacionais";
        Width = 900; Height = 620; MinWidth = 760; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(8, 11, 10));
        Foreground = Brushes.White;
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(CabecalhoLinkvia());
        root.Children.Add(new TextBlock { Text = "Aprovações operacionais", FontSize = 28, FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,14) });
        root.Children.Add(new TextBlock { Text = $"Sessão: {_usuario.NomeDeUsuario} • {_usuario.Cargo}", Foreground = new SolidColorBrush(Color.FromRgb(84,230,174)), Margin = new Thickness(0,0,0,14) });
        if (_usuario.Cargo is CargoUsuario.SuporteTecnico or CargoUsuario.SuporteDeCampo) CriarFormularioSolicitacao(root);
        else CriarFilaAprovacao(root);
        _status.TextWrapping = TextWrapping.Wrap;
        root.Children.Add(_status);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private void CriarFormularioSolicitacao(Panel root)
    {
        root.Children.Add(Label("Operação que precisa de aprovação"));
        _permissao.ItemsSource = new[] { PermissaoAplicacao.ExportarDados, PermissaoAplicacao.CadastrarEquipamento,
            PermissaoAplicacao.AlterarConfiguracao, PermissaoAplicacao.GerenciarCredenciais,
            PermissaoAplicacao.ExecutarComandoRemoto, PermissaoAplicacao.AlterarConfiguracaoDeRede };
        _permissao.SelectedIndex = 0; Estilizar(_permissao); root.Children.Add(_permissao);
        root.Children.Add(Label("Alvo e escopo exato (ex.: equipamento 10.20.0.1 / cadastrar no inventário)"));
        _escopo.Height = 64; _escopo.AcceptsReturn = true; Estilizar(_escopo); root.Children.Add(_escopo);
        root.Children.Add(Label("Justificativa operacional (mínimo 12 caracteres)"));
        _justificativa.Height = 90; _justificativa.AcceptsReturn = true; Estilizar(_justificativa); root.Children.Add(_justificativa);
        root.Children.Add(Button("Enviar solicitação ao NOC", (_, _) =>
        {
            try
            {
                var usuario = SessaoAplicacao.UsuarioAtual;
                var item = App.Aprovacoes.Solicitar(usuario, (PermissaoAplicacao)_permissao.SelectedItem!, _justificativa.Text, _escopo.Text);
                _status.Text = $"Solicitação registrada: {item.Id}. Validade de 15 minutos. Reexecute somente a operação e o escopo aprovados.";
                _status.Foreground = new SolidColorBrush(Color.FromRgb(84,230,174));
            }
            catch (Exception ex) { MostrarErro(ex); }
        }));
    }

    private void CriarFilaAprovacao(Panel root)
    {
        root.Children.Add(Label("Solicitações pendentes"));
        _pendentes.AutoGenerateColumns = true; _pendentes.IsReadOnly = true; _pendentes.Height = 300;
        Estilizar(_pendentes); root.Children.Add(_pendentes); AtualizarFila();
        root.Children.Add(Label("Observação obrigatória da decisão (mínimo 8 caracteres)"));
        _observacao.Height = 70; _observacao.AcceptsReturn = true; Estilizar(_observacao); root.Children.Add(_observacao);
        var botoes = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,12,0,0) };
        botoes.Children.Add(Button("Atualizar", (_, _) => AtualizarFila()));
        botoes.Children.Add(Button("Ver auditoria", (_, _) => MostrarAuditoria(root)));
        botoes.Children.Add(Button("Aprovar", (_, _) => Decidir(true)));
        botoes.Children.Add(Button("Rejeitar", (_, _) => Decidir(false)));
        root.Children.Add(botoes);
    }

    private void AtualizarFila() => _pendentes.ItemsSource = App.Aprovacoes.ListarPendentes(SessaoAplicacao.UsuarioAtual);

    private void MostrarAuditoria(Panel root)
    {
        _auditoria.AutoGenerateColumns = true;
        _auditoria.IsReadOnly = true;
        _auditoria.Height = 220;
        Estilizar(_auditoria);
        _auditoria.ItemsSource = App.Aprovacoes.ListarAuditoria(SessaoAplicacao.UsuarioAtual);
        if (!root.Children.Contains(_auditoria)) root.Children.Add(_auditoria);
    }

    private void Decidir(bool aprovar)
    {
        if (_pendentes.SelectedItem is not SolicitacaoAprovacao item) { _status.Text = "Selecione uma solicitação."; return; }
        try
        {
            var ator = SessaoAplicacao.UsuarioAtual;
            if (aprovar) App.Aprovacoes.Aprovar(item.Id, ator, _observacao.Text);
            else App.Aprovacoes.Rejeitar(item.Id, ator, _observacao.Text);
            _observacao.Clear(); AtualizarFila();
            _status.Text = aprovar ? "Solicitação aprovada." : "Solicitação rejeitada.";
            _status.Foreground = new SolidColorBrush(Color.FromRgb(84,230,174));
        }
        catch (Exception ex) { MostrarErro(ex); }
    }

    private void MostrarErro(Exception ex) { _status.Text = ex.Message; _status.Foreground = new SolidColorBrush(Color.FromRgb(255,119,119)); }
    private static Border CabecalhoLinkvia() => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(16,23,21)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(53,214,160)),
        BorderThickness = new Thickness(1,3,1,1),
        Padding = new Thickness(12,9,12,9),
        Margin = new Thickness(0,0,0,16),
        Child = new TextBlock
        {
            Text = "LINKVIA_  /  CONTROLE DE ACESSO",
            Foreground = new SolidColorBrush(Color.FromRgb(84,230,174)),
            FontFamily = new FontFamily("Consolas"),
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap
        }
    };

    private static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0,12,0,5), Foreground = new SolidColorBrush(Color.FromRgb(168,185,174)) };
    private static void Estilizar(Control c) { c.Margin = new Thickness(0,0,0,8); c.Padding = new Thickness(9); c.Background = new SolidColorBrush(Color.FromRgb(23,35,30)); c.Foreground = Brushes.White; }
    private static Button Button(string text, RoutedEventHandler click)
    {
        var b = new Button { Content = text, Padding = new Thickness(14,9,14,9), Margin = new Thickness(0,0,10,0), Background = new SolidColorBrush(Color.FromRgb(53,214,160)), Foreground = new SolidColorBrush(Color.FromRgb(7,17,12)), BorderThickness = new Thickness(1), FontWeight = FontWeights.SemiBold };
        b.Style = (Style)Application.Current.FindResource("Primary"); b.Click += click; return b;
    }
}
