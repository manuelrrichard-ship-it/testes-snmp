using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Controls.Primitives;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.ViewModels;
using Netgatewaysaver.Security;

namespace Netgatewaysaver;

public partial class JanelaPrincipal : Window
{
    private readonly ModeloDeVisaoPrincipal _vm = new();
    private readonly UsuarioAutenticado _usuarioAtual;

    public JanelaPrincipal(UsuarioAutenticado usuario)
    {
        _usuarioAtual = usuario ?? throw new ArgumentNullException(nameof(usuario));
        InitializeComponent();
        Title = $"Netgatewaysaver — {_usuarioAtual.NomeDeUsuario} ({_usuarioAtual.Cargo})";
        UserManagementButton.Visibility = _usuarioAtual.Cargo is CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes
            ? Visibility.Visible : Visibility.Collapsed;
        AtalhoNoc.Visibility = UserManagementButton.Visibility;
        DataContext = _vm;
        _vm.ConfirmSshHostKey = ConfirmarNovaChaveSsh;

        SourceInitialized += (_, _) => UsarBarraDeTituloEscura();
        Loaded += async (_, _) => await IniciarCentral();
        Closing += async (_, evento) =>
        {
            if (_encerrada) return;
            evento.Cancel = true;
            if (_fim.IsCancellationRequested) return;
            _fim.Cancel();
            IsEnabled = false;
            EstadoNoc.Text = "Encerrando as coletas…";
            await Task.Yield();
            try
            {
                _vm.Parar();
                if (_abertura != null) await _abertura;
                try { if (_central != null) await _central.DisposeAsync(); }
                finally { if (_dados != null) await _dados.DisposeAsync(); }
            }
            catch (Exception ex) { Trace.TraceError("Falha ao encerrar o NOC. {0}", ex.GetType().Name); }
            finally
            {
                SessaoAplicacao.Encerrar();
                _encerrada = true;
                Close();
            }
        };
    }


    private void AoAbrirNmsOptico(object sender,RoutedEventArgs e)
    {
        if(_vm.SelectedDevice is not { } linha||linha.Type!="NMS"){MessageBox.Show("Cadastre o controlador com tipo NMS e selecione-o.");return;}
        try
        {
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"nms:{linha.Id}");
            SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"nms:{linha.Id}");
            new JanelaDeNmsOptico(linha.Device,_vm.Devices.Select(x=>x.Device).ToArray()){Owner=this}.ShowDialog();
        }
        catch(UnauthorizedAccessException){MessageBox.Show("Consulta NMS não autorizada.");}
    }

    private void AoAbrirCftv(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedDevice is not { } linha || linha.Type is not ("Câmera" or "NVR"))
        { MessageBox.Show("Selecione uma câmera ou NVR no inventário."); return; }
        try
        {
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, $"cftv:{linha.Id}");
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario, $"cftv:{linha.Id}");
            new JanelaDeCftv(linha.Device) { Owner = this }.ShowDialog();
        }
        catch (UnauthorizedAccessException) { MessageBox.Show("Consulta CFTV não autorizada."); }
    }

    private void AoAbrirConfiguracoes(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedDevice is not { } linha) return;
        try
        {
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario, $"ncm:{linha.Id}");
            SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto, $"ncm:{linha.Id}");
            new JanelaDeConfiguracoes(linha.Device) { Owner = this }.ShowDialog();
        }
        catch (UnauthorizedAccessException) { MessageBox.Show("Acesso ao NCM não autorizado."); }
    }

    private bool _encerrada;
    private Task? _abertura;
    private readonly CancellationTokenSource _fim = new();
    private Noc.DadosNoc? _dados;
    private Noc.CentralNoc? _central;
    private Task IniciarCentral()
    {
        if (_central != null || _fim.IsCancellationRequested) return Task.CompletedTask;
        if (_abertura is { IsCompleted: false }) return _abertura;
        return _abertura = AbrirCentralAsync();
    }
    private async Task AbrirCentralAsync()
    {
        try
        {
            if (_dados is null)
            {
                EstadoNoc.Text = "Abrindo o cadastro…";
                var dados = await Noc.DadosNoc.AbrirAsync(_fim.Token);
                if (_fim.IsCancellationRequested) { await dados.DisposeAsync(); return; }
                _dados = dados;
                _vm.Iniciar(dados);
            }
            if (_usuarioAtual.Cargo is not (CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes))
            {
                EstadoNoc.Text = "Mapa restrito ao NOC e à administração de redes.";
                return;
            }
            var servico = await Noc.CentralNoc.IniciarAsync(_dados, _vm.MonitorDaRede);
            if (_fim.IsCancellationRequested) { await servico.DisposeAsync(); return; }
            _central = servico;
            EstadoNoc.Text = _dados.Aviso ?? $"{_dados.Origem} · {_dados.Equipamentos.Count} equipamentos na abertura";
        }
        catch (Exception ex) { EstadoNoc.Text = Noc.DadosNoc.ExplicarFalha(ex); }
    }
    private async void AbrirNoc(object sender, RoutedEventArgs e)
    {
        await IniciarCentral();
        try { _central?.Abrir(); }
        catch { EstadoNoc.Text = "Verifique a sessão e o navegador padrão."; }
    }

    private bool ConfirmarNovaChaveSsh(string mensagem)
    {
        MessageBoxResult resultado = Dispatcher.Invoke(() => MessageBox.Show(
            this,
            mensagem,
            "Confirmar identidade do equipamento SSH",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No));
        return resultado == MessageBoxResult.Yes;
    }

    private void AoExportar(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Exportar redes",
            Filter = "CSV (*.csv)|*.csv",
            FileName = $"redes-wifi-{DateTime.Now:yyyyMMdd-HHmmss}.csv"
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var csv = Exportador.ExportarCsv(_vm.Networks.Where(n => n.MissedScans == 0));
            File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Não foi possível salvar o arquivo.\n\n{ex.Message}", "Exportar redes",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AoAbrirQuadro(object sender, MouseButtonEventArgs e)
    {
        if (_vm.SelectedFrame is not null) _vm.AbrirQuadroSelecionadoCommand.Execute(null);
    }

    private async void AoSalvarEquipamento(object sender, RoutedEventArgs e)
    {

        try
        {
            if (await _vm.SaveDeviceAsync(CommunityInput.Password, SnmpV3UserInput.Text,
                SnmpV3AuthInput.Password, SnmpV3PrivacyInput.Password))
            {
                CommunityInput.Clear();
                SnmpV3AuthInput.Clear();
                SnmpV3PrivacyInput.Clear();
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            MessageBox.Show(this, ex.Message, "Acesso controlado", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AoEditarEquipamento(object sender, RoutedEventArgs e)
    {
        CommunityInput.Clear();
        SnmpV3AuthInput.Clear();
        SnmpV3PrivacyInput.Clear();
        _vm.EditarDispositivoSelecionadoCommand.Execute(null);
    }

    private void AoLimparEquipamento(object sender, RoutedEventArgs e)
    {
        _vm.LimparFormularioDeDispositivoCommand.Execute(null);
        CommunityInput.Clear();
        SnmpV3UserInput.Clear();
        SnmpV3AuthInput.Clear();
        SnmpV3PrivacyInput.Clear();
    }

    private async void AoTestarEquipamento(object sender, RoutedEventArgs e)
    {
        try
        {
            await _vm.TestarSnmpAsync(CommunityInput.Password, SnmpV3UserInput.Text,
                SnmpV3AuthInput.Password, SnmpV3PrivacyInput.Password);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Testar SNMP", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AoAbrirVizinho(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: LinhaDeVizinho row }) _vm.AbrirPacoteDoVizinho(row);
    }

    private async void AoConectarTerminal(object sender, RoutedEventArgs e)
    {
        try
        {
            await _vm.ConectarTerminalAsync(PasswordInput.Password);
            TerminalBox.Focus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Terminal", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            PasswordInput.Clear();
        }
    }

    private void AoClicarNoTerminal(object sender, MouseButtonEventArgs e) => TerminalBox.Focus();

    private void AoAlterarTextoDoTerminal(object sender, TextChangedEventArgs e) => TerminalBox.ScrollToEnd();

    private void AoDigitarNoTerminal(object sender, TextCompositionEventArgs e)
    {
        if (!_vm.IsTerminalConnected) return;
        _vm.EnviarTextoDoTerminal(e.Text);
        e.Handled = true;
    }

    private void AoPressionarTeclaTerminal(object sender, KeyEventArgs e)
    {
        if (!_vm.IsTerminalConnected) return;

        var modifiers = Keyboard.Modifiers;
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control);
        bool alt = modifiers.HasFlag(ModifierKeys.Alt);
        bool shift = modifiers.HasFlag(ModifierKeys.Shift);

        if (ctrl && alt) return;

        string? send = null;

        if (ctrl)
        {
            if (e.Key == Key.V)
            {
                PasteIntoTerminal();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Insert) return;

            if (e.Key is >= Key.A and <= Key.Z) send = ((char)(e.Key - Key.A + 1)).ToString();
            else if (e.Key == Key.OemOpenBrackets) send = "\x1B";
        }
        else if (shift && e.Key == Key.Insert)
        {
            PasteIntoTerminal();
            e.Handled = true;
            return;
        }
        else
        {
            send = e.Key switch
            {
                Key.Enter => _vm.TerminalEnterText,
                Key.Back => _vm.TerminalBackspaceText,
                Key.Tab => "\t",
                Key.Escape => "\x1B",
                Key.Up => "\x1B[A",
                Key.Down => "\x1B[B",
                Key.Right => "\x1B[C",
                Key.Left => "\x1B[D",
                Key.Home => "\x1B[H",
                Key.End => "\x1B[F",
                Key.Delete => "\x1B[3~",
                Key.PageUp => "\x1B[5~",
                Key.PageDown => "\x1B[6~",
                _ => null
            };
        }

        if (send is null) return;
        _vm.EnviarTextoDoTerminal(send);
        e.Handled = true;
    }

    private void PasteIntoTerminal()
    {
        try
        {
            if (!Clipboard.ContainsText()) return;

            var text = Clipboard.GetText().Replace("\r\n", "\n").Replace("\n", _vm.TerminalEnterText);
            _vm.EnviarTextoDoTerminal(text);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {

        }
    }

    private void AoReiniciarComoAdministrador(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = Environment.ProcessPath;
            if (path is null) return;

            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (System.ComponentModel.Win32Exception)
        {

        }
    }

    private void UsarBarraDeTituloEscura()
    {
        var handle = new WindowInteropHelper(this).Handle;
        int enabled = 1;
        _ = DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void AoAbrirAprovacoes(object sender, RoutedEventArgs e)
    {
        try { new JanelaDeAprovacoes(SessaoAplicacao.UsuarioAtual) { Owner = this }.ShowDialog(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Aprovações", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void AoEncerrarSessao(object sender, RoutedEventArgs e)
    {
        SessaoAplicacao.Encerrar();
        Close();
    }

    private void AoGerenciarUsuarios(object sender, RoutedEventArgs e)
    {
        try { new JanelaDeGerenciamentoDeUsuarios(SessaoAplicacao.UsuarioAtual) { Owner = this }.ShowDialog(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Gestão de usuários", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
