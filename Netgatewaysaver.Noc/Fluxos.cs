using System.Buffers.Binary;
using System.Net;

namespace Netgatewaysaver.Noc;

internal sealed record Fluxo(string Formato, string Exportador, string Origem, string Destino, ulong PortaOrigem,
    ulong PortaDestino, ulong Protocolo, ulong Bytes, ulong? Pacotes, uint? Amostragem, DateTimeOffset Em);

internal sealed class DecodificadorDeFluxos
{
    private sealed record Modelo((int campo, int tamanho)[] Campos, int Total, DateTimeOffset Ate);
    private readonly Dictionary<(IPEndPoint, int, uint, int), Modelo> modelos = [];
    public int ConjuntosSemModelo { get; private set; }
    public int ModelosRecebidos { get; private set; }

    private static ushort U16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16BigEndian(b[o..]);
    private static uint U32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32BigEndian(b[o..]);
    private static ulong Numero(ReadOnlySpan<byte> b)
    {
        if (b.Length is < 1 or > 8) throw new InvalidDataException();
        ulong v = 0;
        foreach (var x in b) v = (v << 8) | x;
        return v;
    }
    public List<Fluxo> Ler(ReadOnlySpan<byte> b, IPEndPoint remoto, DateTimeOffset agora)
    {
        ConjuntosSemModelo = 0;
        ModelosRecebidos = 0;
        try { return Decodificar(b, remoto, agora); }
        catch (ArgumentOutOfRangeException e) { throw new InvalidDataException("Datagrama incompleto.", e); }
    }

    private List<Fluxo> Decodificar(ReadOnlySpan<byte> b, IPEndPoint remoto, DateTimeOffset agora)
    {
        List<Fluxo> lista = [];
        if (b.Length is < 16 or > 65507) throw new InvalidDataException();
        int versao = U16(b, 0);
        string fonte = remoto.Address.ToString();
        if (U32(b, 0) == 5) return Sflow(b, fonte, agora);
        if (versao == 5)
        {
            int n = U16(b, 2);
            if (n is < 1 or > 30 || b.Length != 24 + 48 * n) throw new InvalidDataException();
            uint amostra = (uint)U16(b, 22) & 16383;
            for (int i = 0; i < n; i++)
            {
                var f = b.Slice(24 + i * 48, 48);
                lista.Add(new("NetFlow v5", fonte, new IPAddress(f[..4]).ToString(), new IPAddress(f.Slice(4, 4)).ToString(),
                    U16(f, 32), U16(f, 34), f[38], U32(f, 20), U32(f, 16), amostra == 0 ? null : amostra, agora));
            }
            return lista;
        }
        if (versao is not (9 or 10) || versao == 10 && U16(b, 2) != b.Length) throw new InvalidDataException();
        int pos = versao == 9 ? 20 : 16;
        if (b.Length < pos) throw new InvalidDataException();
        uint dominio = U32(b, pos - 4);
        Dictionary<int, Modelo>? alteracoes = null;
        int conjuntos = 0;
        while (pos < b.Length)
        {
            if (b.Length - pos < 4) throw new InvalidDataException();
            int id = U16(b, pos), len = U16(b, pos + 2);
            if (++conjuntos > 128 || len < 4 || pos + len > b.Length) throw new InvalidDataException();
            var bloco = b.Slice(pos + 4, len - 4);
            pos += len;
            if (id == (versao == 9 ? 0 : 2))
            {
                while (bloco.Length >= 4)
                {
                    int codigo = U16(bloco, 0), n = U16(bloco, 2);
                    bloco = bloco[4..];
                    if (n == 0 && versao == 10) continue;
                    if (codigo < 256 || n is 0 or > 128 || bloco.Length < n * 4) throw new InvalidDataException();
                    var campos = new (int, int)[n];
                    int tamanho = 0;
                    for (int i = 0; i < n; i++)
                    {
                        int tipo = U16(bloco, 0), tam = U16(bloco, 2);
                        bool privado = versao == 10 && (tipo & 32768) != 0;
                        bloco = bloco[(privado ? 8 : 4)..];
                        if (tam is 0 or 65535) throw new InvalidDataException();
                        campos[i] = (privado ? -1 : tipo, tam);
                        tamanho += tam;
                    }
                    if (tamanho is < 1 or > 8192 || ++ModelosRecebidos > 256) throw new InvalidDataException();
                    alteracoes ??= [];
                    alteracoes[codigo] = new(campos, tamanho, agora.AddMinutes(20));
                }
                continue;
            }
            if (id < 256) continue;
            Modelo? m = null;
            if (alteracoes is not null) alteracoes.TryGetValue(id, out m);
            if (m is null) modelos.TryGetValue((remoto, versao, dominio, id), out m);
            if (m is null || agora >= m.Ate)
            {
                ConjuntosSemModelo++;
                continue;
            }
            int registros = 0;
            while (bloco.Length >= m.Total)
            {
                if (++registros > 1024 || lista.Count >= 1024) throw new InvalidDataException();
                string? src = null, dst = null;
                ulong? bytes = null, pkts = null, proto = null;
                ulong origem = 0, destino = 0;
                foreach (var (tipo, tam) in m.Campos)
                {
                    var v = bloco[..tam];
                    bloco = bloco[tam..];
                    switch (tipo)
                    {
                        case 1: bytes = Numero(v); break;
                        case 2: pkts = Numero(v); break;
                        case 4: proto = Numero(v); break;
                        case 7: origem = Numero(v); break;
                        case 11: destino = Numero(v); break;
                        case 8 when tam == 4: case 27 when tam == 16: src = new IPAddress(v).ToString(); break;
                        case 12 when tam == 4: case 28 when tam == 16: dst = new IPAddress(v).ToString(); break;
                    }
                }
                if (src != null && dst != null && src.Contains(':') == dst.Contains(':') && bytes.HasValue && proto.HasValue && proto <= 255 && origem <= 65535 && destino <= 65535)
                    lista.Add(new(versao == 9 ? "NetFlow v9" : "IPFIX", fonte, src, dst, origem, destino, proto.Value, bytes.Value, pkts, null, agora));
            }
            if (bloco.Length > 3 && (versao == 9 || bloco.ContainsAnyExcept((byte)0))) throw new InvalidDataException();
        }
        if (alteracoes is not null)
        {
            foreach (var (codigo, modelo) in alteracoes)
            {
                var chave = (remoto, versao, dominio, codigo);
                if (modelos.Count >= 512 && !modelos.ContainsKey(chave)) modelos.Remove(modelos.MinBy(x => x.Value.Ate).Key);
                modelos[chave] = modelo;
            }
        }
        return lista;
    }
    private static ReadOnlySpan<byte> Registro(ref ReadOnlySpan<byte> b, out uint tipo)
    {
        tipo = U32(b, 0);
        uint n = U32(b, 4);
        if (n > 65507) throw new InvalidDataException();
        var dados = b.Slice(8, (int)n);
        b = b[(8 + (((int)n + 3) & ~3))..];
        return dados;
    }
    private static List<Fluxo> Sflow(ReadOnlySpan<byte> b, string fonte, DateTimeOffset agora)
    {
        List<Fluxo> saida = [];
        int p = U32(b, 4) switch { 1 => 24, 2 => 36, _ => throw new InvalidDataException() };
        uint n = U32(b, p);
        if (n > 128) throw new InvalidDataException();
        b = b[(p + 4)..];
        for (int i = 0; i < n; i++)
        {
            var sample = Registro(ref b, out uint tipo);
            if (tipo is not (1 or 3)) continue;
            uint taxa = U32(sample, tipo == 1 ? 8 : 12);
            int offset = tipo == 1 ? 28 : 40;
            uint registros = U32(sample, offset);
            if (registros > 128) throw new InvalidDataException();
            sample = sample[(offset + 4)..];
            Fluxo? leitura = null;
            for (int j = 0; j < registros; j++)
            {
                var f = Registro(ref sample, out uint formato);
                if (saida.Count >= 1024) throw new InvalidDataException();
                if (formato is 3 or 4)
                {
                    int l = formato == 3 ? 4 : 16, k = 8 + 2 * l;
                    if (f.Length < k + 16) throw new InvalidDataException();
                    if (U32(f, k) > 65535 || U32(f, k + 4) > 65535 || U32(f, 4) > 255) throw new InvalidDataException();
                    leitura ??= new("sFlow v5", fonte, new IPAddress(f.Slice(8, l)).ToString(), new IPAddress(f.Slice(8 + l, l)).ToString(),
                        U32(f, k), U32(f, k + 4), U32(f, 4), U32(f, 0), 1, taxa, agora);
                }
                if (formato == 1) leitura = CabecalhoAmostrado(f, fonte, taxa, agora) ?? leitura;
            }
            if (leitura != null) saida.Add(leitura);
        }
        return saida;
    }

    private static Fluxo? CabecalhoAmostrado(ReadOnlySpan<byte> registro, string fonte, uint taxa, DateTimeOffset agora)
    {
        if (registro.Length < 16 || U32(registro, 12) > registro.Length - 16) throw new InvalidDataException();
        var ip = registro.Slice(16, (int)U32(registro, 12));
        uint formato = U32(registro, 0);
        if (formato == 1)
        {
            int t = 12;
            while (ip.Length >= t + 2 && U16(ip, t) is 0x8100 or 0x88a8) t += 4;
            if (ip.Length < t + 2) return null;
            formato = U16(ip, t) switch { 0x0800 => 11u, 0x86dd => 12u, _ => 0u };
            ip = ip[(t + 2)..];
        }
        int inicio, tamanho, transporte;
        byte protocolo;
        if (formato == 11)
        {
            if (ip.Length < 20 || ip[0] >> 4 != 4 || (U16(ip, 6) & 8191) != 0) return null;
            inicio = 12;
            tamanho = 4;
            transporte = (ip[0] & 15) * 4;
            if (transporte < 20 || transporte > ip.Length) return null;
            protocolo = ip[9];
        }
        else if (formato == 12)
        {
            if (ip.Length < 40 || ip[0] >> 4 != 6) return null;
            inicio = 8;
            tamanho = 16;
            protocolo = ip[6];
            transporte = 40;
            int extensoes = 0;
            while (protocolo is 0 or 43 or 44 or 60)
            {
                if (++extensoes > 8 || transporte + 8 > ip.Length) return null;
                if (protocolo == 44 && (U16(ip, transporte + 2) & 0xfff8) != 0) return null;
                int n = protocolo == 44 ? 8 : (ip[transporte + 1] + 1) * 8;
                protocolo = ip[transporte];
                transporte += n;
                if (transporte > ip.Length) return null;
            }
        }
        else return null;
        bool portas = protocolo is 6 or 17 && ip.Length >= transporte + 4;
        return new("sFlow v5", fonte, new IPAddress(ip.Slice(inicio, tamanho)).ToString(),
            new IPAddress(ip.Slice(inicio + tamanho, tamanho)).ToString(),
            portas ? U16(ip, transporte) : 0UL, portas ? U16(ip, transporte + 2) : 0UL,
            protocolo, U32(registro, 4), 1, taxa, agora);
    }
}
