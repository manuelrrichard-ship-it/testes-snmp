using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using Netgatewaysaver.Security;
using Netgatewaysaver.Plataformas.Windows;

namespace Netgatewaysaver
{
    public partial class App : Application
    {
        public static AutenticadorLocal Autenticador { get; private set; } = null!;
        public static GerenciadorDeAprovacoes Aprovacoes { get; private set; } = null!;
        public static ControleDeAcesso ControleDeAcesso { get; private set; } = null!;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            try
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;

                ProtecaoSegredosAplicacao.Configurar(new ProtecaoSegredosDpapi());
                Autenticador = new AutenticadorLocal();
                Aprovacoes = new GerenciadorDeAprovacoes(Autenticador);
                ControleDeAcesso = new ControleDeAcesso(Aprovacoes, Autenticador);
                var login = new JanelaDeLogin(Autenticador);
                if (login.ShowDialog() != true || login.Usuario is null)
                {
                    Shutdown();
                    return;
                }
                SessaoAplicacao.Iniciar(Autenticador, ControleDeAcesso, login.Usuario);
                var janela = new JanelaPrincipal(login.Usuario);
                MainWindow = janela;

                ShutdownMode = ShutdownMode.OnMainWindowClose;

                janela.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Não foi possível iniciar a autenticação segura.\n\n{ex.Message}",
                    "Netgatewaysaver — falha de segurança", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(-1);
            }
        }

        static App()
        {
            FrameworkElement.LanguageProperty.OverrideMetadata(
                typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)));
        }
    }
}
