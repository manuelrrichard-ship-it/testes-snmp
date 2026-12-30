using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

public sealed class ColetorDeSensores(CadastroNoc cadastro, Func<IReadOnlyList<DispositivoInventariado>> inventario)
    : IColetorDeAmostrasDeSensor, IDisposable
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid,(long Instante,ulong Contador)> contadores=new();
    private readonly AgrupadorSnmp snmp = new();
    private readonly HttpClient http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        MaxConnectionsPerServer = 4,
        MaxResponseHeadersLength = 32,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    });
    public async Task<AmostraDeSensor?> ColetarAsync(ConfiguracaoDeSensor configuracao, CancellationToken cancellationToken = default)
    {
        var s = cadastro.Atual.Sondas.SingleOrDefault(s => s.Id == configuracao.Id);
        if (s == null) return null;
        var d = inventario().SingleOrDefault(x => x.Id == s.Alvo) ?? throw new InvalidDataException("Ativo removido do inventário.");
        string host = d.Address.Trim();
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown || host.Any(char.IsWhiteSpace)) throw new InvalidDataException("Endereço inválido.");
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        prazo.CancelAfter(TimeSpan.FromSeconds(8));
        var ct = prazo.Token;
        long inicio = Stopwatch.GetTimestamp();
        double? valor = null;
        string origem = s.Tipo;
        switch (s.Tipo)
        {
            case "icmp.ping":
                using (var ping = new Ping())
                {
                    PingReply resposta;
                    try { resposta = await ping.SendPingAsync(host, TimeSpan.FromSeconds(3), cancellationToken: ct); }
                    catch (PlatformNotSupportedException) { throw new InvalidDataException("ICMP indisponível. Verifique o utilitário ping e as permissões do sistema."); }
                    if (resposta.Status != IPStatus.Success) throw new InvalidDataException("ICMP sem resposta válida.");
                    valor = resposta.RoundtripTime;
                }
                break;
            case "tcp.port":
                using (var tcp = new TcpClient()) await tcp.ConnectAsync(host, s.Porta!.Value, ct);
                break;
            case "dns.query":
                if (IPAddress.TryParse(host, out _)) throw new InvalidDataException("O sensor DNS requer um nome de host.");
                if ((await Dns.GetHostAddressesAsync(host, ct)).Length == 0) throw new InvalidDataException("Nome sem registros.");
                break;
            case "http.response":
            case "https.response":
                string esquema = s.Tipo.Split('.')[0];
                using (var req = new HttpRequestMessage(HttpMethod.Head, new UriBuilder(esquema, host, s.Porta ?? -1).Uri))
                using (var resposta = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    origem = $"HTTP {(int)resposta.StatusCode}";
                    if ((int)resposta.StatusCode is < 200 or >= 400) throw new InvalidDataException(origem);
                }
                break;
            default:
                if (!d.SnmpEnabled) throw new InvalidDataException("SNMP desativado.");
                IPAddress ip = IPAddress.TryParse(host, out var literal) ? literal :
                    (await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, ct)).First();
                var item = await snmp.ConsultarAsync(new IPEndPoint(ip,d.SnmpPort),d,s.Oid,ct);
                if (s.Tipo is "snmp.interface.rx" or "snmp.interface.tx")
                {
                    if (item is not { Kind:TipoSnmp.Counter64 } contador) throw new InvalidDataException("Contador de 64 bits indisponível.");
                    long fim=Stopwatch.GetTimestamp();
                    bool existe=contadores.TryGetValue(s.Id,out var anterior);
                    contadores[s.Id]=(fim,contador.Unsigned);
                    if (!existe || contador.Unsigned<anterior.Contador) throw new InvalidDataException("Aguardando novo intervalo do contador.");
                    double segundos=Stopwatch.GetElapsedTime(anterior.Instante,fim).TotalSeconds;
                    if (segundos<=0 || segundos>Math.Max(30,configuracao.Intervalo.TotalSeconds*3)) throw new InvalidDataException("Intervalo de contagem inválido.");
                    valor=(contador.Unsigned-anterior.Contador)*8d/segundos*s.Fator;
                }
                else valor = Normalizar(item, s);
                origem = "SNMP " + s.Oid;
                break;
        }
        return new(s.Id, s.Alvo.ToString(), s.Tipo, valor ?? Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,
            CatalogoDeSensores.Obter(s.Tipo)!.Unidade, DateTimeOffset.UtcNow, origem);
    }
    internal static double Normalizar(ValorSnmp? v, Sonda s)
    {
        double bruto = v?.Kind switch
        {
            TipoSnmp.Integer => v.Signed,
            TipoSnmp.Counter32 or TipoSnmp.Counter64 or TipoSnmp.TimeTicks or TipoSnmp.Gauge => v.Unsigned,
            _ => throw new InvalidDataException("OID ausente ou sem valor numérico.")
        };
        double valor = bruto * s.Fator;
        if (bruto == s.Ignorar || !double.IsFinite(valor) ||
            CatalogoDeSensores.Obter(s.Tipo)?.Unidade == UnidadeDeMedida.Percentual && valor is < 0 or > 100 ||
            s.Tipo == "optical.ber" && valor is < 0 or > 1)
            throw new InvalidDataException("Leitura fora do domínio ou marcada como inválida.");
        return valor;
    }
    public void Dispose(){snmp.Dispose();http.Dispose();}
}
