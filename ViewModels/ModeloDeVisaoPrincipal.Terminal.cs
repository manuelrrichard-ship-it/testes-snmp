using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Netgatewaysaver.Services;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal
{
    private readonly BufferDeTerminal _terminalBuffer = new();

    public Func<string, bool>? ConfirmSshHostKey { get; set; }
    private ISessaoDeTerminal? _session;
    private DispatcherTimer? _terminalTimer;
    private volatile bool _terminalDirty;

    [ObservableProperty] private string _terminalText = "";
    [ObservableProperty] private string _terminalStatus = "Desconectado.";

    [ObservableProperty,
     NotifyPropertyChangedFor(nameof(IsNetworkSession)),
     NotifyPropertyChangedFor(nameof(IsConsoleSession)),
     NotifyPropertyChangedFor(nameof(IsSshSession))]
    private int _terminalProtocolIndex;

    [ObservableProperty] private string _terminalHost = "";
    [ObservableProperty] private string _terminalPort = "22";
    [ObservableProperty] private string _terminalUser = "";
    [ObservableProperty] private string? _consolePort;
    [ObservableProperty] private string _consoleBaud = "9600";
    [ObservableProperty] private IReadOnlyList<string> _comPorts = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanConnectTerminal))]
    private bool _isTerminalConnected;

    public bool IsNetworkSession => TerminalProtocolIndex != 2;
    public bool IsConsoleSession => TerminalProtocolIndex == 2;
    public bool IsSshSession => TerminalProtocolIndex == 0;
    public bool CanConnectTerminal => !IsTerminalConnected;

    public string TerminalEnterText => _session?.TextoEnter ?? "\r";
    public string TerminalBackspaceText => _session?.TextoBackspace ?? "\b";

    partial void OnTerminalProtocolIndexChanged(int value)
    {
        if (value == 0 && TerminalPort is "23" or "") TerminalPort = "22";
        else if (value == 1 && TerminalPort == "22") TerminalPort = "23";
    }

    public async Task ConectarTerminalAsync(string password)
    {
        EncerrarTerminal();
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto, $"terminal:{TerminalHost.Trim()}");
        _terminalBuffer.Limpar();
        TerminalText = "";

        ISessaoDeTerminal session;
        try
        {
            session = TerminalProtocolIndex switch
            {
                0 => new SessaoSsh(ExigirHost(), AnalisarPorta(TerminalPort, 22), ExigirUsuario(), password, ConfirmSshHostKey),
                1 => new SessaoTelnet(ExigirHost(), AnalisarPorta(TerminalPort, 23)),
                _ => new SessaoSerial(ConsolePort ?? "", AnalisarTaxaSerial(ConsoleBaud))
            };
        }
        catch (FormatException ex)
        {
            TerminalStatus = ex.Message;
            return;
        }

        session.DadosRecebidos += data =>
        {
            _terminalBuffer.Acrescentar(data);
            _terminalDirty = true;
        };
        session.Aviso += message => AcrescentarAvisoAoTerminal(message);
        session.Encerrada += message => Application.Current.Dispatcher.InvokeAsync(() => AoEncerrarTerminal(session, message));

        TerminalStatus = $"Conectando a {session.Descricao}…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await session.ConectarAsync(cts.Token);
        }
        catch (Exception ex)
        {
            TerminalStatus = $"Falha: {ex.GetBaseException().Message}";
            AcrescentarAvisoAoTerminal(TerminalStatus);
            session.Dispose();
            AtualizarTextoDoTerminal();
            return;
        }

        _session = session;
        IsTerminalConnected = true;
        TerminalStatus = $"Conectado: {session.Descricao}";

        _terminalTimer ??= CriarTemporizadorDoTerminal();
        _terminalTimer.Start();
    }

    private string ExigirHost()
    {
        var host = TerminalHost.Trim();
        if (host.Length == 0) throw new FormatException("Informe o host ou IP do equipamento.");
        if (host.Length > 253 || host.Any(char.IsControl) || host.Any(char.IsWhiteSpace)
            || host.Contains('/') || host.Contains('\\'))
            throw new FormatException("Host inválido. Informe somente um IP ou nome DNS, sem espaços ou caminhos.");
        if (!System.Net.IPAddress.TryParse(host, out _) && Uri.CheckHostName(host) != UriHostNameType.Dns)
            throw new FormatException("O host informado não é um endereço IP ou nome DNS válido.");
        return host;
    }

    private string ExigirUsuario()
    {
        string user = TerminalUser.Trim();
        if (user.Length is < 1 or > 128 || user.Any(char.IsControl))
            throw new FormatException("Informe um usuário SSH válido (1 a 128 caracteres, sem caracteres de controle).");
        return user;
    }

    private static int AnalisarPorta(string text, int fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        if (int.TryParse(text, out int port) && port is >= 1 and <= 65535) return port;
        throw new FormatException("Porta inválida: use um número de 1 a 65535.");
    }

    private static int AnalisarTaxaSerial(string text)
    {
        if (int.TryParse(text, out int baud) && baud is >= 300 and <= 4_000_000) return baud;
        throw new FormatException("Velocidade (baud) inválida. Equipamentos de rede costumam usar 9600.");
    }

    private DispatcherTimer CriarTemporizadorDoTerminal()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) => AtualizarTextoDoTerminal();
        return timer;
    }

    private void AtualizarTextoDoTerminal()
    {
        if (!_terminalDirty) return;
        _terminalDirty = false;
        TerminalText = _terminalBuffer.ObterInstantaneo();
    }

    private void AcrescentarAvisoAoTerminal(string message)
    {
        _terminalBuffer.Acrescentar(Encoding.UTF8.GetBytes($"\r\n[{message}]\r\n"));
        _terminalDirty = true;
    }

    private void AoEncerrarTerminal(ISessaoDeTerminal session, string message)
    {
        if (!ReferenceEquals(_session, session)) return;

        EncerrarTerminal();
        AcrescentarAvisoAoTerminal(message);
        AtualizarTextoDoTerminal();
        TerminalStatus = message;
    }

    private void EncerrarTerminal()
    {
        var session = _session;
        _session = null;

        if (session is not null)
        {
            try { session.Dispose(); }
            catch {                    }
        }

        IsTerminalConnected = false;
        AtualizarTextoDoTerminal();
        _terminalTimer?.Stop();
    }

    public void EnviarTextoDoTerminal(string text)
    {
        try
        {
            _ = SessaoAplicacao.UsuarioAtual;
            _session?.Enviar(text);
        }
        catch (UnauthorizedAccessException ex)
        {
            EncerrarTerminal();
            TerminalStatus = $"Sessão encerrada por perda de autorização: {ex.Message}";
        }
        catch (Exception ex)
        {
            TerminalStatus = $"Falha ao enviar: {ex.GetBaseException().Message}";
        }
    }

    [RelayCommand]
    private void DesconectarTerminal()
    {
        EncerrarTerminal();
        TerminalStatus = "Desconectado.";
    }

    [RelayCommand]
    private void LimparTerminal()
    {
        _terminalBuffer.Limpar();
        TerminalText = "";
    }
}
