using System.Net;
using System.Net.Sockets;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed class ReceptorDeFluxos(IHistoricoDeFluxos repositorio)
{
    private readonly Queue<Fluxo> recentes = new();
    private readonly DecodificadorDeFluxos parser = new();
    private volatile string estado = "UDP desativado";
    private volatile bool ativo;
    private long bloqueados, excedentes, invalidos, semModelo, modelos, aceitos;
    private DateTimeOffset? ultimaRecepcao, saturadoAte;
    internal SerieDeFluxos Serie { get; } = new(repositorio);

    public async Task ExecutarAsync(CancellationToken ct)
    {
        var sincronizacao = Task.Run(() => SincronizarAsync(ct), CancellationToken.None);
        try
        {
            await ReceberAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            await sincronizacao;
            using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await Serie.SincronizarAsync(DateTimeOffset.UtcNow, prazo.Token, true); }
            catch (Exception) when (prazo.IsCancellationRequested) { }
        }
    }

    private void RemoverAntigos(DateTimeOffset agora)
    {
        var inicio = agora.AddMinutes(-5);
        while (recentes.TryPeek(out var f) && f.Em <= inicio) recentes.Dequeue();
    }

    private async Task SincronizarAsync(CancellationToken ct)
    {
        try
        {
            using var relogio = new PeriodicTimer(TimeSpan.FromSeconds(10));
            do
            {
                var agora = DateTimeOffset.UtcNow;
                lock (recentes) RemoverAntigos(agora);
                await Serie.SincronizarAsync(agora, ct);
            }
            while (await relogio.WaitForNextTickAsync(ct));
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
    }

    private async Task ReceberAsync(CancellationToken ct)
    {
        string? local = Environment.GetEnvironmentVariable("NGS_FLOW_BIND");
        if (string.IsNullOrWhiteSpace(local)) return;
        try
        {
            var destino = IPEndPoint.Parse(local);
            var permitidos = (Environment.GetEnvironmentVariable("NGS_FLOW_SOURCES") ?? "")
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(IPAddress.Parse).ToHashSet();
            if (destino.Port < 1024 || destino.Address.Equals(IPAddress.Any) || destino.Address.Equals(IPAddress.IPv6Any)
                || destino.Address.IsIPv4MappedToIPv6 || permitidos.Count is 0 or > 256
                || permitidos.Any(ip => ip.AddressFamily != destino.AddressFamily || ip.IsIPv4MappedToIPv6 || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)))
                throw new InvalidDataException();
            using var udp = new UdpClient(destino);
            estado = "UDP · " + destino;
            ativo = true;
            long segundo = 0;
            int quantidade = 0;
            while (!ct.IsCancellationRequested)
            {
                var dg = await udp.ReceiveAsync(ct);
                if (!permitidos.Contains(dg.RemoteEndPoint.Address)) { Interlocked.Increment(ref bloqueados); continue; }
                var agora = DateTimeOffset.UtcNow;
                if (agora.ToUnixTimeSeconds() != segundo) { segundo = agora.ToUnixTimeSeconds(); quantidade = 0; }
                if (++quantidade > 1000) { Interlocked.Increment(ref excedentes); continue; }
                Processar(dg.Buffer, dg.RemoteEndPoint, agora);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            estado = e is SocketException ? "UDP indisponível · confira o IP local e a porta" : "Configuração UDP inválida";
        }
        finally { ativo = false; }
    }

    internal void Processar(ReadOnlySpan<byte> pacote, IPEndPoint origem, DateTimeOffset agora)
    {
        List<Fluxo> dados;
        try { dados = parser.Ler(pacote, origem, agora); }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or IndexOutOfRangeException or OverflowException)
        {
            Interlocked.Increment(ref invalidos);
            return;
        }
        Interlocked.Increment(ref aceitos);
        Interlocked.Add(ref semModelo, parser.ConjuntosSemModelo);
        Interlocked.Add(ref modelos, parser.ModelosRecebidos);
        Serie.Registrar(dados, agora);
        lock (recentes)
        {
            ultimaRecepcao = agora;
            foreach (var f in dados)
            {
                recentes.Enqueue(f);
                if (recentes.Count > 10000) saturadoAte = recentes.Dequeue().Em.AddMinutes(5);
            }
        }
    }

    public object Resumo(string? exportador = null)
    {
        if (exportador is not null)
        {
            if (!IPAddress.TryParse(exportador, out var ip)) throw new InvalidDataException("Informe o IP do exportador.");
            exportador = ip.ToString();
        }
        Fluxo[] itens;
        DateTimeOffset? ultimo;
        bool parcial;
        lock (recentes)
        {
            var agora = DateTimeOffset.UtcNow;
            RemoverAntigos(agora);
            itens = recentes.ToArray();
            parcial = saturadoAte > agora;
            ultimo = ultimaRecepcao;
        }
        long origem = Interlocked.Read(ref bloqueados), limite = Interlocked.Read(ref excedentes), erro = Interlocked.Read(ref invalidos);
        var filtrados = itens.Where(x => exportador == null || x.Exportador == exportador).ToArray();
        return new
        {
            estado, ativo, ultimaRecepcao = ultimo, parcial, exportador,
            descartados = origem + limite + erro, bloqueados = origem, excedentes = limite, invalidos = erro,
            semModelo = Interlocked.Read(ref semModelo), modelos = Interlocked.Read(ref modelos), aceitos = Interlocked.Read(ref aceitos),
            registros = filtrados.Length,
            exportadores = itens.GroupBy(x => x.Exportador)
                .Select(g => new { ip = g.Key, bytes = g.Sum(f => (decimal)f.Bytes), registros = g.Count(), ultimo = g.Max(f => f.Em) })
                .OrderByDescending(x => x.bytes).ToArray(),
            top = filtrados.GroupBy(x => new { x.Formato, x.Exportador, x.Origem, x.Destino, x.PortaOrigem, x.PortaDestino, x.Protocolo, x.Amostragem })
                .Select(g => new { g.Key, bytes = g.Sum(f => (decimal)f.Bytes), registros = g.Count(), ultimo = g.Max(f => f.Em) })
                .OrderByDescending(x => x.bytes).Take(100).ToArray()
        };
    }
}
