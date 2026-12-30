using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Threading.Channels;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed class ReceptorDeNotificacoesSnmpUdp(
    ConfiguracaoDoReceptorSnmpUdp configuracao,
    IInterpretadorDatagramaSnmp interpretador,
    IProcessadorDeNotificacoesSnmp processador)
{
    private long datagramasRecebidos;
    private long datagramasRejeitados;
    private long notificacoesProcessadas;
    private long confirmacoesEnviadas;
    private long falhasDeConfirmacao;
    private long falhasDeProcessamento;
    private long falhasDeInterpretacao;
    private long pacotesLimitadosPorTaxa;

    public long DatagramasRecebidos => Interlocked.Read(ref datagramasRecebidos);
    public long DatagramasRejeitados => Interlocked.Read(ref datagramasRejeitados);
    public long NotificacoesProcessadas => Interlocked.Read(ref notificacoesProcessadas);
    public long ConfirmacoesEnviadas => Interlocked.Read(ref confirmacoesEnviadas);
    public long FalhasDeConfirmacao => Interlocked.Read(ref falhasDeConfirmacao);
    public long FalhasDeProcessamento => Interlocked.Read(ref falhasDeProcessamento);
    public long FalhasDeInterpretacao => Interlocked.Read(ref falhasDeInterpretacao);
    public long PacotesLimitadosPorTaxa => Interlocked.Read(ref pacotesLimitadosPorTaxa);

    public async Task ExecutarAsync(CancellationToken cancellationToken = default)
    {
        configuracao.Validar();
        ArgumentNullException.ThrowIfNull(interpretador);
        ArgumentNullException.ThrowIfNull(processador);

        var fila = Channel.CreateBounded<UdpReceiveResult>(new BoundedChannelOptions(configuracao.CapacidadeDaFila)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true,
            AllowSynchronousContinuations = false
        });

        using var cancelamentoInterno = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var cliente = new UdpClient(configuracao.EnderecoDeEscuta);
        var limitador = new LimitadorDeTaxaPorOrigem(configuracao);
        Task recebimento = ReceberAsync(cliente, fila.Writer, limitador, cancelamentoInterno.Token);
        Task processamento = ProcessarAsync(cliente, fila.Reader, cancelamentoInterno.Token);
        Task primeiraConclusao = await Task.WhenAny(recebimento, processamento).ConfigureAwait(false);
        if (primeiraConclusao.IsFaulted || primeiraConclusao.IsCanceled)
            await cancelamentoInterno.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(recebimento, processamento).ConfigureAwait(false);
    }

    private async Task ReceberAsync(UdpClient cliente, ChannelWriter<UdpReceiveResult> escritor,
        LimitadorDeTaxaPorOrigem limitador, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                UdpReceiveResult recebido;
                try
                {
                    recebido = await cliente.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                Interlocked.Increment(ref datagramasRecebidos);
                if (recebido.Buffer.Length == 0
                    || recebido.Buffer.Length > configuracao.TamanhoMaximoDoDatagrama
                    || !OrigemPermitida(recebido.RemoteEndPoint.Address))
                {
                    Interlocked.Increment(ref datagramasRejeitados);
                    continue;
                }
                if (!limitador.TentarConsumir(recebido.RemoteEndPoint.Address))
                {
                    Interlocked.Increment(ref datagramasRejeitados);
                    Interlocked.Increment(ref pacotesLimitadosPorTaxa);
                    continue;
                }

                if (!escritor.TryWrite(recebido))
                    Interlocked.Increment(ref datagramasRejeitados);
            }
        }
        finally
        {
            escritor.TryComplete();
        }
    }

    private async Task ProcessarAsync(UdpClient cliente, ChannelReader<UdpReceiveResult> leitor, CancellationToken cancellationToken)
    {
        await foreach (var recebido in leitor.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            NotificacaoSnmp? notificacao;
            try
            {
                notificacao = await interpretador.InterpretarAsync(
                    recebido.Buffer, recebido.RemoteEndPoint, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                interpretador.DescartarConfirmacao(recebido.Buffer);
                break;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
            {
                interpretador.DescartarConfirmacao(recebido.Buffer);
                Interlocked.Increment(ref datagramasRejeitados);
                Interlocked.Increment(ref falhasDeInterpretacao);
                System.Diagnostics.Trace.TraceWarning("Datagrama SNMP rejeitado durante interpretação: {0}", ex.GetType().Name);
                continue;
            }

            string enderecoRecebido = recebido.RemoteEndPoint.Address.IsIPv4MappedToIPv6
                ? recebido.RemoteEndPoint.Address.MapToIPv4().ToString()
                : recebido.RemoteEndPoint.Address.ToString();
            if (notificacao is null
                || !string.Equals(notificacao.EnderecoDeOrigem, enderecoRecebido, StringComparison.Ordinal))
            {
                interpretador.DescartarConfirmacao(recebido.Buffer);
                Interlocked.Increment(ref datagramasRejeitados);
                continue;
            }

            try
            {
                await processador.ProcessarAsync(notificacao, cancellationToken).ConfigureAwait(false);
                Interlocked.Increment(ref notificacoesProcessadas);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                interpretador.DescartarConfirmacao(recebido.Buffer);
                break;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
            {
                interpretador.DescartarConfirmacao(recebido.Buffer);
                Interlocked.Increment(ref falhasDeProcessamento);
                System.Diagnostics.Trace.TraceError("Falha ao processar notificação SNMP; ACK omitido: {0}", ex.GetType().Name);
                continue;
            }

            byte[]? confirmacao;
            try { confirmacao = interpretador.CriarConfirmacao(recebido.Buffer); }
            catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
            {
                Interlocked.Increment(ref falhasDeConfirmacao);
                System.Diagnostics.Trace.TraceError("Falha ao construir confirmação SNMP: {0}", ex.GetType().Name);
                continue;
            }
            if (confirmacao is null) continue;
            try
            {
                await cliente.SendAsync(confirmacao, recebido.RemoteEndPoint, cancellationToken).ConfigureAwait(false);
                Interlocked.Increment(ref confirmacoesEnviadas);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
            {
                Interlocked.Increment(ref falhasDeConfirmacao);
                System.Diagnostics.Trace.TraceWarning("Falha no envio da confirmação SNMP: {0}", ex.GetType().Name);
            }
        }
    }

    private bool OrigemPermitida(IPAddress origem)
    {
        var permitidas = configuracao.OrigensPermitidas!;
        var normalizada = origem.IsIPv4MappedToIPv6 ? origem.MapToIPv4() : origem;
        return permitidas.Contains(normalizada) || permitidas.Contains(origem);
    }

    private sealed class LimitadorDeTaxaPorOrigem(ConfiguracaoDoReceptorSnmpUdp configuracao)
    {
        private readonly Dictionary<IPAddress, EstadoDeTaxa> estados = new();
        private readonly Queue<(IPAddress Endereco, long Identificador)> ordem = new();
        private long proximoIdentificador;

        public bool TentarConsumir(IPAddress endereco)
        {
            var chave = endereco.IsIPv4MappedToIPv6 ? endereco.MapToIPv4() : endereco;
            long agora = Stopwatch.GetTimestamp();
            if (!estados.TryGetValue(chave, out var estado))
            {
                while (estados.Count >= configuracao.MaximoDeOrigensMonitoradas && ordem.TryDequeue(out var antigo))
                {
                    if (estados.TryGetValue(antigo.Endereco, out var atual) && atual.Identificador == antigo.Identificador)
                        estados.Remove(antigo.Endereco);
                }
                estado = new EstadoDeTaxa(++proximoIdentificador, configuracao.CapacidadeDeRajadaPorOrigem, agora);
                estados[chave] = estado;
                ordem.Enqueue((chave, estado.Identificador));
            }
            double decorrido = Math.Max(0, (double)(agora - estado.UltimaMarca) / Stopwatch.Frequency);
            estado.Tokens = Math.Min(configuracao.CapacidadeDeRajadaPorOrigem,
                estado.Tokens + decorrido * configuracao.LimiteDePacotesPorSegundoPorOrigem);
            estado.UltimaMarca = agora;
            if (estado.Tokens < 1) return false;
            estado.Tokens -= 1;
            return true;
        }

        private sealed class EstadoDeTaxa(long identificador, double tokens, long ultimaMarca)
        {
            public long Identificador { get; } = identificador;
            public double Tokens { get; set; } = tokens;
            public long UltimaMarca { get; set; } = ultimaMarca;
        }
    }
}
