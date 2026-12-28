using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.Http.Headers;

namespace Netgatewaysaver.Services.Notificacoes;

public sealed class CanalWebhookHttps : ICanalDeNotificacao, IDisposable
{
    private readonly HttpClient cliente;
    private readonly DestinoWebhook destino;
    private readonly bool permitirRedesPrivadas;
    private readonly AssinadorHmacDeWebhook assinador;

    public CanalWebhookHttps(DestinoWebhook destino, AssinadorHmacDeWebhook assinador, TimeSpan? timeout = null, bool permitirRedesPrivadas = false)
    {
        this.destino = destino ?? throw new ArgumentNullException(nameof(destino));
        this.assinador = assinador ?? throw new ArgumentNullException(nameof(assinador));
        destino.Validar();
        this.permitirRedesPrivadas = permitirRedesPrivadas;
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
            ConnectTimeout = TimeSpan.FromSeconds(5),
            MaxConnectionsPerServer = 8,
            ConnectCallback = ConectarDestinoValidadoAsync
        };
        cliente = new HttpClient(handler) { Timeout = timeout ?? TimeSpan.FromSeconds(10) };
    }

    public async Task EnviarAsync(NotificacaoOperacional notificacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notificacao);
        if (notificacao.Id == Guid.Empty || notificacao.CriadaEmUtc.Offset != TimeSpan.Zero
            || string.IsNullOrWhiteSpace(notificacao.Origem) || notificacao.Origem.Length > 256
            || string.IsNullOrWhiteSpace(notificacao.Titulo) || notificacao.Titulo.Length > 256
            || notificacao.Mensagem is null || notificacao.Mensagem.Length > 4096
            || notificacao.Atributos is null || notificacao.Atributos.Count > 64
            || notificacao.Atributos.Any(x => x.Key is null || x.Value is null || x.Key.Length > 128 || x.Value.Length > 1024))
            throw new ArgumentException("Notificação inválida.", nameof(notificacao));
        if (!destino.Ativo || !destino.Severidades.Contains(notificacao.Severidade))
            throw new InvalidOperationException("Destino webhook inativo ou sem rota para a severidade recebida.");
        var assinatura = assinador.Assinar(notificacao);
        using var conteudo = new ByteArrayContent(assinatura.Corpo);
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, destino.Endereco) { Content = conteudo };
        requisicao.Headers.Add("X-NGS-Event-Id", assinatura.IdentificadorDoEvento.ToString("D"));
        requisicao.Headers.Add("X-NGS-Timestamp", assinatura.TimestampUnix.ToString(System.Globalization.CultureInfo.InvariantCulture));
        requisicao.Headers.Add("X-NGS-Key-Id", assinatura.IdentificadorDaChave);
        requisicao.Headers.Add("X-NGS-Signature", assinatura.Assinatura);
        using var resposta = await cliente.SendAsync(requisicao, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        resposta.EnsureSuccessStatusCode();
    }

    private async ValueTask<Stream> ConectarDestinoValidadoAsync(SocketsHttpConnectionContext contexto, CancellationToken cancellationToken)
    {
        string host = contexto.DnsEndPoint.Host;
        if (!string.Equals(host, destino.Endereco.IdnHost, StringComparison.OrdinalIgnoreCase))
            throw new HttpRequestException("O host solicitado não corresponde ao destino autorizado.");

        IPAddress[] enderecos = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        if (enderecos.Length == 0 || (!permitirRedesPrivadas && enderecos.Any(NaoPublico)))
            throw new HttpRequestException("O destino webhook resolve para endereço não público ou inválido.");

        Exception? ultimaFalha = null;
        foreach (var endereco in enderecos)
        {
            var socket = new Socket(endereco.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(new IPEndPoint(endereco, contexto.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException)
            {
                socket.Dispose();
                ultimaFalha = ex;
                if (ex is OperationCanceledException) throw;
            }
        }
        throw new HttpRequestException("Não foi possível conectar ao destino webhook autorizado.", ultimaFalha);
    }

    private static bool NaoPublico(IPAddress endereco)
    {
        if (IPAddress.IsLoopback(endereco) || endereco.Equals(IPAddress.Any) || endereco.Equals(IPAddress.IPv6Any)
            || endereco.IsIPv6LinkLocal || endereco.IsIPv6Multicast || endereco.IsIPv6SiteLocal)
            return true;
        if (endereco.AddressFamily == AddressFamily.InterNetworkV6)
        {
            byte[] b = endereco.GetAddressBytes();
            if (endereco.IsIPv4MappedToIPv6) return NaoPublico(endereco.MapToIPv4());
            if ((b[0] & 0xE0) != 0x20) return true;
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8) return true;
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00) return true;
            if (b[0] == 0x20 && b[1] == 0x02) return true;
            if (b[0] == 0x3F && b[1] == 0xFF) return true;
            return false;
        }
        if (endereco.AddressFamily != AddressFamily.InterNetwork) return true;
        byte[] v = endereco.GetAddressBytes();
        return v[0] == 0 || v[0] == 10 || v[0] == 127 || v[0] >= 224
            || (v[0] == 100 && v[1] is >= 64 and <= 127)
            || (v[0] == 169 && v[1] == 254)
            || (v[0] == 172 && v[1] is >= 16 and <= 31)
            || (v[0] == 192 && v[1] == 168)
            || (v[0] == 192 && v[1] == 0 && v[2] == 0)
            || (v[0] == 192 && v[1] == 88 && v[2] == 99)
            || (v[0] == 192 && v[1] == 0 && v[2] == 2)
            || (v[0] == 198 && v[1] is 18 or 19)
            || (v[0] == 198 && v[1] == 51 && v[2] == 100)
            || (v[0] == 203 && v[1] == 0 && v[2] == 113);
    }

    public void Dispose() => cliente.Dispose();
}
