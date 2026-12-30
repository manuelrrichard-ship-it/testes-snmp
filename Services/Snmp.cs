
using System.Net;
using System.Net.Sockets;
using System.Text;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class ExcecaoSnmp(string message) : Exception(message);

public enum TipoSnmp
{
    Null, Integer, Gauge, TimeTicks, Counter32, Counter64, OctetString, ObjectId, IpAddress,
    NoSuchObject, NoSuchInstance, EndOfMibView, Opaque, Other
}

public sealed record ValorSnmp(
    TipoSnmp Kind,
    long Signed = 0,
    ulong Unsigned = 0,
    byte[]? Bytes = null,
    string? Oid = null)
{
    public bool IsMissing => Kind is TipoSnmp.Null
        or TipoSnmp.NoSuchObject
        or TipoSnmp.NoSuchInstance
        or TipoSnmp.EndOfMibView;

    public ulong ComoUInt64() => Kind switch
    {
        TipoSnmp.Integer => Signed < 0 ? 0UL : (ulong)Signed,
        TipoSnmp.Gauge or TipoSnmp.TimeTicks or TipoSnmp.Counter32 or TipoSnmp.Counter64 => Unsigned,
        _ => 0UL
    };

    public long ComoInt64() => Kind == TipoSnmp.Integer
        ? Signed
        : (long)Math.Min(ComoUInt64(), (ulong)long.MaxValue);

    public string ComoTexto()
    {
        switch (Kind)
        {
            case TipoSnmp.OctetString:
            case TipoSnmp.Opaque:
                var b = Bytes ?? [];
                bool printable = b.All(x => x is >= 32 and <= 126 or 9 or 10 or 13);
                return printable
                    ? Encoding.ASCII.GetString(b).Trim('\0')
                    : string.Join(':', b.Select(x => x.ToString("x2")));

            case TipoSnmp.IpAddress:
                return Bytes is { Length: 4 } ip
                    ? new IPAddress(ip).ToString()
                    : "";

            case TipoSnmp.ObjectId:
                return Oid ?? "";

            case TipoSnmp.Integer:
                return Signed.ToString();

            case TipoSnmp.Gauge or TipoSnmp.TimeTicks or TipoSnmp.Counter32 or TipoSnmp.Counter64:
                return Unsigned.ToString();

            default:
                return "";
        }
    }
}

public sealed record VariavelSnmp(string Oid, ValorSnmp Value);

internal static class Ber
{
    public static byte[] CodificarComprimento(int n)
    {
        if (n < 0)
            throw new ExcecaoSnmp("Comprimento BER inválido.");

        if (n < 128)
            return [(byte)n];

        if (n < 256)
            return [0x81, (byte)n];

        if (n < 65536)
            return [0x82, (byte)(n >> 8), (byte)n];

        if (n <= 0xFFFFFF)
            return [0x83, (byte)(n >> 16), (byte)(n >> 8), (byte)n];

        throw new ExcecaoSnmp("Mensagem BER excede o limite suportado.");
    }

    public static byte[] CriarTlv(byte tag, byte[] content)
    {
        var length = CodificarComprimento(content.Length);
        var result = new byte[1 + length.Length + content.Length];

        result[0] = tag;
        length.CopyTo(result, 1);
        content.CopyTo(result, 1 + length.Length);

        return result;
    }

    public static byte[] Concatenar(params byte[][] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        int total = 0;
        foreach (byte[] part in parts)
        {
            ArgumentNullException.ThrowIfNull(part);
            try { total = checked(total + part.Length); }
            catch (OverflowException ex) { throw new ExcecaoSnmp($"Mensagem BER excede o limite suportado: {ex.Message}"); }
        }
        if (total > Array.MaxLength) throw new ExcecaoSnmp("Mensagem BER excede o tamanho máximo do array.");
        byte[] result = new byte[total];
        int offset = 0;
        foreach (byte[] part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }
        return result;
    }

    public static byte[] CodificarInteiro(long value)
    {
        var bytes = new List<byte>();
        long x = value;

        do
        {
            bytes.Insert(0, (byte)(x & 0xFF));
            x >>= 8;
        }
        while (!((x == 0 && (bytes[0] & 0x80) == 0) ||
                 (x == -1 && (bytes[0] & 0x80) != 0)));

        return CriarTlv(0x02, bytes.ToArray());
    }

    public static byte[] CodificarOid(string oid)
    {
        if (string.IsNullOrWhiteSpace(oid))
            throw new ExcecaoSnmp("OID vazio.");

        ulong[] parts;

        try
        {
            parts = oid.TrimStart('.')
                .Split('.', StringSplitOptions.None)
                .Select(part => ulong.Parse(
                    part,
                    System.Globalization.CultureInfo.InvariantCulture))
                .ToArray();
        }
        catch (FormatException)
        {
            throw new ExcecaoSnmp($"OID inválido: {oid}");
        }
        catch (OverflowException)
        {
            throw new ExcecaoSnmp($"OID excede o limite numérico: {oid}");
        }

        if (parts.Length < 2 ||
            parts[0] > 2 ||
            (parts[0] < 2 && parts[1] > 39))
            throw new ExcecaoSnmp($"OID inválido: {oid}");

        var bytes = new List<byte>();

        ulong primeiroSubidentificador;

        try
        {
            primeiroSubidentificador = checked(parts[0] * 40 + parts[1]);
        }
        catch (OverflowException)
        {
            throw new ExcecaoSnmp($"OID excede o limite numérico: {oid}");
        }

        CodificarBase128(bytes, primeiroSubidentificador);

        for (int i = 2; i < parts.Length; i++)
            CodificarBase128(bytes, parts[i]);

        return CriarTlv(0x06, bytes.ToArray());
    }

    private static void CodificarBase128(List<byte> output, ulong value)
    {
        var stack = new Stack<byte>();

        stack.Push((byte)(value & 0x7F));
        value >>= 7;

        while (value > 0)
        {
            stack.Push((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        output.AddRange(stack);
    }

    public static (byte Tag, int Start, int Length) LerCabecalho(
        byte[] d,
        ref int p)
    {
        if (p < 0 || p > d.Length - 2)
            throw new ExcecaoSnmp("Mensagem SNMP truncada.");

        byte tag = d[p++];
        int length = d[p++];

        if ((length & 0x80) != 0)
        {
            int quantidadeBytes = length & 0x7F;

            if (quantidadeBytes is 0 or > 4 ||
                p > d.Length - quantidadeBytes)
                throw new ExcecaoSnmp("Comprimento BER inválido.");

            long comprimentoCalculado = 0;

            for (int i = 0; i < quantidadeBytes; i++)
                comprimentoCalculado =
                    (comprimentoCalculado << 8) | d[p++];

            if (comprimentoCalculado > int.MaxValue)
                throw new ExcecaoSnmp("Comprimento BER excede o limite suportado.");

            length = (int)comprimentoCalculado;
        }

        if (length < 0 || (long)p + length > d.Length)
            throw new ExcecaoSnmp("Mensagem SNMP truncada.");

        return (tag, p, length);
    }

    public static long DecodificarInteiroComSinal(byte[] d, int start, int length)
    {
        if (length is < 1 or > sizeof(long) ||
            start < 0 ||
            (long)start + length > d.Length)
            throw new ExcecaoSnmp("INTEGER BER inválido.");

        long value = (d[start] & 0x80) != 0 ? -1 : 0;

        for (int i = 0; i < length; i++)
            value = (value << 8) | d[start + i];

        return value;
    }

    public static ulong DecodificarInteiroSemSinal(byte[] d, int start, int length)
    {
        if (start < 0 || length < 1 ||
            (long)start + length > d.Length)
            throw new ExcecaoSnmp("INTEGER sem sinal BER inválido.");

        if (length == sizeof(ulong) + 1 && d[start] == 0)
        {
            start++;
            length--;
        }

        if (length > sizeof(ulong))
            throw new ExcecaoSnmp("INTEGER sem sinal BER excede 64 bits.");

        ulong value = 0;

        for (int i = 0; i < length; i++)
            value = (value << 8) | d[start + i];

        return value;
    }

    public static string DecodificarOid(byte[] d, int start, int length)
    {
        if (start < 0 || length < 1 ||
            (long)start + length > d.Length)
            throw new ExcecaoSnmp("OID BER inválido.");

        var sb = new StringBuilder();
        ulong value = 0;
        bool first = true;

        for (int i = 0; i < length; i++)
        {
            if (value > (ulong.MaxValue >> 7))
                throw new ExcecaoSnmp("Subidentificador OID excede 64 bits.");

            value = (value << 7) | (d[start + i] & 0x7FUL);

            if ((d[start + i] & 0x80) != 0)
                continue;

            if (first)
            {
                ulong a = value < 40 ? 0UL : value < 80 ? 1UL : 2UL;

                sb.Append(a)
                    .Append('.')
                    .Append(value - a * 40);

                first = false;
            }
            else
            {
                sb.Append('.').Append(value);
            }

            value = 0;
        }

        if ((d[start + length - 1] & 0x80) != 0 || first)
            throw new ExcecaoSnmp("OID BER incompleto.");

        return sb.ToString();
    }

    public static ValorSnmp DecodificarValor(
        byte tag,
        byte[] d,
        int start,
        int length) => tag switch
        {
            0x02 => new ValorSnmp(
                TipoSnmp.Integer,
                Signed: DecodificarInteiroComSinal(d, start, length)),

            0x04 => new ValorSnmp(
                TipoSnmp.OctetString,
                Bytes: d.AsSpan(start, length).ToArray()),

            0x05 => new ValorSnmp(TipoSnmp.Null),

            0x06 => new ValorSnmp(
                TipoSnmp.ObjectId,
                Oid: DecodificarOid(d, start, length)),

            0x40 => new ValorSnmp(
                TipoSnmp.IpAddress,
                Bytes: d.AsSpan(start, length).ToArray()),

            0x41 => new ValorSnmp(
                TipoSnmp.Counter32,
                Unsigned: DecodificarInteiroSemSinal(d, start, length)),

            0x42 => new ValorSnmp(
                TipoSnmp.Gauge,
                Unsigned: DecodificarInteiroSemSinal(d, start, length)),

            0x43 => new ValorSnmp(
                TipoSnmp.TimeTicks,
                Unsigned: DecodificarInteiroSemSinal(d, start, length)),

            0x44 => new ValorSnmp(
                TipoSnmp.Opaque,
                Bytes: d.AsSpan(start, length).ToArray()),

            0x46 => new ValorSnmp(
                TipoSnmp.Counter64,
                Unsigned: DecodificarInteiroSemSinal(d, start, length)),

            0x80 => new ValorSnmp(TipoSnmp.NoSuchObject),
            0x81 => new ValorSnmp(TipoSnmp.NoSuchInstance),
            0x82 => new ValorSnmp(TipoSnmp.EndOfMibView),

            _ => new ValorSnmp(
                TipoSnmp.Other,
                Bytes: d.AsSpan(start, length).ToArray())
        };
}

public sealed class ClienteSnmp
{
    private const byte Get = 0xA0;
    private const byte GetNext = 0xA1;
    private const byte Response = 0xA2;
    private const byte GetBulk = 0xA5;

    private static readonly byte[] NullValue = [0x05, 0x00];

    private static int _requestId =
        Random.Shared.Next(1, int.MaxValue / 2);

    private readonly ClienteSnmpV3 _v3 = new();

    public Task<IReadOnlyList<VariavelSnmp>> ConsultarAsync(
        IPEndPoint endpoint, DispositivoInventariado device, IEnumerable<string> oids,
        CancellationToken ct, int timeoutMs = 2000)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (device.SnmpVersion == 3)
            return _v3.ConsultarAsync(endpoint, ObterCredenciais(device), oids, ct, timeoutMs);
        return ConsultarAsync(endpoint, device.SnmpVersion, device.Community, oids, ct, timeoutMs);
    }

    public Task<List<VariavelSnmp>> PercorrerAsync(
        IPEndPoint endpoint, DispositivoInventariado device, string rootOid,
        CancellationToken ct, int maxItems = 4000)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (device.SnmpVersion == 3)
            return _v3.PercorrerAsync(endpoint, ObterCredenciais(device), rootOid, ct, maxItems);
        return PercorrerAsync(endpoint, device.SnmpVersion, device.Community, rootOid, ct, maxItems: maxItems);
    }

    private static CredenciaisSnmpV3 ObterCredenciais(DispositivoInventariado device) => new(
        device.SnmpV3UserName, device.SnmpV3AuthenticationPassword, device.SnmpV3PrivacyPassword);

    public async Task<IReadOnlyList<VariavelSnmp>> ConsultarAsync(
        IPEndPoint endpoint,
        int version,
        string community,
        IEnumerable<string> oids,
        CancellationToken ct,
        int timeoutMs = 2000)
    {
        var (status, index, vars) = await ExchangeAsync(
            endpoint, version, community, Get,
            0, 0, oids, ct, timeoutMs);

        if (status != 0)
            throw new ExcecaoSnmp(
                $"O equipamento respondeu com erro SNMP {status} no item {index}.");

        return vars;
    }

    public async Task<List<VariavelSnmp>> PercorrerAsync(
        IPEndPoint endpoint,
        int version,
        string community,
        string rootOid,
        CancellationToken ct,
        int timeoutMs = 2500,
        int maxItems = 4000)
    {
        if (maxItems <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxItems));

        if (version is not (0 or 1))
            throw new ExcecaoSnmp("Versão SNMP inválida.");

        _ = Ber.CodificarOid(rootOid);

        var result = new List<VariavelSnmp>();
        string current = rootOid.TrimStart('.');
        string prefix = current + ".";

        while (result.Count < maxItems)
        {
            var (status, index, vars) = version == 0
                ? await ExchangeAsync(
                    endpoint, 0, community, GetNext,
                    0, 0, [current], ct, timeoutMs)
                : await ExchangeAsync(
                    endpoint, 1, community, GetBulk,
                    0, 20, [current], ct, timeoutMs);

            if (status == 2 && version == 0)
                break;

            if (status != 0)
                throw new ExcecaoSnmp(
                    $"O equipamento respondeu com erro SNMP {status} no item {index}.");

            bool progressed = false;

            foreach (var v in vars)
            {
                if (v.Value.Kind == TipoSnmp.EndOfMibView ||
                    !v.Oid.StartsWith(prefix, StringComparison.Ordinal))
                    return result;

                if (CompararOids(v.Oid, current) <= 0)
                    return result;

                result.Add(v);
                current = v.Oid;
                progressed = true;

                if (result.Count >= maxItems)
                    break;
            }

            if (!progressed)
                break;
        }

        return result;
    }

    public static int CompararOids(string a, string b)
    {
        var pa = a.Split('.');
        var pb = b.Split('.');

        for (int i = 0; i < Math.Min(pa.Length, pb.Length); i++)
        {
            int c = ulong.Parse(
                pa[i],
                System.Globalization.CultureInfo.InvariantCulture)
                .CompareTo(ulong.Parse(
                    pb[i],
                    System.Globalization.CultureInfo.InvariantCulture));

            if (c != 0)
                return c;
        }

        return pa.Length.CompareTo(pb.Length);
    }

    private static byte[] ConstruirMensagem(
        int version,
        string community,
        byte pduTag,
        int requestId,
        int a,
        int b,
        IEnumerable<string> oids)
    {
        var bindings = new List<byte>();

        foreach (var oid in oids)
        {
            bindings.AddRange(
                Ber.CriarTlv(0x30,
                    Ber.Concatenar(Ber.CodificarOid(oid), NullValue)));
        }

        var pdu = Ber.CriarTlv(
            pduTag,
            Ber.Concatenar(
                Ber.CodificarInteiro(requestId),
                Ber.CodificarInteiro(a),
                Ber.CodificarInteiro(b),
                Ber.CriarTlv(0x30, bindings.ToArray())));

        return Ber.CriarTlv(
            0x30,
            Ber.Concatenar(
                Ber.CodificarInteiro(version),
                Ber.CriarTlv(0x04, Encoding.UTF8.GetBytes(community)),
                pdu));
    }

    private static (
        int Version,
        byte[] Community,
        int RequestId,
        int Status,
        int Index,
        List<VariavelSnmp> Vars
    ) InterpretarResposta(byte[] d)
    {
        int p = 0;

        var mensagem = Ber.LerCabecalho(d, ref p);

        if (mensagem.Tag != 0x30 ||
            mensagem.Start + mensagem.Length != d.Length)
            throw new ExcecaoSnmp("Sequência SNMP inválida.");

        int fimMensagem = mensagem.Start + mensagem.Length;
        p = mensagem.Start;

        var versao = Ber.LerCabecalho(d, ref p);

        if (versao.Tag != 0x02 ||
            versao.Start + versao.Length > fimMensagem)
            throw new ExcecaoSnmp("Campo de versão SNMP inválido.");

        int numeroVersao = checked(
            (int)Ber.DecodificarInteiroComSinal(d, versao.Start, versao.Length));

        p = versao.Start + versao.Length;

        var comunidade = Ber.LerCabecalho(d, ref p);

        if (comunidade.Tag != 0x04 ||
            comunidade.Start + comunidade.Length > fimMensagem)
            throw new ExcecaoSnmp("Campo de comunidade SNMP inválido.");

        byte[] bytesComunidade = d.AsSpan(
            comunidade.Start,
            comunidade.Length).ToArray();

        p = comunidade.Start + comunidade.Length;

        var pdu = Ber.LerCabecalho(d, ref p);

        if (pdu.Tag != Response ||
            pdu.Start + pdu.Length != fimMensagem)
            throw new ExcecaoSnmp(
                "PDU de resposta SNMP inesperada ou malformada.");

        int fimPdu = pdu.Start + pdu.Length;
        p = pdu.Start;

        var id = Ber.LerCabecalho(d, ref p);

        if (id.Tag != 0x02 ||
            id.Start + id.Length > fimPdu)
            throw new ExcecaoSnmp("Request ID SNMP inválido.");

        int requestId = checked(
            (int)Ber.DecodificarInteiroComSinal(d, id.Start, id.Length));

        p = id.Start + id.Length;

        var status = Ber.LerCabecalho(d, ref p);

        if (status.Tag != 0x02 ||
            status.Start + status.Length > fimPdu)
            throw new ExcecaoSnmp("Error-status SNMP inválido.");

        int errorStatus = checked(
            (int)Ber.DecodificarInteiroComSinal(d, status.Start, status.Length));

        p = status.Start + status.Length;

        var index = Ber.LerCabecalho(d, ref p);

        if (index.Tag != 0x02 ||
            index.Start + index.Length > fimPdu)
            throw new ExcecaoSnmp("Error-index SNMP inválido.");

        int errorIndex = checked(
            (int)Ber.DecodificarInteiroComSinal(d, index.Start, index.Length));

        p = index.Start + index.Length;

        var lista = Ber.LerCabecalho(d, ref p);

        if (lista.Tag != 0x30 ||
            lista.Start + lista.Length != fimPdu)
            throw new ExcecaoSnmp("Lista de varbinds SNMP inválida.");

        int fimLista = lista.Start + lista.Length;
        p = lista.Start;

        var variaveis = new List<VariavelSnmp>();

        while (p < fimLista)
        {
            var binding = Ber.LerCabecalho(d, ref p);

            if (binding.Tag != 0x30 ||
                binding.Start + binding.Length > fimLista)
                throw new ExcecaoSnmp("Varbind SNMP inválido.");

            int fimBinding = binding.Start + binding.Length;
            p = binding.Start;

            var oid = Ber.LerCabecalho(d, ref p);

            if (oid.Tag != 0x06 ||
                oid.Start + oid.Length > fimBinding)
                throw new ExcecaoSnmp("OID SNMP inválido na resposta.");

            string oidTexto = Ber.DecodificarOid(
                d, oid.Start, oid.Length);

            p = oid.Start + oid.Length;

            var valor = Ber.LerCabecalho(d, ref p);

            if (valor.Start + valor.Length != fimBinding)
                throw new ExcecaoSnmp("Valor SNMP excede o varbind.");

            variaveis.Add(
                new VariavelSnmp(
                    oidTexto,
                    Ber.DecodificarValor(
                        valor.Tag,
                        d,
                        valor.Start,
                        valor.Length)));

            p = fimBinding;
        }

        if (p != fimLista || p != fimPdu)
            throw new ExcecaoSnmp(
                "Comprimento interno da resposta SNMP inconsistente.");

        return (
            numeroVersao,
            bytesComunidade,
            requestId,
            errorStatus,
            errorIndex,
            variaveis);
    }

    private static async Task<(
        int Status,
        int Index,
        List<VariavelSnmp> Vars
    )> ExchangeAsync(
        IPEndPoint endpoint,
        int version,
        string community,
        byte pduTag,
        int a,
        int b,
        IEnumerable<string> oids,
        CancellationToken ct,
        int timeoutMs)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(oids);

        if (version is not (0 or 1))
            throw new ExcecaoSnmp(
                "Versão SNMP inválida. Use 0 para v1 ou 1 para v2c.");

        if (string.IsNullOrEmpty(community) ||
            Encoding.UTF8.GetByteCount(community) > 255)
            throw new ExcecaoSnmp(
                "A comunidade SNMP deve conter de 1 a 255 bytes.");

        if (endpoint.Port is < 1 or > 65535)
            throw new ExcecaoSnmp("Porta SNMP inválida.");

        if (timeoutMs is < 100 or > 30000)
            throw new ExcecaoSnmp(
                "Timeout SNMP deve ficar entre 100 e 30000 ms.");

        string[] listaOids = oids.ToArray();

        if (listaOids.Length == 0 || listaOids.Length > 64)
            throw new ExcecaoSnmp(
                "A consulta SNMP deve conter de 1 a 64 OIDs.");

        foreach (string oid in listaOids)
            _ = Ber.CodificarOid(oid);

        int id = Interlocked.Increment(ref _requestId);

        byte[] request = ConstruirMensagem(
            version,
            community,
            pduTag,
            id,
            a,
            b,
            listaOids);

        byte[] comunidadeEsperada =
            Encoding.UTF8.GetBytes(community);

        using var udp = new UdpClient(endpoint.AddressFamily);
        udp.Connect(endpoint);

        for (int attempt = 0; attempt < 2; attempt++)
        {
            await udp.SendAsync(request, ct);

            using var cts =
                CancellationTokenSource.CreateLinkedTokenSource(ct);

            cts.CancelAfter(timeoutMs);

            try
            {
                while (true)
                {
                    var datagram = await udp.ReceiveAsync(cts.Token);

                    var parsed = InterpretarResposta(datagram.Buffer);

                    if (parsed.RequestId != id)
                        continue;

                    if (parsed.Version != version)
                        continue;

                    if (!parsed.Community.AsSpan()
                        .SequenceEqual(comunidadeEsperada))
                        continue;

                    return (
                        parsed.Status,
                        parsed.Index,
                        parsed.Vars);
                }
            }
            catch (ExcecaoSnmp)
            {

            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {

            }
        }

        throw new ExcecaoSnmp(
            "Sem resposta SNMP (tempo esgotado). Verifique IP, porta, comunidade, versão e ACLs.");
    }
}
