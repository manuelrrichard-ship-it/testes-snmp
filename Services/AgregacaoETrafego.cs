using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class EntradaDeTrafego
{
    public long BytesIn, BytesOut, PacketsIn, PacketsOut;
    public long PreviousTotal;
}

public sealed class AgregadorDeTrafego
{
    public const int LimiteDeIpsAcompanhados = 4096;
    public const int LimiteDePortasAcompanhadas = 4096;

    private readonly ConcurrentDictionary<uint, EntradaDeTrafego> _ips = new();
    private readonly ConcurrentDictionary<(byte Protocol, ushort Port), long[]> _ports = new();
    private readonly object _ipsGate = new();
    private readonly object _portsGate = new();

    public long TotalBytes;
    public long TotalPackets;

    public void Adicionar(uint source, uint destination, byte protocol, ushort sourcePort, ushort destinationPort, int length)
    {
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));

        Interlocked.Add(ref TotalBytes, length);
        Interlocked.Increment(ref TotalPackets);

        var origem = ObterEntradaIp(source);
        if (origem is not null)
        {
            Interlocked.Add(ref origem.BytesOut, length);
            Interlocked.Increment(ref origem.PacketsOut);
        }

        var destino = ObterEntradaIp(destination);
        if (destino is not null)
        {
            Interlocked.Add(ref destino.BytesIn, length);
            Interlocked.Increment(ref destino.PacketsIn);
        }

        if (protocol is 6 or 17)
        {
            ushort port = destinationPort < 49152 ? destinationPort : sourcePort;
            var chave = (protocol, port);
            long[]? contador;
            if (!_ports.TryGetValue(chave, out contador))
            {
                lock (_portsGate)
                {
                    if (!_ports.TryGetValue(chave, out contador)
                        && _ports.Count < LimiteDePortasAcompanhadas)
                    {
                        contador = _ports.GetOrAdd(chave, _ => new long[1]);
                    }
                }
            }

            if (contador is not null) Interlocked.Add(ref contador[0], length);
        }
    }

    public bool AdicionarQuadroEthernet(ReadOnlySpan<byte> quadro)
    {
        if (quadro.Length < 14) return false;

        int deslocamento = 14;
        ushort tipo = BinaryPrimitives.ReadUInt16BigEndian(quadro.Slice(12, 2));
        int tags = 0;
        while (tipo is 0x8100 or 0x88A8 or 0x9100)
        {
            if (++tags > 4 || quadro.Length < deslocamento + 4) return false;
            tipo = BinaryPrimitives.ReadUInt16BigEndian(quadro.Slice(deslocamento + 2, 2));
            deslocamento += 4;
        }

        if (tipo != 0x0800 || quadro.Length < deslocamento + 20) return false;
        ReadOnlySpan<byte> ip = quadro[deslocamento..];
        if ((ip[0] >> 4) != 4) return false;

        int tamanhoCabecalho = (ip[0] & 0x0F) * 4;
        if (tamanhoCabecalho < 20 || ip.Length < tamanhoCabecalho) return false;

        int tamanhoTotal = BinaryPrimitives.ReadUInt16BigEndian(ip.Slice(2, 2));
        if (tamanhoTotal < tamanhoCabecalho || tamanhoTotal > ip.Length) return false;

        byte protocolo = ip[9];
        uint origem = BinaryPrimitives.ReadUInt32BigEndian(ip.Slice(12, 4));
        uint destino = BinaryPrimitives.ReadUInt32BigEndian(ip.Slice(16, 4));
        ushort portaOrigem = 0;
        ushort portaDestino = 0;

        ushort fragmento = BinaryPrimitives.ReadUInt16BigEndian(ip.Slice(6, 2));
        bool primeiroFragmento = (fragmento & 0x1FFF) == 0;
        if (primeiroFragmento && (protocolo is 6 or 17) && tamanhoTotal >= tamanhoCabecalho + 4)
        {
            portaOrigem = BinaryPrimitives.ReadUInt16BigEndian(ip.Slice(tamanhoCabecalho, 2));
            portaDestino = BinaryPrimitives.ReadUInt16BigEndian(ip.Slice(tamanhoCabecalho + 2, 2));
        }

        Adicionar(origem, destino, protocolo, portaOrigem, portaDestino, tamanhoTotal);
        return true;
    }

    public void Limpar()
    {
        _ips.Clear();
        _ports.Clear();
        Interlocked.Exchange(ref TotalBytes, 0);
        Interlocked.Exchange(ref TotalPackets, 0);
    }

    private EntradaDeTrafego? ObterEntradaIp(uint endereco)
    {
        if (_ips.TryGetValue(endereco, out var existente)) return existente;
        lock (_ipsGate)
        {
            if (_ips.TryGetValue(endereco, out existente)) return existente;
            if (_ips.Count >= LimiteDeIpsAcompanhados) return null;
            return _ips.GetOrAdd(endereco, _ => new EntradaDeTrafego());
        }
    }

    public IReadOnlyList<TrafegoPorIp> ObterInstantaneo(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(seconds), "O intervalo deve ser um número positivo e finito.");

        var list = new List<TrafegoPorIp>(_ips.Count);
        foreach (var (ip, e) in _ips)
        {
            long bytesIn = Interlocked.Read(ref e.BytesIn);
            long bytesOut = Interlocked.Read(ref e.BytesOut);
            long total = bytesIn > long.MaxValue - bytesOut ? long.MaxValue : bytesIn + bytesOut;
            long anterior = Interlocked.Exchange(ref e.PreviousTotal, total);
            double rate = Math.Max(0, (total - anterior) * 8d / seconds);

            list.Add(new TrafegoPorIp(ip, bytesIn, bytesOut,
                Interlocked.Read(ref e.PacketsIn), Interlocked.Read(ref e.PacketsOut), rate));
        }
        return list;
    }

    public IReadOnlyList<TrafegoPorPorta> ObterPrincipaisPortas(int count) => _ports
        .Select(kv => new TrafegoPorPorta(
            kv.Key.Protocol == 6 ? "TCP" : "UDP",
            kv.Key.Port,
            NomesDeServicos.ObterNome(kv.Key.Port),
            Interlocked.Read(ref kv.Value[0])))
        .OrderByDescending(p => p.Bytes)
        .Take(count)
        .ToList();
}

public sealed class ResolvedorDeNomes
{
    private readonly record struct EntradaCacheDns(string? Nome, long ExpiraEm);

    private const int LimiteDeEntradas = 8192;
    private static readonly TimeSpan PrazoPositivo = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PrazoNegativo = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<IPAddress, EntradaCacheDns> _cache = new();
    private readonly ConcurrentDictionary<IPAddress, byte> _pendentes = new();
    private readonly SemaphoreSlim _limiteDeConsultas = new(6, 6);

    public string? TentarObterDoCache(IPAddress endereco)
    {
        if (!_cache.TryGetValue(endereco, out var entrada)) return null;
        if (entrada.ExpiraEm <= Stopwatch.GetTimestamp())
        {
            _cache.TryRemove(endereco, out _);
            return null;
        }
        return entrada.Nome;
    }

    public async Task<string?> ResolverAsync(IPAddress endereco)
    {
        if (TentarObterDoCache(endereco) is { } armazenado) return armazenado;
        if (_cache.TryGetValue(endereco, out var negativo) && negativo.ExpiraEm > Stopwatch.GetTimestamp()) return null;
        if (!_pendentes.TryAdd(endereco, 0)) return null;

        bool adquiriu = false;
        try
        {
            if (!_limiteDeConsultas.Wait(0)) return null;
            adquiriu = true;

            using var prazo = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
            var registro = await Dns.GetHostEntryAsync(endereco).WaitAsync(prazo.Token).ConfigureAwait(false);
            string nome = string.IsNullOrWhiteSpace(registro.HostName) ? string.Empty : registro.HostName;
            AdicionarAoCache(endereco, nome.Length == 0 ? null : nome, nome.Length == 0 ? PrazoNegativo : PrazoPositivo);
            return nome.Length == 0 ? null : nome;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ArgumentException)
        {
            AdicionarAoCache(endereco, null, PrazoNegativo);
            return null;
        }
        finally
        {
            if (adquiriu) _limiteDeConsultas.Release();
            _pendentes.TryRemove(endereco, out _);
        }
    }

    private void AdicionarAoCache(IPAddress endereco, string? nome, TimeSpan validade)
    {
        if (_cache.Count >= LimiteDeEntradas && !_cache.ContainsKey(endereco))
        {
            foreach (var chave in _cache.Keys.Take(256))
            {
                _cache.TryRemove(chave, out _);
                if (_cache.Count < LimiteDeEntradas * 3 / 4) break;
            }
        }

        long ticks = (long)(validade.TotalSeconds * Stopwatch.Frequency);
        _cache[endereco] = new EntradaCacheDns(nome, Stopwatch.GetTimestamp() + ticks);
    }
}
