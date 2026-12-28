using System.Text.Json;
using System.Diagnostics;

namespace Netgatewaysaver.Services.Notificacoes;

public enum EstadoDeEntrega { Pendente, EmProcessamento, Entregue, FalhaPermanente }

public sealed record ItemDaFilaDeNotificacao(Guid Id, NotificacaoOperacional Notificacao,
    EstadoDeEntrega Estado, int Tentativas, DateTimeOffset ProximaTentativaUtc,
    DateTimeOffset? EntregueEmUtc = null, string? UltimoErro = null, Guid? TokenDeReserva = null);

public sealed class FilaPersistenteDeNotificacoes
{
    private const int MaximoDeItens = 100_000;
    private const long TamanhoMaximoArquivo = 64L * 1024 * 1024;
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web) { MaxDepth = 24 };
    private readonly string caminho;
    private readonly string caminhoTrava;
    private readonly SemaphoreSlim semaforo = new(1, 1);

    public FilaPersistenteDeNotificacoes(string caminhoArquivo)
    {
        if (string.IsNullOrWhiteSpace(caminhoArquivo)) throw new ArgumentException("Caminho obrigatório.", nameof(caminhoArquivo));
        caminho = Path.GetFullPath(caminhoArquivo);
        caminhoTrava = caminho + ".lock";
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
    }

    public Task EnfileirarAsync(NotificacaoOperacional notificacao, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(notificacao);
        ValidarNotificacao(notificacao);
        return ExecutarComTravaAsync(itens =>
        {
            if (itens.Any(x => x.Id == notificacao.Id)) return Task.FromResult(false);
            if (itens.Count >= MaximoDeItens) throw new InvalidOperationException("A fila atingiu o limite de itens; é necessária retenção ou drenagem.");
            itens.Add(new ItemDaFilaDeNotificacao(notificacao.Id, notificacao, EstadoDeEntrega.Pendente, 0, DateTimeOffset.UtcNow));
            return Task.FromResult(true);
        }, ct);
    }

    public async Task<IReadOnlyList<ItemDaFilaDeNotificacao>> ObterPendentesAsync(int quantidade = 100, CancellationToken ct = default)
    {
        if (quantidade is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(quantidade));
        List<ItemDaFilaDeNotificacao>? resultado = null;
        await ExecutarComTravaAsync(itens =>
        {
            bool alterou = false;
            DateTimeOffset agora = DateTimeOffset.UtcNow;
            for (int i = 0; i < itens.Count; i++)
            {
                if (itens[i].Estado == EstadoDeEntrega.EmProcessamento
                    && (itens[i].ProximaTentativaUtc <= agora || itens[i].TokenDeReserva is null))
                {
                    itens[i] = itens[i] with { Estado = EstadoDeEntrega.Pendente, TokenDeReserva = null };
                    alterou = true;
                }
            }
            var candidatos = itens.Where(x => x.Estado == EstadoDeEntrega.Pendente && x.ProximaTentativaUtc <= agora)
                .OrderBy(x => x.ProximaTentativaUtc).Take(quantidade).ToArray();
            resultado = new List<ItemDaFilaDeNotificacao>(candidatos.Length);
            foreach (var item in candidatos)
            {
                int indice = itens.FindIndex(x => x.Id == item.Id);
                Guid token = Guid.NewGuid();
                var reservado = itens[indice] with { Estado = EstadoDeEntrega.EmProcessamento,
                    ProximaTentativaUtc = agora.AddMinutes(2), TokenDeReserva = token };
                itens[indice] = reservado;
                resultado.Add(reservado);
                alterou = true;
            }
            return Task.FromResult(alterou);
        }, ct).ConfigureAwait(false);
        return resultado!;
    }

    public Task LiberarReservaAsync(Guid id, Guid tokenDeReserva, CancellationToken ct = default) => ExecutarComTravaAsync(itens =>
    {
        int indice = itens.FindIndex(x => x.Id == id);
        if (indice < 0) throw new KeyNotFoundException("Notificação não encontrada.");
        ValidarReservaAtiva(itens[indice], tokenDeReserva);
        itens[indice] = itens[indice] with { Estado = EstadoDeEntrega.Pendente,
            ProximaTentativaUtc = DateTimeOffset.UtcNow, TokenDeReserva = null };
        return Task.FromResult(true);
    }, ct);

    public Task RegistrarSucessoAsync(Guid id, Guid tokenDeReserva, CancellationToken ct = default) => ExecutarComTravaAsync(itens =>
    {
        int indice = itens.FindIndex(x => x.Id == id);
        if (indice < 0) throw new KeyNotFoundException("Notificação não encontrada.");
        ValidarReservaAtiva(itens[indice], tokenDeReserva);
        itens[indice] = itens[indice] with { Estado = EstadoDeEntrega.Entregue,
            EntregueEmUtc = DateTimeOffset.UtcNow, UltimoErro = null, TokenDeReserva = null };
        return Task.FromResult(true);
    }, ct);

    public Task RegistrarFalhaAsync(Guid id, Guid tokenDeReserva, string erro, int maximoTentativas = 12, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(erro)) erro = "Falha de entrega sem detalhe.";
        erro = erro.Length > 512 ? erro[..512] : erro;
        if (maximoTentativas is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(maximoTentativas));
        return ExecutarComTravaAsync(itens =>
        {
            int indice = itens.FindIndex(x => x.Id == id);
            if (indice < 0) throw new KeyNotFoundException("Notificação não encontrada.");
            var atual = itens[indice];
            ValidarReservaAtiva(atual, tokenDeReserva);
            int tentativas = atual.Tentativas + 1;
            EstadoDeEntrega estado = tentativas >= maximoTentativas ? EstadoDeEntrega.FalhaPermanente : EstadoDeEntrega.Pendente;
            double segundos = Math.Min(3600, Math.Pow(2, Math.Min(tentativas, 11)));
            segundos *= 0.8 + Random.Shared.NextDouble() * 0.4;
            itens[indice] = atual with { Estado = estado, Tentativas = tentativas,
                ProximaTentativaUtc = DateTimeOffset.UtcNow.AddSeconds(segundos), UltimoErro = erro, TokenDeReserva = null };
            return Task.FromResult(true);
        }, ct);
    }

    public async Task<int> ArquivarEExpurgarAsync(string diretorioArquivo, TimeSpan retencaoTerminal,
        int quantidadeMaxima = 500, DateTimeOffset? agora = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(diretorioArquivo)) throw new ArgumentException("Diretório de arquivo obrigatório.", nameof(diretorioArquivo));
        if (retencaoTerminal < TimeSpan.FromDays(1) || retencaoTerminal > TimeSpan.FromDays(3650)) throw new ArgumentOutOfRangeException(nameof(retencaoTerminal));
        if (quantidadeMaxima is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(quantidadeMaxima));
        int arquivados = 0;
        await semaforo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var trava = await AdquirirTravaDeArquivoAsync(ct).ConfigureAwait(false);
            var itens = await LerAsync(ct).ConfigureAwait(false);
            DateTimeOffset limite = (agora ?? DateTimeOffset.UtcNow) - retencaoTerminal;
            var candidatos = itens.Where(x => (x.Estado is EstadoDeEntrega.Entregue or EstadoDeEntrega.FalhaPermanente)
                && (x.EntregueEmUtc ?? x.ProximaTentativaUtc) <= limite).Take(quantidadeMaxima).ToArray();
            if (candidatos.Length == 0) return 0;
            string pasta = Path.GetFullPath(diretorioArquivo);
            Directory.CreateDirectory(pasta);
            string destino = Path.Combine(pasta, $"notificacoes-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            string temporario = destino + ".tmp";
            try
            {
                await using (var fluxo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await JsonSerializer.SerializeAsync(fluxo, candidatos, Opcoes, ct).ConfigureAwait(false);
                    await fluxo.FlushAsync(ct).ConfigureAwait(false);
                    fluxo.Flush(true);
                }
                File.Move(temporario, destino);
            }
            finally { if (File.Exists(temporario)) File.Delete(temporario); }
            var ids = candidatos.Select(x => x.Id).ToHashSet();
            itens.RemoveAll(x => ids.Contains(x.Id));
            await GravarAtomicoAsync(itens, ct).ConfigureAwait(false);
            arquivados = candidatos.Length;
        }
        finally { semaforo.Release(); }
        return arquivados;
    }

    public async Task<int> RestaurarArquivoAsync(string caminhoArquivo, bool reprocessar = false,
        int quantidadeMaxima = 1000, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(caminhoArquivo)) throw new ArgumentException("Arquivo de recuperação obrigatório.", nameof(caminhoArquivo));
        if (quantidadeMaxima is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(quantidadeMaxima));
        string caminhoOrigem = Path.GetFullPath(caminhoArquivo);
        var informacao = new FileInfo(caminhoOrigem);
        if (!informacao.Exists) throw new FileNotFoundException("Arquivo de arquivo não encontrado.", caminhoOrigem);
        if (informacao.Length > TamanhoMaximoArquivo) throw new InvalidDataException("Arquivo de recuperação excede 64 MiB.");
        List<ItemDaFilaDeNotificacao> recuperados;
        await using (var fluxo = new FileStream(caminhoOrigem, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            recuperados = await JsonSerializer.DeserializeAsync<List<ItemDaFilaDeNotificacao>>(fluxo, Opcoes, ct).ConfigureAwait(false)
                ?? throw new InvalidDataException("Arquivo de recuperação vazio ou inválido.");
        if (recuperados.Count is < 1 || recuperados.Count > quantidadeMaxima)
            throw new InvalidDataException("Quantidade de itens do arquivo de recuperação fora do limite.");
        var idsArquivo = new HashSet<Guid>();
        foreach (var item in recuperados)
        {
            if (item is null || item.Notificacao is null || item.Id == Guid.Empty || item.Id != item.Notificacao.Id
                || !idsArquivo.Add(item.Id)
                || !Enum.IsDefined(item.Estado)
                || item.Estado is not EstadoDeEntrega.Entregue and not EstadoDeEntrega.FalhaPermanente
                || item.TokenDeReserva is not null
                || item.Tentativas is < 0 or > 100 || item.ProximaTentativaUtc.Offset != TimeSpan.Zero
                || item.EntregueEmUtc is { Offset: var offset } && offset != TimeSpan.Zero
                || item.Estado == EstadoDeEntrega.Entregue && item.EntregueEmUtc is null
                || item.Estado != EstadoDeEntrega.Entregue && item.EntregueEmUtc is not null
                || item.UltimoErro is { Length: > 512 })
                throw new InvalidDataException("O arquivo contém item inválido ou não terminal.");
            ValidarNotificacao(item.Notificacao);
        }
        int restaurados = 0;
        await ExecutarComTravaAsync(itens =>
        {
            var existentes = itens.Select(x => x.Id).ToHashSet();
            foreach (var item in recuperados)
            {
                if (!existentes.Add(item.Id)) continue;
                if (itens.Count >= MaximoDeItens) throw new InvalidOperationException("A fila atingiu o limite durante a recuperação.");
                itens.Add(reprocessar
                    ? item with { Estado = EstadoDeEntrega.Pendente, Tentativas = 0, ProximaTentativaUtc = DateTimeOffset.UtcNow, EntregueEmUtc = null, UltimoErro = null, TokenDeReserva = null }
                    : item with { TokenDeReserva = null });
                restaurados++;
            }
            return Task.FromResult(restaurados > 0);
        }, ct).ConfigureAwait(false);
        return restaurados;
    }

    public Task<IReadOnlyList<ItemDaFilaDeNotificacao>> ConsultarAsync(CancellationToken ct = default)
    {
        IReadOnlyList<ItemDaFilaDeNotificacao>? resultado = null;
        return ConsultarInternoAsync();
        async Task<IReadOnlyList<ItemDaFilaDeNotificacao>> ConsultarInternoAsync()
        {
            await ExecutarComTravaAsync(itens => { resultado = itens.ToArray(); return Task.FromResult(false); }, ct).ConfigureAwait(false);
            return resultado!;
        }
    }

    private async Task ExecutarComTravaAsync(Func<List<ItemDaFilaDeNotificacao>, Task<bool>> operacao, CancellationToken ct)
    {
        await semaforo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var trava = await AdquirirTravaDeArquivoAsync(ct).ConfigureAwait(false);
            var itens = await LerAsync(ct).ConfigureAwait(false);
            bool alterou = await operacao(itens).ConfigureAwait(false);
            if (alterou) await GravarAtomicoAsync(itens, ct).ConfigureAwait(false);
        }
        finally { semaforo.Release(); }
    }

    private static void ValidarReservaAtiva(ItemDaFilaDeNotificacao item, Guid tokenDeReserva)
    {
        if (tokenDeReserva == Guid.Empty || item.Estado != EstadoDeEntrega.EmProcessamento
            || item.TokenDeReserva is not { } tokenAtual || tokenAtual != tokenDeReserva
            || item.ProximaTentativaUtc <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("Reserva de entrega expirou ou pertence a outro despachante.");
    }

    private async Task<FileStream> AdquirirTravaDeArquivoAsync(CancellationToken ct)
    {
        long inicio = Stopwatch.GetTimestamp();
        int tentativa = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try { return new FileStream(caminhoTrava, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous); }
            catch (IOException) when (Stopwatch.GetElapsedTime(inicio) < TimeSpan.FromSeconds(10))
            {
                int atraso = Math.Min(500, 25 << Math.Min(tentativa++, 4)) + Random.Shared.Next(0, 50);
                await Task.Delay(atraso, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task<List<ItemDaFilaDeNotificacao>> LerAsync(CancellationToken ct)
    {
        if (!File.Exists(caminho)) return [];
        var info = new FileInfo(caminho);
        if (info.Length > TamanhoMaximoArquivo) throw new InvalidDataException("Arquivo da fila excede o limite de segurança.");
        await using var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var itens = await JsonSerializer.DeserializeAsync<List<ItemDaFilaDeNotificacao>>(fluxo, Opcoes, ct).ConfigureAwait(false) ?? [];
        if (itens.Count > MaximoDeItens) throw new InvalidDataException("Fila persistida excede o limite de itens.");
        var ids = new HashSet<Guid>();
        foreach (var item in itens)
        {
            if (item is null || item.Notificacao is null || item.Id == Guid.Empty || item.Id != item.Notificacao.Id
                || !ids.Add(item.Id) || !Enum.IsDefined(item.Estado) || item.Tentativas is < 0 or > 100
                || item.ProximaTentativaUtc.Offset != TimeSpan.Zero
                || item.EntregueEmUtc is { Offset: var offset } && offset != TimeSpan.Zero
                || item.Estado == EstadoDeEntrega.Entregue && item.EntregueEmUtc is null
                || item.Estado != EstadoDeEntrega.Entregue && item.EntregueEmUtc is not null
                || item.UltimoErro is { Length: > 512 }
                || item.TokenDeReserva is not null && item.Estado != EstadoDeEntrega.EmProcessamento)
                throw new InvalidDataException("Fila persistida contém item inválido.");
            try { ValidarNotificacao(item.Notificacao); }
            catch (ArgumentException ex) { throw new InvalidDataException("Fila persistida contém notificação inválida.", ex); }
        }
        return itens;
    }

    private async Task GravarAtomicoAsync(List<ItemDaFilaDeNotificacao> itens, CancellationToken ct)
    {
        string temporario = caminho + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            await using (var fluxo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(fluxo, itens, Opcoes, ct).ConfigureAwait(false);
                await fluxo.FlushAsync(ct).ConfigureAwait(false);
                fluxo.Flush(true);
            }
            if (new FileInfo(temporario).Length > TamanhoMaximoArquivo) throw new InvalidOperationException("A fila excedeu o limite de armazenamento.");
            File.Move(temporario, caminho, true);
        }
        finally { if (File.Exists(temporario)) File.Delete(temporario); }
    }

    private static void ValidarNotificacao(NotificacaoOperacional n)
    {
        if (n is null || n.Id == Guid.Empty || n.CriadaEmUtc.Offset != TimeSpan.Zero || string.IsNullOrWhiteSpace(n.Origem)
            || n.Origem.Length > 256 || string.IsNullOrWhiteSpace(n.Titulo) || n.Titulo.Length > 256
            || n.Mensagem is null || n.Mensagem.Length > 4096 || n.Atributos is null || n.Atributos.Count > 64
            || n.Atributos.Any(x => x.Key is null || x.Value is null || x.Key.Length > 128 || x.Value.Length > 1024)
            || !Enum.IsDefined(n.Severidade) || n.EquipeDestino is { Length: > 100 }
            || n.EquipeDestino is not null && string.IsNullOrWhiteSpace(n.EquipeDestino))
            throw new ArgumentException("Notificação inválida.", nameof(n));
    }
}
