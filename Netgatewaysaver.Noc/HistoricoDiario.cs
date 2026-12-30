using System.Globalization;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

public sealed class HistoricoDiario(string raiz) : IRepositorioDeHistoricoDeSensores
{
    private string Pasta(DateTimeOffset data) => Path.Combine(raiz, data.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
    private string Arquivo(Guid id, DateTimeOffset data) => Path.Combine(Pasta(data), $"{id:N}.jsonl");
    public async Task RegistrarAsync(AmostraDeSensor amostra, CancellationToken cancellationToken = default)
    {
        if (!amostra.QualidadeValida || amostra.DadosSimulados || !double.IsFinite(amostra.Valor)) throw new InvalidDataException();
        Directory.CreateDirectory(Pasta(amostra.ColetadoEmUtc));
        await File.AppendAllTextAsync(Arquivo(amostra.SensorId, amostra.ColetadoEmUtc),
            JsonSerializer.Serialize(amostra) + "\n", cancellationToken);
    }
    public void Expurgar()
    {
        if (!Directory.Exists(raiz)) return;
        foreach (string pasta in Directory.EnumerateDirectories(raiz))
        {
            if (!DateTime.TryParseExact(Path.GetFileName(pasta), "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var dia) || dia >= DateTime.UtcNow.Date.AddDays(-29)
                || File.GetAttributes(pasta).HasFlag(FileAttributes.ReparsePoint)) continue;
            foreach (string f in Directory.EnumerateFiles(pasta, "*.jsonl"))
                if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(f), "N", out _)) File.Delete(f);
            if (!Directory.EnumerateFileSystemEntries(pasta).Any()) Directory.Delete(pasta);
        }
    }
    public async Task<IReadOnlyList<AmostraDeSensor>> ConsultarAsync(Guid sensorId, DateTimeOffset desdeUtc,
        DateTimeOffset ateUtc, int limite, CancellationToken cancellationToken = default)
    {
        if (limite is < 1 or > 10000 || ateUtc < desdeUtc || ateUtc - desdeUtc > TimeSpan.FromDays(31)) throw new ArgumentException("Período ou limite de amostras inválido.");
        var lista = new List<AmostraDeSensor>();
        for (var dia = ateUtc.UtcDateTime.Date; dia >= desdeUtc.UtcDateTime.Date && lista.Count < limite; dia = dia.AddDays(-1))
        {
            string arq = Arquivo(sensorId, dia);
            if (!File.Exists(arq)) continue;
            using var leitor = new StreamReader(new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            var recentes = new Queue<AmostraDeSensor>();
            while (await leitor.ReadLineAsync(cancellationToken) is { } linha)
            {
                if (!linha.EndsWith('}')) continue;
                var a = JsonSerializer.Deserialize<AmostraDeSensor>(linha);
                if (a == null || a.SensorId != sensorId || a.DadosSimulados || !a.QualidadeValida ||
                    a.ColetadoEmUtc < desdeUtc || a.ColetadoEmUtc > ateUtc) continue;
                recentes.Enqueue(a);
                if (recentes.Count > limite - lista.Count) recentes.Dequeue();
            }
            lista.InsertRange(0, recentes);
        }
        return lista;
    }
}
