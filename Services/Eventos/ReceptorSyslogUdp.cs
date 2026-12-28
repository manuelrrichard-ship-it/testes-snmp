using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed class ReceptorSyslogUdp
{
    private readonly int _capacidadeDaFila;
    private long _datagramasRecebidos;
    private long _eventosInvalidos;
    private long _eventosDescartados;
    private long _falhasDeProcessamento;
    private long _origensBloqueadas;

    public ReceptorSyslogUdp(int capacidadeDaFila = 2048)
    {
        if (capacidadeDaFila is < 16 or > 100_000) throw new ArgumentOutOfRangeException(nameof(capacidadeDaFila));
        _capacidadeDaFila = capacidadeDaFila;
    }

    public long DatagramasRecebidos => Interlocked.Read(ref _datagramasRecebidos);
    public long EventosInvalidos => Interlocked.Read(ref _eventosInvalidos);
    public long EventosDescartados => Interlocked.Read(ref _eventosDescartados);
    public long FalhasDeProcessamento => Interlocked.Read(ref _falhasDeProcessamento);
    public long OrigensBloqueadas => Interlocked.Read(ref _origensBloqueadas);

    public async Task ExecutarAsync(IPAddress enderecoDeEscuta, int porta,
        IReadOnlySet<IPAddress> origensPermitidas,
        Func<EventoSyslog, CancellationToken, ValueTask> processar,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enderecoDeEscuta);
        ArgumentNullException.ThrowIfNull(origensPermitidas);
        ArgumentNullException.ThrowIfNull(processar);
        if (porta is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(porta));
        if (origensPermitidas.Count is < 1 or > 1024 || origensPermitidas.Contains(IPAddress.Any)
            || origensPermitidas.Contains(IPAddress.IPv6Any))
            throw new ArgumentException("Informe uma allowlist explícita de 1 a 1024 endereços IP específicos.", nameof(origensPermitidas));

        var canal = Channel.CreateBounded<EventoSyslog>(new BoundedChannelOptions(_capacidadeDaFila)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait
        });
        using var socket = new Socket(enderecoDeEscuta.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        socket.ReceiveBufferSize = 1_048_576;
        socket.Bind(new IPEndPoint(enderecoDeEscuta, porta));
        Task consumidor = ConsumirAsync(canal.Reader, processar, cancellationToken);
        byte[] buffer = new byte[InterpretadorSyslog.TamanhoMaximoMensagem + 1];
        EndPoint remotoInicial = enderecoDeEscuta.AddressFamily == AddressFamily.InterNetworkV6
            ? new IPEndPoint(IPAddress.IPv6Any, 0) : new IPEndPoint(IPAddress.Any, 0);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                EndPoint remoto = remotoInicial;
                SocketReceiveFromResult recebido = await socket.ReceiveFromAsync(buffer.AsMemory(),
                    SocketFlags.None, remoto, cancellationToken).ConfigureAwait(false);
                Interlocked.Increment(ref _datagramasRecebidos);
                if (recebido.ReceivedBytes is <= 0 or > InterpretadorSyslog.TamanhoMaximoMensagem)
                {
                    Interlocked.Increment(ref _eventosInvalidos);
                    continue;
                }
                try
                {
                    IPAddress enderecoOrigem = ((IPEndPoint)recebido.RemoteEndPoint).Address;
                    if (enderecoOrigem.IsIPv4MappedToIPv6) enderecoOrigem = enderecoOrigem.MapToIPv4();
                    if (!origensPermitidas.Contains(enderecoOrigem))
                    {
                        Interlocked.Increment(ref _origensBloqueadas);
                        continue;
                    }
                    string origem = enderecoOrigem.ToString();
                    var evento = InterpretadorSyslog.Interpretar(buffer.AsSpan(0, recebido.ReceivedBytes),
                        origem, DateTimeOffset.UtcNow);
                    if (!canal.Writer.TryWrite(evento)) Interlocked.Increment(ref _eventosDescartados);
                }
                catch (FormatException) { Interlocked.Increment(ref _eventosInvalidos); }
                catch (ArgumentException) { Interlocked.Increment(ref _eventosInvalidos); }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally
        {
            canal.Writer.TryComplete();
            try { await consumidor.ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        }
    }

    private async Task ConsumirAsync(ChannelReader<EventoSyslog> leitor,
        Func<EventoSyslog, CancellationToken, ValueTask> processar, CancellationToken ct)
    {
        await foreach (var evento in leitor.ReadAllAsync(ct).ConfigureAwait(false))
        {
            try { await processar(evento, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { Interlocked.Increment(ref _falhasDeProcessamento); }
        }
    }
}
