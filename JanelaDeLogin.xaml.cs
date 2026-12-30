using System.IO;
using System.Windows;
using Netgatewaysaver.Security;

namespace Netgatewaysaver;

public partial class JanelaDeLogin : Window
{
    private readonly AutenticadorLocal _autenticador;
    private bool _primeiroAcesso;
    public UsuarioAutenticado? Usuario { get; private set; }

    public JanelaDeLogin(AutenticadorLocal autenticador)
    {
        InitializeComponent();
        _autenticador = autenticador;
        _primeiroAcesso = autenticador.PrecisaCriarAdministradorInicial;
        if (_primeiroAcesso)
        {
            Title = "Netgatewaysaver | Configuração inicial";
            Descricao.Text = "Primeiro acesso: crie a conta inicial de Administrador de redes. O cargo não pode ser escolhido no login.";
            ConfirmacaoLabel.Visibility = Visibility.Visible;
            ConfirmacaoInput.Visibility = Visibility.Visible;
            AcaoButton.Content = "Criar administrador e entrar";
        }
        Loaded += (_, _) => UsuarioInput.Focus();
    }

    private void AoAcionar(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_primeiroAcesso)
            {
                if (!string.Equals(SenhaInput.Password, ConfirmacaoInput.Password, StringComparison.Ordinal))
                    throw new ArgumentException("As senhas não conferem.");
                _autenticador.CriarAdministradorInicial(UsuarioInput.Text, SenhaInput.Password);
                _primeiroAcesso = false;
            }
            Usuario = _autenticador.Autenticar(UsuarioInput.Text, SenhaInput.Password);
            SenhaInput.Clear();
            ConfirmacaoInput.Clear();
            DialogResult = true;
        }
        catch (Exception ex) when (ex is ArgumentException or UnauthorizedAccessException or InvalidOperationException or IOException)
        {
            Mensagem.Text = ex.Message;
            SenhaInput.Clear();
            ConfirmacaoInput.Clear();
            SenhaInput.Focus();
        }
    }
}
