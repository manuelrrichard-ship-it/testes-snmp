using System.Globalization;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed class ArquivoDeFluxos(string pasta) : IHistoricoDeFluxos
{
    private const string Formato = "yyyyMMddHHmm";

    private IEnumerable<(string Caminho, DateTimeOffset Minuto, Guid Sessao)> Arquivos(CancellationToken ct)
    {
        if (!Directory.Exists(pasta)) yield break;
        foreach (string caminho in Directory.EnumerateFiles(pasta, "*.json"))
        {
            ct.ThrowIfCancellationRequested();
            string nome = Path.GetFileNameWithoutExtension(caminho);
            if (nome.Length != 45 || nome[12] != '-' || !Guid.TryParseExact(nome.AsSpan(13), "N", out var id)
                || !DateTimeOffset.TryParseExact(nome.AsSpan(0, 12), Formato, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var minuto)
                || (File.GetAttributes(caminho) & FileAttributes.ReparsePoint) != 0) continue;
            yield return (caminho, minuto, id);
        }
    }

    public async Task<IReadOnlyList<MinutoDeFluxos>> LerAsync(DateTimeOffset desde, Guid excetoSessao, CancellationToken ct)
    {
        Dictionary<DateTimeOffset, MinutoDeFluxos> resultado = [];
        foreach (var (caminho, minuto, sessao) in Arquivos(ct))
        {
            if (minuto < desde || sessao == excetoSessao) continue;
            await using var arquivo = File.OpenRead(caminho);
            if (arquivo.Length > 4096) throw new InvalidDataException();
            var item = await JsonSerializer.DeserializeAsync<MinutoDeFluxos>(arquivo, cancellationToken: ct);
            if (item is null || item.Minuto != minuto || item.Registros <= 0 || item.Bytes < 0 || item.Tcp < 0
                || item.Udp < 0 || item.Tcp + item.Udp > item.Bytes || item.Ipv6 < 0 || item.Ipv6 > item.Bytes
                || item.Amostrados < 0 || item.Amostrados > item.Registros) throw new InvalidDataException();
            resultado[minuto] = resultado.TryGetValue(minuto, out var anterior) ? anterior.Somar(item) : item;
        }
        return resultado.Values.ToArray();
    }

    public async Task GravarAsync(Guid sessao, IReadOnlyList<MinutoDeFluxos> lote, CancellationToken ct)
    {
        if (lote.Count == 0) return;
        Directory.CreateDirectory(pasta);
        foreach (var item in lote)
        {
            ct.ThrowIfCancellationRequested();
            var nome = item.Minuto.UtcDateTime.ToString(Formato, CultureInfo.InvariantCulture);
            string caminho = Path.Combine(pasta, $"{nome}-{sessao:N}.json");
            string temporario = caminho + $".{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllTextAsync(temporario, JsonSerializer.Serialize(item), ct);
                File.Move(temporario, caminho, true);
            }
            finally { File.Delete(temporario); }
        }
    }

    public Task ExpurgarAsync(DateTimeOffset corte, CancellationToken ct)
    {
        foreach (var (caminho, minuto, _) in Arquivos(ct))
            if (minuto < corte) File.Delete(caminho);
        return Task.CompletedTask;
    }
}
