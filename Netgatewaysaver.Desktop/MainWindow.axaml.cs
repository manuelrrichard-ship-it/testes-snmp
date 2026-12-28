using Avalonia.Controls;
using Avalonia.Interactivity;
using Netgatewaysaver.Desktop.ViewModels;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Security;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Desktop;

public partial class JanelaPrincipal : Window
{
    private AutenticadorLocal? autenticador;
    private readonly CancellationTokenSource cancelador = new();
    private CentralNoc? central;
    private DadosNoc? dados;
    private bool salvando;
    private bool encerrada;
    public JanelaPrincipal()
    {
        InitializeComponent();
        TipoAtivo.ItemsSource = CadastroNoc.Tipos;
        TipoAtivo.SelectedItem = "Switch";
        try
        {
            _ = RegistroDeProvedoresDaPlataforma.Atual;
            autenticador = new AutenticadorLocal();
            if (autenticador.PrecisaCriarAdministradorInicial)
            {
                TituloAcesso.Text = "Criar administrador inicial";
                Entrar.Content = "Criar conta e entrar";
                ErroAcesso.Text = "Use uma senha exclusiva com 14 ou mais caracteres.";
            }
        }
        catch (Exception e) { Entrar.IsEnabled = false; ErroAcesso.Text = "Cofre local indisponível · " + e.GetType().Name; }
        Closing += async (_, evento) =>
        {
            if (encerrada) return;
            evento.Cancel = true;
            if (cancelador.IsCancellationRequested) return;
            cancelador.Cancel();
            IsEnabled = false;
            SessaoAplicacao.Encerrar();
            await Task.Yield();
            try
            {
                try { if (central != null) await central.DisposeAsync(); }
                finally { if (dados != null) await dados.DisposeAsync(); }
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError("Falha ao encerrar o NOC. {0}", ex.GetType().Name); }
            finally
            {
                encerrada = true;
                Close();
            }
        };
        Closed += (_, _) => cancelador.Dispose();
    }
    private async void AoEntrar(object? sender, RoutedEventArgs args)
    {
        if (autenticador == null) return;
        Entrar.IsEnabled = false;
        try
        {
            string login = Login.Text ?? "", senha = Senha.Text ?? "";
            Senha.Text = "";
            var usuario = await Task.Run(() =>
            {
                if (autenticador.PrecisaCriarAdministradorInicial) autenticador.CriarAdministradorInicial(login, senha);
                return autenticador.Autenticar(login, senha);
            });
            if (cancelador.IsCancellationRequested) return;
            SessaoAplicacao.Iniciar(autenticador, new ControleDeAcesso(new GerenciadorDeAprovacoes(autenticador), autenticador), usuario);
            Acesso.IsVisible = false;
            Painel.IsVisible = true;
            bool permitido = usuario.Cargo is CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes;
            BotaoNoc.IsVisible = BotaoAtivo.IsVisible = permitido;
            BotaoNoc.IsEnabled = BotaoAtivo.IsEnabled = false;
            if (permitido)
            {
                try
                {
                    SituacaoNoc.Text = "Abrindo o cadastro…";
                    var abertura = await DadosNoc.AbrirAsync(cancelador.Token);
                    if (cancelador.IsCancellationRequested) { await abertura.DisposeAsync(); return; }
                    dados = abertura;
                    var servico = await CentralNoc.IniciarAsync(dados, new MonitorSnmp(), true);
                    if (cancelador.IsCancellationRequested) { await servico.DisposeAsync(); return; }
                    central = servico;
                    BotaoAtivo.IsEnabled = dados.Aviso is null;
                    BotaoNoc.IsEnabled = true;
                    SituacaoNoc.Text = dados.Aviso ?? $"{dados.Origem} · {dados.Equipamentos.Count} equipamentos";
                }
                catch (Exception e) { SituacaoNoc.Text = "Central indisponível · " + DadosNoc.ExplicarFalha(e); }
            }
            var modelo = new PainelDeCapacidadesViewModel(dados?.Incidentes);
            DataContext = modelo;
            await modelo.ExecutarAtualizacaoContinuaAsync(cancelador.Token);
        }
        catch (OperationCanceledException) when (cancelador.IsCancellationRequested) { }
        catch (Exception e)
        {
            ErroAcesso.Text = e is ArgumentException ? e.Message : "Confira as credenciais e o acesso ao cofre do sistema.";
            SituacaoNoc.Text = "Falha de atualização · " + e.GetType().Name;
        }
        finally { Entrar.IsEnabled = true; }
    }
    private void AoAbrir(object? sender, RoutedEventArgs args)
    {
        try { central?.Abrir(); }
        catch { SituacaoNoc.Text = "Confira a sessão e o navegador padrão."; }
    }
    private void NovoAtivo(object? sender, RoutedEventArgs args)
    {
        AvisoCadastro.Text = "";
        Cadastro.IsVisible = true;
    }
    private void FecharCadastro(object? sender, RoutedEventArgs args)
    {
        NomeAtivo.Text = EnderecoAtivo.Text = Auth.Text = Priv.Text = UsuarioSnmp.Text = "";
        Cadastro.IsVisible = false;
    }
    private async void SalvarAtivo(object? sender, RoutedEventArgs args)
    {
        if (salvando || dados is null) return;
        salvando = true;
        Cadastro.IsEnabled = false;
        var ativos = dados.Equipamentos;
        try
        {
            SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento, "inventario");
            if (dados.Aviso is not null || SessaoAplicacao.UsuarioAtual.Cargo is not (CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes))
                throw new UnauthorizedAccessException();
            bool snmp = UsarSnmp.IsChecked == true;
            if (snmp) SessaoAplicacao.Exigir(PermissaoAplicacao.GerenciarCredenciais, "inventario");
            var d = new DispositivoInventariado
            {
                Name = NomeAtivo.Text?.Trim() ?? "",
                Address = EnderecoAtivo.Text?.Trim() ?? "",
                Type = TipoAtivo.SelectedItem as string ?? "Outro",
                SnmpEnabled = snmp,
                SnmpVersion = 3,
                SnmpV3UserName = snmp ? UsuarioSnmp.Text ?? "" : "",
                SnmpV3AuthenticationPassword = snmp ? Auth.Text ?? "" : "",
                SnmpV3PrivacyPassword = snmp ? Priv.Text ?? "" : ""
            };
            if (Uri.CheckHostName(d.Address) == UriHostNameType.Unknown || ativos.Any(a => a.Address.Equals(d.Address, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Endereço inválido ou repetido.");
            var lista = ativos.Append(d).ToArray();
            await dados.SalvarInventarioAsync(ativos, lista, cancelador.Token);
            SituacaoNoc.Text = $"{dados.Origem} · {lista.Length} equipamentos";
            FecharCadastro(sender, args);
        }
        catch (Exception e) { AvisoCadastro.Text = e is ArgumentException ? e.Message : DadosNoc.ExplicarFalha(e); }
        finally { salvando = false; Cadastro.IsEnabled = true; }
    }
}
