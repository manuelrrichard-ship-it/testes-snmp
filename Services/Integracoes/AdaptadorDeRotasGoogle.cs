using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Integracoes;

public sealed class AdaptadorDeRotasGoogle : IAdaptadorDeMapa
{
    private const string Endpoint = "https://routes.googleapis.com/directions/v2:computeRoutes";
    private const string MascaraDeCampos = "routes.duration,routes.distanceMeters,routes.polyline.encodedPolyline";
    private readonly HttpClient _cliente;
    private readonly Func<CancellationToken, Task<string>> _obterChave;

    public AdaptadorDeRotasGoogle(HttpClient cliente, Func<CancellationToken, Task<string>> obterChave)
    {
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
        _obterChave = obterChave ?? throw new ArgumentNullException(nameof(obterChave));
    }

    public string Provedor => "Google Maps Routes API";

    public async Task<ResultadoDeTrechoGeografico> ConsultarTrechoAsync(
        TrechoGeograficoSolicitado trecho, CancellationToken cancellationToken = default)
    {
        ValidarTrecho(trecho);
        var chave = await _obterChave(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(chave)) throw new InvalidOperationException("Chave do provedor de mapas não configurada.");

        var corpo = JsonSerializer.Serialize(new
        {
            origin = new { location = new { latLng = new { latitude = trecho.LatitudeOrigem, longitude = trecho.LongitudeOrigem } } },
            destination = new { location = new { latLng = new { latitude = trecho.LatitudeDestino, longitude = trecho.LongitudeDestino } } },
            travelMode = "DRIVE",
            routingPreference = "TRAFFIC_UNAWARE"
        });

        using var requisicao = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        requisicao.Headers.Add("X-Goog-Api-Key", chave);
        requisicao.Headers.Add("X-Goog-FieldMask", MascaraDeCampos);
        requisicao.Content = new StringContent(corpo, Encoding.UTF8, "application/json");
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TimeSpan.FromSeconds(15));
        using var resposta = await _cliente.SendAsync(requisicao, HttpCompletionOption.ResponseHeadersRead, limite.Token).ConfigureAwait(false);
        resposta.EnsureSuccessStatusCode();
        if (resposta.Content.Headers.ContentLength is long tamanho && tamanho > 1_048_576)
            throw new InvalidDataException("Resposta do provedor de mapas excedeu 1 MiB.");
        await using var fluxo = await resposta.Content.ReadAsStreamAsync(limite.Token).ConfigureAwait(false);
        using var memoria = new MemoryStream();
        var buffer = new byte[8192];
        int lidos;
        while ((lidos = await fluxo.ReadAsync(buffer, limite.Token).ConfigureAwait(false)) > 0)
        {
            if (memoria.Length + lidos > 1_048_576) throw new InvalidDataException("Resposta do provedor de mapas excedeu 1 MiB.");
            memoria.Write(buffer, 0, lidos);
        }
        using var json = JsonDocument.Parse(memoria.ToArray());
        var rota = json.RootElement.GetProperty("routes").EnumerateArray().FirstOrDefault();
        if (rota.ValueKind != JsonValueKind.Object) throw new InvalidDataException("O provedor não retornou uma rota.");
        var distancia = rota.GetProperty("distanceMeters").GetDouble();
        var duracaoTexto = rota.GetProperty("duration").GetString() ?? "0s";
        var duracaoSegundos = double.Parse(duracaoTexto.TrimEnd('s'), CultureInfo.InvariantCulture);
        var polilinha = rota.GetProperty("polyline").GetProperty("encodedPolyline").GetString() ?? string.Empty;
        var coordenadas = DecodificarPolilinha(polilinha);
        return new ResultadoDeTrechoGeografico(Provedor, coordenadas, distancia,
            TimeSpan.FromSeconds(Math.Max(0, duracaoSegundos)), DateTime.UtcNow, true);
    }

    private static void ValidarTrecho(TrechoGeograficoSolicitado trecho)
    {
        ArgumentNullException.ThrowIfNull(trecho);
        if (!double.IsFinite(trecho.LatitudeOrigem) || trecho.LatitudeOrigem is < -90 or > 90 ||
            !double.IsFinite(trecho.LatitudeDestino) || trecho.LatitudeDestino is < -90 or > 90 ||
            !double.IsFinite(trecho.LongitudeOrigem) || trecho.LongitudeOrigem is < -180 or > 180 ||
            !double.IsFinite(trecho.LongitudeDestino) || trecho.LongitudeDestino is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(trecho), "Coordenadas geográficas inválidas.");
    }

    private static IReadOnlyList<(double Latitude, double Longitude)> DecodificarPolilinha(string valor)
    {
        var pontos = new List<(double Latitude, double Longitude)>();
        var indice = 0;
        var latitude = 0;
        var longitude = 0;
        while (indice < valor.Length && pontos.Count < 100_000)
        {
            latitude += LerDelta(valor, ref indice);
            longitude += LerDelta(valor, ref indice);
            pontos.Add((latitude / 100_000d, longitude / 100_000d));
        }
        if (indice != valor.Length) throw new InvalidDataException("Polilinha geográfica inválida ou excessiva.");
        return pontos;
    }

    private static int LerDelta(string valor, ref int indice)
    {
        var resultado = 0;
        var deslocamento = 0;
        int caractere;
        do
        {
            if (indice >= valor.Length || deslocamento > 30) throw new InvalidDataException("Polilinha geográfica truncada.");
            caractere = valor[indice++] - 63;
            if (caractere is < 0 or > 63) throw new InvalidDataException("Polilinha geográfica contém caractere inválido.");
            resultado |= (caractere & 0x1f) << deslocamento;
            deslocamento += 5;
        } while (caractere >= 0x20);
        return (resultado & 1) != 0 ? ~(resultado >> 1) : resultado >> 1;
    }
}
