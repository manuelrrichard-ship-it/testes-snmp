using System.Diagnostics;
using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Services.Eventos;

public sealed class MotorDeSegurancaSnmpV3 : IDisposable, IAsyncDisposable
{
    private readonly byte[] engineId;
    private readonly long inicioRelogio;
    private FileStream? travaDeInstancia;

    private MotorDeSegurancaSnmpV3(byte[] engineId, int engineBoots, FileStream travaDeInstancia)
    {
        this.engineId = engineId;
        EngineBoots = engineBoots;
        this.travaDeInstancia = travaDeInstancia;
        inicioRelogio = Stopwatch.GetTimestamp();
    }

    public int EngineBoots { get; }
    public int EngineTime => (int)Math.Clamp(Stopwatch.GetElapsedTime(inicioRelogio).TotalSeconds, 0, int.MaxValue);
    public byte[] EngineId => engineId.ToArray();
    public string EngineIdHex => Convert.ToHexString(engineId);

    public static async Task<MotorDeSegurancaSnmpV3> InicializarAsync(string caminhoEstado, uint numeroEnterpriseDaOrganizacao,
        CancellationToken cancellationToken = default)
    {
        if (numeroEnterpriseDaOrganizacao is 0 or > 0x7FFFFFFF)
            throw new ArgumentOutOfRangeException(nameof(numeroEnterpriseDaOrganizacao), "Informe o PEN atribuído à organização que opera este motor SNMP.");
        if (string.IsNullOrWhiteSpace(caminhoEstado)) throw new ArgumentException("Caminho do estado SNMPv3 obrigatório.", nameof(caminhoEstado));
        string caminho = Path.GetFullPath(caminhoEstado);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        FileStream trava = new(caminho + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.Asynchronous | FileOptions.WriteThrough);
        try
        {
            EstadoPersistidoDoMotorSnmpV3? anterior = null;
            if (File.Exists(caminho))
            {
                var informacaoEstado = new FileInfo(caminho);
                if (informacaoEstado.Length > 4096) throw new InvalidDataException("Estado persistente SNMPv3 excede 4 KiB.");
                try
                {
                    await using var leitura = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    anterior = await JsonSerializer.DeserializeAsync<EstadoPersistidoDoMotorSnmpV3>(leitura, cancellationToken: cancellationToken).ConfigureAwait(false);
                }
                catch (JsonException) { throw new InvalidDataException("Estado persistente SNMPv3 corrompido; inicialização interrompida para não reutilizar engineID/boots."); }
            }

            byte[] id;
            int boots;
            if (File.Exists(caminho))
            {
                if (anterior is null || anterior.EngineBoots is < 1 or >= int.MaxValue
                    || !TentarDecodificarEngineId(anterior.EngineIdHex, out var idAnterior)
                    || (BinaryPrimitives.ReadUInt32BigEndian(idAnterior.AsSpan(0, 4)) & 0x7FFFFFFF) != numeroEnterpriseDaOrganizacao)
                    throw new InvalidDataException("Estado persistente SNMPv3 inválido; não foi gerado um novo engineID automaticamente.");
                id = idAnterior;
                boots = anterior.EngineBoots + 1;
            }
            else
            {
                id = new byte[13];
                BinaryPrimitives.WriteUInt32BigEndian(id.AsSpan(0, 4), numeroEnterpriseDaOrganizacao | 0x80000000);
                id[4] = 0x05;
                RandomNumberGenerator.Fill(id.AsSpan(5));
                boots = 1;
            }

            string temporario = caminho + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                await using (var escrita = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await JsonSerializer.SerializeAsync(escrita, new EstadoPersistidoDoMotorSnmpV3(Convert.ToHexString(id), boots), cancellationToken: cancellationToken).ConfigureAwait(false);
                    await escrita.FlushAsync(cancellationToken).ConfigureAwait(false);
                    escrita.Flush(true);
                }
                File.Move(temporario, caminho, true);
            }
            finally { if (File.Exists(temporario)) File.Delete(temporario); }
            return new MotorDeSegurancaSnmpV3(id, boots, trava);
        }
        catch
        {
            await trava.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public bool EngineIdCorresponde(string? hexadecimal) =>
        TentarDecodificarEngineId(hexadecimal, out var recebido) && CryptographicOperations.FixedTimeEquals(engineId, recebido);

    public void Dispose()
    {
        Interlocked.Exchange(ref travaDeInstancia, null)?.Dispose();
        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        var trava = Interlocked.Exchange(ref travaDeInstancia, null);
        if (trava is not null) await trava.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    public static bool TentarDecodificarEngineId(string? hexadecimal, out byte[] engineId)
    {
        engineId = [];
        if (string.IsNullOrWhiteSpace(hexadecimal) || hexadecimal.Length is < 12 or > 64 || hexadecimal.Length % 2 != 0) return false;
        try { engineId = Convert.FromHexString(hexadecimal); }
        catch (FormatException) { return false; }
        if (engineId.Length is < 6 or > 32 || (engineId[0] & 0x80) == 0) return false;
        uint enterprise = BinaryPrimitives.ReadUInt32BigEndian(engineId.AsSpan(0, 4)) & 0x7FFFFFFF;
        if (enterprise == 0) return false;
        byte formato = engineId[4];
        ReadOnlySpan<byte> identificador = engineId.AsSpan(5);
        return formato switch
        {
            1 => identificador.Length == 4 && EnderecoIpv4Permitido(identificador),
            2 => identificador.Length == 16 && EnderecoIpv6Permitido(identificador),
            3 => identificador.Length == 6 && EnderecoMacPermitido(identificador),
            4 => identificador.Length is >= 1 and <= 27 && TextoEngineIdValido(identificador),
            5 => identificador.Length is >= 1 and <= 27,
            >= 128 => identificador.Length is >= 1 and <= 27,
            _ => false
        };
    }

    private static bool EnderecoIpv4Permitido(ReadOnlySpan<byte> bytes)
    {
        var endereco = new IPAddress(bytes);
        return !endereco.Equals(IPAddress.Any) && !IPAddress.IsLoopback(endereco)
            && bytes[0] is not 0 and not 127 and < 224
            && !(bytes[0] == 169 && bytes[1] == 254)
            && !(bytes[0] == 255 && bytes[1] == 255 && bytes[2] == 255 && bytes[3] == 255);
    }

    private static bool EnderecoIpv6Permitido(ReadOnlySpan<byte> bytes)
    {
        var endereco = new IPAddress(bytes);
        return !endereco.Equals(IPAddress.IPv6Any) && !IPAddress.IsLoopback(endereco)
            && bytes[0] != 0xFF && !endereco.IsIPv4MappedToIPv6;
    }

    private static bool EnderecoMacPermitido(ReadOnlySpan<byte> bytes)
    {
        if ((bytes[0] & 0x01) != 0) return false;
        bool possuiByteNaoNulo = false;
        bool broadcast = true;
        foreach (byte valor in bytes)
        {
            possuiByteNaoNulo |= valor != 0;
            broadcast &= valor == 0xFF;
        }
        return possuiByteNaoNulo && !broadcast;
    }

    private static bool TextoEngineIdValido(ReadOnlySpan<byte> bytes)
    {
        foreach (byte valor in bytes)
            if (valor is < 0x20 or > 0x7E) return false;
        return true;
    }


}

public sealed record EstadoPersistidoDoMotorSnmpV3(string EngineIdHex, int EngineBoots);
