using System.IO;
using System.IO.Ports;
using System.Net.Sockets;
using System.Text;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Netgatewaysaver.Services;

public interface ISessaoDeTerminal : IDisposable
{
    event Action<byte[]>? DadosRecebidos;
    event Action<string>? Aviso;
    event Action<string>? Encerrada;

    string Descricao { get; }

    string TextoEnter { get; }

    string TextoBackspace { get; }

    Task ConectarAsync(CancellationToken ct);

    void Enviar(string text);
}

public enum EstadoDaChaveDoHost { Conhecida, Nova, Alterada }

public static class HostsConhecidos
{
    private static readonly object Gate = new();

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Netgatewaysaver", "known_hosts.txt");

    public static EstadoDaChaveDoHost Verificar(string host, string fingerprint)
    {
        ValidarEntrada(host, fingerprint);
        lock (Gate)
        {
            if (!File.Exists(FilePath)) return EstadoDaChaveDoHost.Nova;

            foreach (var line in File.ReadAllLines(FilePath))
            {
                var parts = line.Split('\t');
                if (parts.Length == 2 && parts[0] == host)
                    return parts[1] == fingerprint ? EstadoDaChaveDoHost.Conhecida : EstadoDaChaveDoHost.Alterada;
            }
            return EstadoDaChaveDoHost.Nova;
        }
    }

    public static void Salvar(string host, string fingerprint)
    {
        ValidarEntrada(host, fingerprint);
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.AppendAllText(FilePath, $"{host}\t{fingerprint}{Environment.NewLine}", new UTF8Encoding(false));
        }
    }

    private static void ValidarEntrada(string host, string fingerprint)
    {
        if (string.IsNullOrWhiteSpace(host) || host.Length > 260 || host.Any(char.IsControl)
            || host.Contains('\t') || host.Contains('\r') || host.Contains('\n'))
            throw new ArgumentException("Identificador do host SSH inválido.", nameof(host));
        if (string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length > 256 || fingerprint.Any(char.IsControl))
            throw new ArgumentException("Fingerprint SSH inválido.", nameof(fingerprint));
    }
}

public sealed class SessaoSsh(
    string host, int port, string user, string password,
    Func<string, bool>? confirmNewHostKey = null) : ISessaoDeTerminal
{
    private SshClient? _client;
    private ShellStream? _shell;

    public event Action<byte[]>? DadosRecebidos;
    public event Action<string>? Aviso;
    public event Action<string>? Encerrada;

    public string Descricao => $"ssh://{user}@{host}:{port}";
    public string TextoEnter => "\r";
    public string TextoBackspace => "\x7f";

    public async Task ConectarAsync(CancellationToken ct)
    {

        var keyboard = new KeyboardInteractiveAuthenticationMethod(user);
        bool promptNaoReconhecido = false;
        int promptsRespondidos = 0;
        keyboard.AuthenticationPrompt += (_, e) =>
        {
            foreach (var prompt in e.Prompts)
            {
                bool desafioDeSenha = System.Text.RegularExpressions.Regex.IsMatch(
                    prompt.Request ?? string.Empty, @"^\s*password\s*:\s*$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
                if (!desafioDeSenha || promptsRespondidos >= 1)
                {
                    prompt.Response = string.Empty;
                    promptNaoReconhecido = true;
                    continue;
                }
                prompt.Response = password;
                promptsRespondidos++;
            }
        };

        var info = new ConnectionInfo(host, port, user, new PasswordAuthenticationMethod(user, password), keyboard)
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        var client = new SshClient(info);
        client.HostKeyReceived += AoReceberChaveDoHost;
        client.ErrorOccurred += (_, e) => Encerrada?.Invoke($"Erro SSH: {e.Exception.Message}");

        try
        {
            await client.ConnectAsync(ct);
            if (promptNaoReconhecido)
                throw new UnauthorizedAccessException("O servidor SSH apresentou um desafio interativo não reconhecido. A senha não foi enviada a esse desafio.");
        }
        catch
        {
            client.Dispose();
            throw;
        }

        var shell = client.CreateShellStream("xterm", 120, 40, 0, 0, 8192);
        shell.DataReceived += (_, e) => DadosRecebidos?.Invoke(e.Data);
        shell.Closed += (_, _) => Encerrada?.Invoke("Sessão SSH encerrada pelo equipamento.");

        _client = client;
        _shell = shell;
    }

    private void AoReceberChaveDoHost(object? sender, HostKeyEventArgs e)
    {
        string key = $"{host}:{port}";
        string fingerprint = e.FingerPrintSHA256;

        switch (HostsConhecidos.Verificar(key, fingerprint))
        {
            case EstadoDaChaveDoHost.Conhecida:
                e.CanTrust = true;
                break;

            case EstadoDaChaveDoHost.Nova:
            {
                string aviso = $"Este equipamento ainda não possui uma chave SSH confiável registrada.\n\nHost: {key}\nTipo: {e.HostKeyName}\nFingerprint SHA-256: {fingerprint}\n\nConfirme o fingerprint por um canal independente (console, inventário seguro ou administrador) antes de confiar. Deseja registrar esta chave?";
                bool autorizado = confirmNewHostKey?.Invoke(aviso) == true;
                if (autorizado)
                {
                    HostsConhecidos.Salvar(key, fingerprint);
                    Aviso?.Invoke("Chave SSH confirmada pelo usuário e registrada localmente.");
                    e.CanTrust = true;
                }
                else
                {
                    Aviso?.Invoke("Conexão SSH recusada: chave desconhecida não foi aprovada.");
                    e.CanTrust = false;
                }
                break;
            }

            default:
                Aviso?.Invoke($"ATENÇÃO: a chave SSH de {key} mudou desde o último acesso. Conexão recusada. "
                               + "Se o equipamento foi substituído ou reinstalado, remova a linha dele em %APPDATA%\\Netgatewaysaver\\known_hosts.txt.");
                e.CanTrust = false;
                break;
        }
    }

    public void Enviar(string text)
    {
        if (_shell is null) return;
        _shell.Write(text);
        _shell.Flush();
    }

    public void Dispose()
    {
        try { _shell?.Dispose(); } catch {                  }
        try { _client?.Dispose(); } catch {                  }
    }
}

public sealed class SessaoTelnet(string host, int port) : ISessaoDeTerminal
{
    private const byte Iac = 255, Dont = 254, Do = 253, Wont = 252, Will = 251, Sb = 250, Se = 240;

    private enum EstadoTelnet { Dados, Comando, Opcao, Subnegociacao, SubnegociacaoComando }

    private readonly object _sendGate = new();
    private readonly HashSet<(byte Verb, byte Option)> _answered = [];

    private TcpClient? _client;
    private NetworkStream? _stream;

    public event Action<byte[]>? DadosRecebidos;
    public event Action<string>? Aviso;
    public event Action<string>? Encerrada;

    public string Descricao => $"telnet://{host}:{port}";
    public string TextoEnter => "\r\n";
    public string TextoBackspace => "\b";

    public async Task ConectarAsync(CancellationToken ct)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(host, port, ct);
        }
        catch
        {
            client.Dispose();
            throw;
        }

        _client = client;
        _stream = client.GetStream();
        Aviso?.Invoke("Telnet não é criptografado: usuário e senha trafegam em texto puro. Prefira SSH quando o equipamento oferecer.");
        _ = Task.Run(ExecutarLeituraAsync);
    }

    private async Task ExecutarLeituraAsync()
    {
        var buffer = new byte[4096];
        var data = new List<byte>(4096);
        var state = EstadoTelnet.Dados;
        byte verb = 0;

        try
        {
            while (_stream is { } stream)
            {
                int read = await stream.ReadAsync(buffer);
                if (read == 0) break;

                data.Clear();
                for (int i = 0; i < read; i++)
                {
                    byte b = buffer[i];
                    switch (state)
                    {
                        case EstadoTelnet.Dados:
                            if (b == Iac) state = EstadoTelnet.Comando;
                            else data.Add(b);
                            break;

                        case EstadoTelnet.Comando:
                            if (b == Iac) { data.Add(Iac); state = EstadoTelnet.Dados; }
                            else if (b is Will or Wont or Do or Dont) { verb = b; state = EstadoTelnet.Opcao; }
                            else if (b == Sb) state = EstadoTelnet.Subnegociacao;
                            else state = EstadoTelnet.Dados;
                            break;

                        case EstadoTelnet.Opcao:
                            ResponderNegociacao(verb, b);
                            state = EstadoTelnet.Dados;
                            break;

                        case EstadoTelnet.Subnegociacao:
                            if (b == Iac) state = EstadoTelnet.SubnegociacaoComando;
                            break;

                        case EstadoTelnet.SubnegociacaoComando:
                            state = b == Se ? EstadoTelnet.Dados : EstadoTelnet.Subnegociacao;
                            break;
                    }
                }

                if (data.Count > 0) DadosRecebidos?.Invoke(data.ToArray());
            }
        }
        catch
        {

        }

        Encerrada?.Invoke("Conexão Telnet encerrada.");
    }

    private void ResponderNegociacao(byte verb, byte option)
    {
        if (!_answered.Add((verb, option))) return;

        byte? reply = verb switch
        {
            Will => (option is 1 or 3) ? Do : Dont,
            Do => option == 3 ? Will : Wont,
            _ => null
        };

        if (reply is { } r) EnviarDadosBrutos([Iac, r, option]);
    }

    private void EnviarDadosBrutos(ReadOnlySpan<byte> bytes)
    {
        lock (_sendGate)
        {
            try { _stream?.Write(bytes); }
            catch {                                      }
        }
    }

    public void Enviar(string text)
    {
        var raw = Encoding.UTF8.GetBytes(text);
        var escaped = new List<byte>(raw.Length + 2);
        foreach (byte b in raw)
        {
            escaped.Add(b);
            if (b == Iac) escaped.Add(Iac);
        }
        EnviarDadosBrutos(escaped.ToArray());
    }

    public void Dispose()
    {
        try { _stream?.Dispose(); } catch {                  }
        try { _client?.Dispose(); } catch {                  }
        _stream = null;
    }
}

public sealed class SessaoSerial(string portName, int baudRate) : ISessaoDeTerminal
{
    private SerialPort? _port;

    public event Action<byte[]>? DadosRecebidos;
    public event Action<string>? Aviso;
    public event Action<string>? Encerrada;

    public string Descricao => $"console {portName}, {baudRate} bps, 8N1";
    public string TextoEnter => "\r";
    public string TextoBackspace => "\b";

    public async Task ConectarAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(portName))
            throw new InvalidOperationException("Selecione uma porta COM.");

        var port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
        {
            Handshake = Handshake.None,
            DtrEnable = true,
            RtsEnable = true,
            ReadTimeout = 500,
            WriteTimeout = 1000
        };

        port.DataReceived += AoReceberDados;
        port.ErrorReceived += (_, e) => Aviso?.Invoke($"Erro na porta serial: {e.EventType}");
        _port = port;

        try
        {
            await Task.Run(() => port.Open(), ct);
        }
        catch
        {
            _port = null;
            port.Dispose();
            throw;
        }

        Aviso?.Invoke("Console aberto. Pressione Enter para acordar o equipamento.");
    }

    private void AoReceberDados(object sender, SerialDataReceivedEventArgs e)
    {
        try
        {
            var port = _port;
            if (port is null || !port.IsOpen) return;

            int available = port.BytesToRead;
            if (available <= 0) return;

            var buffer = new byte[available];
            int read = port.Read(buffer, 0, available);
            DadosRecebidos?.Invoke(read == available ? buffer : buffer[..read]);
        }
        catch
        {

        }
    }

    public void Enviar(string text)
    {
        var port = _port;
        if (port is null) return;

        try
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            port.Write(bytes, 0, bytes.Length);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Encerrada?.Invoke($"Porta {portName} indisponível (cabo console removido?).");
        }
    }

    public void Dispose()
    {
        var port = _port;
        _port = null;
        if (port is null) return;

        _ = Task.Run(() =>
        {
            try
            {
                port.DataReceived -= AoReceberDados;
                port.Close();
                port.Dispose();
            }
            catch
            {

            }
        });
    }
}
