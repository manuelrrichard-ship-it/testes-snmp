using System.Text.Json;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed class RepositorioJsonDeIncidentes : IRepositorioDeIncidentes
{
    private readonly string _caminho;
    private readonly SemaphoreSlim _trava = new(1, 1);
    private readonly JsonSerializerOptions _opcoes = new() { WriteIndented = false };
    private IReadOnlyList<IncidenteDeRede>? _cacheOrdenado;
    private long _cacheTamanho = -1;
    private long _cacheUltimaEscritaTicks = -1;
    private IReadOnlyDictionary<Guid, IncidenteDeRede> _indicePorId = new Dictionary<Guid, IncidenteDeRede>();
    private IReadOnlyDictionary<Guid, IncidenteDeRede> _indicePorEvento = new Dictionary<Guid, IncidenteDeRede>();
    private IReadOnlyDictionary<string, IncidenteDeRede> _indicePorChaveAtiva = new Dictionary<string, IncidenteDeRede>(StringComparer.Ordinal);

    public RepositorioJsonDeIncidentes(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho)) throw new ArgumentException("Caminho obrigatório.", nameof(caminho));
        _caminho = Path.GetFullPath(caminho);
    }

    public async Task<IReadOnlyList<IncidenteDeRede>> ListarAsync(CancellationToken cancellationToken = default)
    {
        await _trava.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_caminho))
            {
                if (_cacheOrdenado is null || _cacheTamanho != 0) AtualizarCache([], 0, 0);
                return _cacheOrdenado!;
            }
            var info = new FileInfo(_caminho);
            if (_cacheOrdenado is not null && _cacheTamanho == info.Length
                && _cacheUltimaEscritaTicks == info.LastWriteTimeUtc.Ticks) return _cacheOrdenado;
            var itens = await LerAsync(cancellationToken).ConfigureAwait(false);
            AtualizarCache(itens, info.Length, info.LastWriteTimeUtc.Ticks);
            return _cacheOrdenado!;
        }
        finally { _trava.Release(); }
    }

    public async Task<IncidenteDeRede?> ObterPorIdAsync(Guid incidenteId, CancellationToken cancellationToken = default)
    {
        if (incidenteId == Guid.Empty) throw new ArgumentException("ID do incidente obrigatório.", nameof(incidenteId));
        await ListarAsync(cancellationToken).ConfigureAwait(false);
        return _indicePorId.TryGetValue(incidenteId, out var incidente) ? incidente : null;
    }

    public async Task<IncidenteDeRede?> ObterPorEventoAsync(Guid eventoId, CancellationToken cancellationToken = default)
    {
        if (eventoId == Guid.Empty) throw new ArgumentException("ID do evento obrigatório.", nameof(eventoId));
        await ListarAsync(cancellationToken).ConfigureAwait(false);
        return _indicePorEvento.TryGetValue(eventoId, out var incidente) ? incidente : null;
    }

    public async Task<IncidenteDeRede?> ObterAtivoPorChaveAsync(string chaveDeCorrelacao, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(chaveDeCorrelacao) || chaveDeCorrelacao.Length > 512)
            throw new ArgumentException("Chave de correlação inválida.", nameof(chaveDeCorrelacao));
        await ListarAsync(cancellationToken).ConfigureAwait(false);
        return _indicePorChaveAtiva.TryGetValue(chaveDeCorrelacao, out var incidente) ? incidente : null;
    }

    public async Task SalvarAsync(IncidenteDeRede incidente, long? versaoEsperada, CancellationToken cancellationToken = default)
    {
        Validar(incidente);
        await _trava.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var bloqueio = await AdquirirBloqueioAsync(cancellationToken).ConfigureAwait(false);
            var itens = await LerParaAtualizacaoAsync(cancellationToken).ConfigureAwait(false);
            int indice = itens.FindIndex(x => x.Id == incidente.Id);
            if (indice < 0)
            {
                if (versaoEsperada is not null || incidente.Versao != 1) throw new InvalidOperationException("Conflito ao criar incidente.");
                if (incidente.Estado is not EstadoDeIncidente.Resolvido and not EstadoDeIncidente.Encerrado
                    && itens.Any(x => x.ChaveDeCorrelacao == incidente.ChaveDeCorrelacao
                        && x.Estado is not EstadoDeIncidente.Resolvido and not EstadoDeIncidente.Encerrado))
                    throw new InvalidOperationException("Conflito de correlação: já existe incidente ativo para esta chave.");
                itens.Add(incidente);
            }
            else
            {
                var atual = itens[indice];
                if (versaoEsperada != atual.Versao || incidente.Versao != atual.Versao + 1)
                    throw new InvalidOperationException("Conflito de versão do incidente.");
                itens[indice] = incidente;
            }
            await GravarAsync(itens, cancellationToken).ConfigureAwait(false);
        }
        finally { _trava.Release(); }
    }

    private async Task<List<IncidenteDeRede>> LerParaAtualizacaoAsync(CancellationToken ct)
    {
        if (!File.Exists(_caminho)) return [];
        var info = new FileInfo(_caminho);
        if (_cacheOrdenado is not null && _cacheTamanho == info.Length
            && _cacheUltimaEscritaTicks == info.LastWriteTimeUtc.Ticks)
            return _cacheOrdenado.ToList();
        var itens = await LerAsync(ct).ConfigureAwait(false);
        AtualizarCache(itens, info.Length, info.LastWriteTimeUtc.Ticks);
        return itens;
    }

    private async Task<FileStream> AdquirirBloqueioAsync(CancellationToken ct)
    {
        string caminhoTrava = _caminho + ".lock";
        string? pasta = Path.GetDirectoryName(caminhoTrava);
        if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);
        long inicio = System.Diagnostics.Stopwatch.GetTimestamp();
        int tentativa = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try { return new FileStream(caminhoTrava, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous); }
            catch (IOException) when (System.Diagnostics.Stopwatch.GetElapsedTime(inicio) < TimeSpan.FromSeconds(10))
            {
                int atraso = Math.Min(500, 25 << Math.Min(tentativa++, 4)) + Random.Shared.Next(0, 50);
                await Task.Delay(atraso, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task<List<IncidenteDeRede>> LerAsync(CancellationToken ct)
    {
        if (!File.Exists(_caminho)) return [];
        var info = new FileInfo(_caminho);
        if (info.Length > 64L * 1024 * 1024) throw new InvalidDataException("Arquivo de incidentes excede 64 MiB.");
        await using var fluxo = new FileStream(_caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 32768, true);
        var itens = await JsonSerializer.DeserializeAsync<List<IncidenteDeRede>>(fluxo, _opcoes, ct).ConfigureAwait(false) ?? [];
        if (itens.Count > 250_000) throw new InvalidDataException("Arquivo de incidentes excede o limite de registros.");
        var ids = new HashSet<Guid>();
        foreach (var incidente in itens)
        {
            try { Validar(incidente); }
            catch (ArgumentException ex) { throw new InvalidDataException("Arquivo de incidentes contém registro inválido.", ex); }
            if (!ids.Add(incidente.Id)) throw new InvalidDataException("Arquivo de incidentes contém IDs duplicados.");
        }
        return itens;
    }

    private async Task GravarAsync(List<IncidenteDeRede> itens, CancellationToken ct)
    {
        string? pasta = Path.GetDirectoryName(_caminho);
        if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);
        string temporario = _caminho + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var fluxo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 32768, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(fluxo, itens, _opcoes, ct).ConfigureAwait(false);
                await fluxo.FlushAsync(ct).ConfigureAwait(false);
                fluxo.Flush(true);
            }
            File.Move(temporario, _caminho, true);
            var info = new FileInfo(_caminho);
            AtualizarCache(itens, info.Length, info.LastWriteTimeUtc.Ticks);
        }
        finally { if (File.Exists(temporario)) File.Delete(temporario); }
    }

    private void AtualizarCache(IReadOnlyList<IncidenteDeRede> itens, long tamanho, long ultimaEscritaTicks)
    {
        var ordenados = itens.OrderByDescending(x => x.AtualizadoEmUtc).ToArray();
        _cacheOrdenado = Array.AsReadOnly(ordenados);
        var porId = new Dictionary<Guid, IncidenteDeRede>();
        var porEvento = new Dictionary<Guid, IncidenteDeRede>();
        var porChaveAtiva = new Dictionary<string, IncidenteDeRede>(StringComparer.Ordinal);
        foreach (var incidente in ordenados)
        {
            porId.TryAdd(incidente.Id, incidente);
            foreach (Guid eventoId in incidente.EventosRelacionados)
                if (eventoId != Guid.Empty) porEvento.TryAdd(eventoId, incidente);
            if (incidente.Estado is not EstadoDeIncidente.Resolvido and not EstadoDeIncidente.Encerrado)
                porChaveAtiva.TryAdd(incidente.ChaveDeCorrelacao, incidente);
        }
        _indicePorId = porId;
        _indicePorEvento = porEvento;
        _indicePorChaveAtiva = porChaveAtiva;
        _cacheTamanho = tamanho;
        _cacheUltimaEscritaTicks = ultimaEscritaTicks;
    }

    private static void Validar(IncidenteDeRede x)
    {
        if (x is null || x.Id == Guid.Empty || string.IsNullOrWhiteSpace(x.ChaveDeCorrelacao) || x.ChaveDeCorrelacao.Length > 512
            || string.IsNullOrWhiteSpace(x.Titulo) || x.Titulo.Length > 256 || x.Descricao is null || x.Descricao.Length > 8192
            || !Enum.IsDefined(x.Severidade) || !Enum.IsDefined(x.Estado) || x.CriadoEmUtc.Offset != TimeSpan.Zero
            || x.AtualizadoEmUtc.Offset != TimeSpan.Zero || x.AtualizadoEmUtc < x.CriadoEmUtc
            || x.ResolvidoEmUtc is { Offset: var o } && o != TimeSpan.Zero
            || x.QuantidadeDeEventos < 1 || x.Versao < 1 || x.EventosRelacionados is null
            || x.Historico is null || x.EventosRelacionados.Count > 10000 || x.Historico.Count > 10000
            || x.EventosRelacionados.Any(id => id == Guid.Empty)
            || x.EventosRelacionados.Distinct().Count() != x.EventosRelacionados.Count
            || x.Historico.Any(h => h is null || h.EmUtc.Offset != TimeSpan.Zero
                || string.IsNullOrWhiteSpace(h.Ator) || h.Ator.Length > 128
                || string.IsNullOrWhiteSpace(h.Acao) || h.Acao.Length > 256
                || h.Observacao is { Length: > 2048 }))
            throw new ArgumentException("Incidente inválido.", nameof(x));
    }
}
