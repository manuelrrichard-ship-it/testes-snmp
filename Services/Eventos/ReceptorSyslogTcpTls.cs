using System.Buffers;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Globalization;
using System.Threading.Channels;
using System.Collections.Concurrent;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public enum ModoDeEnquadramentoSyslogTcp { ContagemDeOctetos, DelimitadorLf }

public sealed record ConfiguracaoReceptorSyslogTcpTls(IPAddress Endereco, int Porta,
    int CapacidadeFila = 1024, int TamanhoMaximoMensagem = InterpretadorSyslog.TamanhoMaximoMensagem,
    bool ExigirTls = true, TimeSpan? TempoMaximoDeInatividade = null, int MaximoDeConexoesPorOrigem = 8,
    bool ExigirCertificadoCliente = false,
    ModoDeEnquadramentoSyslogTcp ModoDeEnquadramento = ModoDeEnquadramentoSyslogTcp.ContagemDeOctetos)
{
    public void Validar()
    {
        ArgumentNullException.ThrowIfNull(Endereco);
        if (Porta is < 1 or > 65535 || CapacidadeFila is < 16 or > 4096
            || TamanhoMaximoMensagem is < 256 or > 65_536
            || (TempoMaximoDeInatividade ?? TimeSpan.FromSeconds(30)) < TimeSpan.FromSeconds(2)
            || (TempoMaximoDeInatividade ?? TimeSpan.FromSeconds(30)) > TimeSpan.FromMinutes(10)
            || MaximoDeConexoesPorOrigem is < 1 or > 128
            || ExigirCertificadoCliente && !ExigirTls || !Enum.IsDefined(ModoDeEnquadramento))
            throw new ArgumentOutOfRangeException(nameof(Porta));
    }
}

public sealed class ReceptorSyslogTcpTls(ConfiguracaoReceptorSyslogTcpTls configuracao,
    X509Certificate2? certificadoServidor = null,
    Func<X509Certificate2?, X509Chain?, SslPolicyErrors, bool>? validarCertificadoCliente = null)
{
    private long recebidas, invalidas, descartadas, falhas;
    private readonly ConcurrentDictionary<IPAddress, int> conexoesPorOrigem = new();
    public long MensagensRecebidas => Interlocked.Read(ref recebidas);
    public long MensagensInvalidas => Interlocked.Read(ref invalidas);
    public long MensagensDescartadas => Interlocked.Read(ref descartadas);
    public long FalhasProcessamento => Interlocked.Read(ref falhas);

    public async Task ExecutarAsync(IReadOnlySet<IPAddress> origensPermitidas,
        Func<EventoSyslog, CancellationToken, ValueTask> processar, CancellationToken ct = default)
    {
        configuracao.Validar();
        ArgumentNullException.ThrowIfNull(origensPermitidas);
        ArgumentNullException.ThrowIfNull(processar);
        if (origensPermitidas.Count is < 1 or > 1024)
            throw new ArgumentException("É obrigatória uma allowlist explícita de IPs.", nameof(origensPermitidas));
        foreach (var origem in origensPermitidas)
        {
            if (origem is null) throw new ArgumentException("Origem Syslog inválida.", nameof(origensPermitidas));
            var normalizada = origem.IsIPv4MappedToIPv6 ? origem.MapToIPv4() : origem;
            byte[] bytes = normalizada.GetAddressBytes();
            bool naoUnicast = normalizada.AddressFamily == AddressFamily.InterNetwork
                ? bytes[0] >= 224
                : normalizada.AddressFamily == AddressFamily.InterNetworkV6 && bytes[0] == 0xFF;
            if (normalizada.Equals(IPAddress.Any) || normalizada.Equals(IPAddress.IPv6Any) || naoUnicast)
                throw new ArgumentException("A allowlist Syslog deve conter apenas endereços unicast específicos.", nameof(origensPermitidas));
        }
        if (configuracao.ExigirTls && certificadoServidor is null)
            throw new InvalidOperationException("Certificado TLS do servidor é obrigatório.");

        var fila = Channel.CreateBounded<EventoSyslog>(new BoundedChannelOptions(configuracao.CapacidadeFila)
        { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
        var listener = new TcpListener(configuracao.Endereco, configuracao.Porta);
        listener.Start(128);
        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var consumidor = ConsumirAsync(fila.Reader, processar, cancelamento.Token);
        var clientes = new List<Task>();
        try
        {
            while (!cancelamento.IsCancellationRequested)
            {
                TcpClient cliente;
                try { cliente = await listener.AcceptTcpClientAsync(cancelamento.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (cancelamento.IsCancellationRequested) { break; }
                IPAddress ip = ((IPEndPoint)cliente.Client.RemoteEndPoint!).Address;
                if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
                if (!origensPermitidas.Contains(ip)) { cliente.Dispose(); Interlocked.Increment(ref descartadas); continue; }
                int conexoes = conexoesPorOrigem.AddOrUpdate(ip, 1, static (_, atual) => atual + 1);
                if (conexoes > configuracao.MaximoDeConexoesPorOrigem)
                {
                    conexoesPorOrigem.AddOrUpdate(ip, 0, static (_, atual) => Math.Max(0, atual - 1));
                    cliente.Dispose(); Interlocked.Increment(ref descartadas); continue;
                }
                clientes.RemoveAll(t => t.IsCompleted);
                if (clientes.Count >= configuracao.CapacidadeFila)
                {
                    conexoesPorOrigem.AddOrUpdate(ip, 0, static (_, atual) => Math.Max(0, atual - 1));
                    cliente.Dispose(); Interlocked.Increment(ref descartadas); continue;
                }
                clientes.Add(AtenderClienteAsync(cliente, ip, fila.Writer, cancelamento.Token));
            }
        }
        finally
        {
            listener.Stop();
            cancelamento.Cancel();
            fila.Writer.TryComplete();
            try { await Task.WhenAll(clientes).ConfigureAwait(false); } catch (OperationCanceledException) { }
            try { await consumidor.ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
    }

    private async Task AtenderClienteAsync(TcpClient cliente, IPAddress origem,
        ChannelWriter<EventoSyslog> fila, CancellationToken ct)
    {
        using (cliente)
        {
            Stream fluxo = cliente.GetStream();
            try
            {
                if (configuracao.ExigirTls)
                {
                    using var tls = new SslStream(fluxo, false);
                    await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                    {
                        ServerCertificate = certificadoServidor,
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                        ClientCertificateRequired = configuracao.ExigirCertificadoCliente,
                        CertificateRevocationCheckMode = X509RevocationMode.Online,
                        RemoteCertificateValidationCallback = configuracao.ExigirCertificadoCliente ? ValidarCertificadoCliente : null
                    }, ct).ConfigureAwait(false);
                    if (configuracao.ExigirCertificadoCliente && tls.RemoteCertificate is null)
                        throw new AuthenticationException("Certificado de cliente é obrigatório para este receptor Syslog.");
                    await ConsumirFluxoAsync(tls, origem, fila, ct).ConfigureAwait(false);
                }
                else await ConsumirFluxoAsync(fluxo, origem, fila, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (IOException) { Interlocked.Increment(ref invalidas); }
            catch (AuthenticationException) { Interlocked.Increment(ref invalidas); }
            catch (InvalidDataException) { Interlocked.Increment(ref invalidas); }
            catch (SocketException) { Interlocked.Increment(ref invalidas); }
            catch (System.Security.Cryptography.CryptographicException) { Interlocked.Increment(ref invalidas); }
            catch (InvalidOperationException) { Interlocked.Increment(ref invalidas); }
            finally
            {
                conexoesPorOrigem.AddOrUpdate(origem, 0, static (_, atual) => Math.Max(0, atual - 1));
            }
        }
    }

    private bool ValidarCertificadoCliente(object? remetente, X509Certificate? certificado,
        X509Chain? cadeia, SslPolicyErrors erros)
    {
        if (certificado is null) return false;
        if (certificado is X509Certificate2 certificado2)
            return validarCertificadoCliente?.Invoke(certificado2, cadeia, erros) ?? erros == SslPolicyErrors.None;
        using var convertido = new X509Certificate2(certificado);
        return validarCertificadoCliente?.Invoke(convertido, cadeia, erros) ?? erros == SslPolicyErrors.None;
    }

    private async Task ConsumirFluxoAsync(Stream fluxo, IPAddress origem,
        ChannelWriter<EventoSyslog> fila, CancellationToken ct)
    {
        using var fluxoBufferizado = new BufferedStream(fluxo, 8192);
        while (!ct.IsCancellationRequested)
        {
            using var inatividade = CancellationTokenSource.CreateLinkedTokenSource(ct);
            inatividade.CancelAfter(configuracao.TempoMaximoDeInatividade ?? TimeSpan.FromSeconds(30));
            byte[]? quadro;
            try
            {
                quadro = configuracao.ModoDeEnquadramento == ModoDeEnquadramentoSyslogTcp.ContagemDeOctetos
                    ? await LerQuadroRfc6587Async(fluxoBufferizado, configuracao.TamanhoMaximoMensagem, inatividade.Token).ConfigureAwait(false)
                    : await LerQuadroDelimitadoLfAsync(fluxoBufferizado, configuracao.TamanhoMaximoMensagem, inatividade.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            { Interlocked.Increment(ref invalidas); break; }
            if (quadro is null) break;
            try
            {
                var evento = InterpretadorSyslog.Interpretar(quadro, origem.ToString(), DateTimeOffset.UtcNow);
                Interlocked.Increment(ref recebidas);
                if (!fila.TryWrite(evento)) Interlocked.Increment(ref descartadas);
            }
            catch (FormatException) { Interlocked.Increment(ref invalidas); }
            catch (ArgumentException) { Interlocked.Increment(ref invalidas); }
        }
    }

    private static async Task<byte[]?> LerQuadroDelimitadoLfAsync(Stream fluxo, int limite, CancellationToken ct)
    {
        using var quadro = new MemoryStream(Math.Min(limite, 4096));
        byte[] buffer = new byte[1];
        while (true)
        {
            int lido = await fluxo.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (lido == 0)
            {
                if (quadro.Length == 0) return null;
                throw new InvalidDataException("Quadro Syslog delimitado por LF foi encerrado antes do delimitador.");
            }
            if (buffer[0] == 0x0A)
            {
                if (quadro.Length > 0 && quadro.GetBuffer()[checked((int)quadro.Length - 1)] == 0x0D)
                    quadro.SetLength(quadro.Length - 1);
                if (quadro.Length == 0) throw new InvalidDataException("Quadro Syslog delimitado vazio.");
                return quadro.ToArray();
            }
            if (quadro.Length >= limite) throw new InvalidDataException("Quadro Syslog delimitado excede o tamanho máximo.");
            quadro.WriteByte(buffer[0]);
        }
    }

    private static async Task<byte[]?> LerQuadroRfc6587Async(Stream fluxo, int limite, CancellationToken ct)
    {
        var prefixo = new List<byte>(8);
        byte[] bufferPrefixo = new byte[1];
        int atual;
        while (true)
        {
            atual = await LerByteAsync(fluxo, bufferPrefixo, ct).ConfigureAwait(false);
            if (atual < 0) return prefixo.Count == 0 ? null : throw new InvalidDataException("Prefixo RFC 6587 truncado.");
            if (atual == ' ') break;
            if (atual is < '0' or > '9' || prefixo.Count >= 8) throw new InvalidDataException("Contagem RFC 6587 inválida.");
            prefixo.Add((byte)atual);
        }
        if (!int.TryParse(Encoding.ASCII.GetString(prefixo.ToArray()), NumberStyles.None, CultureInfo.InvariantCulture, out int tamanho)
            || tamanho is < 1 || tamanho > limite) throw new InvalidDataException("Tamanho RFC 6587 fora do limite.");
        byte[] quadro = ArrayPool<byte>.Shared.Rent(tamanho);
        try
        {
            int lidos = 0;
            while (lidos < tamanho)
            {
                int n = await fluxo.ReadAsync(quadro.AsMemory(lidos, tamanho - lidos), ct).ConfigureAwait(false);
                if (n == 0) throw new InvalidDataException("Quadro RFC 6587 truncado.");
                lidos += n;
            }
            return quadro.AsSpan(0, tamanho).ToArray();
        }
        finally { ArrayPool<byte>.Shared.Return(quadro, true); }
    }

    private static async ValueTask<int> LerByteAsync(Stream fluxo, byte[] buffer, CancellationToken ct)
    {
        int lido = await fluxo.ReadAsync(buffer, ct).ConfigureAwait(false);
        return lido == 0 ? -1 : buffer[0];
    }

    private async Task ConsumirAsync(ChannelReader<EventoSyslog> leitor,
        Func<EventoSyslog, CancellationToken, ValueTask> processar, CancellationToken ct)
    {
        await foreach (var evento in leitor.ReadAllAsync(ct).ConfigureAwait(false))
        {
            try { await processar(evento, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
            { Interlocked.Increment(ref falhas); }
        }
    }
}
