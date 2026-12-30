using System.Text.Json;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed class RepositorioJsonDeEventosSyslog : IRepositorioDeEventosSyslog
{
    private const int LimiteDeEventos = 250_000;
    private readonly string _caminho;
    private readonly SemaphoreSlim _trava = new(1, 1);
    private readonly JsonSerializerOptions _opcoes = new() { WriteIndented = false };

    public RepositorioJsonDeEventosSyslog(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho)) throw new ArgumentException("Caminho obrigatório.", nameof(caminho));
        _caminho = Path.GetFullPath(caminho);
    }

    public async Task RegistrarAsync(EventoSyslog evento, CancellationToken cancellationToken = default)
    {
        Validar(evento);
        await _trava.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var eventos = await LerAsync(cancellationToken).ConfigureAwait(false);
            if (eventos.Any(x => x.Id == evento.Id)) return;
            if (eventos.Count >= LimiteDeEventos)
                throw new InvalidOperationException("Limite do repositório JSON atingido; aplique retenção antes de continuar.");
            eventos.Add(evento);
            await GravarAsync(eventos, cancellationToken).ConfigureAwait(false);
        }
        finally { _trava.Release(); }
    }

    public async Task<IReadOnlyList<EventoSyslog>> ConsultarAsync(DateTimeOffset desdeUtc,
        DateTimeOffset ateUtc, int limite = 1000, CancellationToken cancellationToken = default)
    {
        if (desdeUtc.Offset != TimeSpan.Zero || ateUtc.Offset != TimeSpan.Zero || desdeUtc > ateUtc
            || limite is < 1 or > 50_000) throw new ArgumentOutOfRangeException(nameof(limite));
        await _trava.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return (await LerAsync(cancellationToken).ConfigureAwait(false))
                .Where(x => x.RecebidoEmUtc >= desdeUtc && x.RecebidoEmUtc <= ateUtc)
                .OrderByDescending(x => x.RecebidoEmUtc).Take(limite).ToArray();
        }
        finally { _trava.Release(); }
    }

    private async Task<List<EventoSyslog>> LerAsync(CancellationToken ct)
    {
        if (!File.Exists(_caminho)) return [];
        var info = new FileInfo(_caminho);
        if (info.Length > 256L * 1024 * 1024) throw new InvalidDataException("Arquivo de eventos excede o limite de leitura.");
        await using var fluxo = new FileStream(_caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        return await JsonSerializer.DeserializeAsync<List<EventoSyslog>>(fluxo, _opcoes, ct).ConfigureAwait(false) ?? [];
    }

    private async Task GravarAsync(List<EventoSyslog> eventos, CancellationToken ct)
    {
        string? pasta = Path.GetDirectoryName(_caminho);
        if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);
        string temporario = _caminho + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var fluxo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(fluxo, eventos, _opcoes, ct).ConfigureAwait(false);
                await fluxo.FlushAsync(ct).ConfigureAwait(false);
            }
            File.Move(temporario, _caminho, true);
        }
        finally { if (File.Exists(temporario)) File.Delete(temporario); }
    }

    private static void Validar(EventoSyslog evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (evento.Id == Guid.Empty || evento.RecebidoEmUtc.Offset != TimeSpan.Zero
            || evento.GeradoEmUtc is { Offset: var offset } && offset != TimeSpan.Zero
            || string.IsNullOrWhiteSpace(evento.EnderecoDeOrigem) || evento.EnderecoDeOrigem.Length > 255
            || evento.Facilidade is < 0 or > 23 || !Enum.IsDefined(evento.Severidade)
            || evento.Mensagem.Length > InterpretadorSyslog.TamanhoMaximoMensagem
            || evento.DadosEstruturados.Count > 128)
            throw new ArgumentException("Evento Syslog inválido.", nameof(evento));
    }
}
