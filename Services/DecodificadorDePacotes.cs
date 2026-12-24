using System.Buffers.Binary;
using System.Net;
using System.Text;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public static class DecodificadorDePacotes
{
    private sealed class CamposDoPacote
    {
        public readonly List<CampoDePacote> Items = [];

        public void AdicionarCampo(string layer, string name, string value, int offset, int length) =>
            Items.Add(new CampoDePacote(layer, name, value, offset, length));
    }

    public static IReadOnlyList<CampoDePacote> Decodificar(byte[] d)
    {
        var f = new CamposDoPacote();
        try
        {
            DecodificarEthernet(d, f);
        }
        catch (Exception)
        {
            f.AdicionarCampo("Aviso", "Quadro", "Truncado ou malformado: o restante não pôde ser interpretado.", 0, d.Length);
        }
        return f.Items;
    }

    public static string GerarDumpHexadecimal(byte[] d)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < d.Length; i += 16)
        {
            int n = Math.Min(16, d.Length - i);
            sb.Append($"{i:X4}  ");
            for (int j = 0; j < 16; j++)
            {
                sb.Append(j < n ? d[i + j].ToString("X2") : "  ").Append(' ');
                if (j == 7) sb.Append(' ');
            }
            sb.Append(" |").Append(DecodificarAscii(d, i, n)).Append('|').AppendLine();
        }
        return sb.ToString();
    }

    private static int LerUInt16(byte[] d, int o) => BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(o, 2));
    private static uint LerUInt32(byte[] d, int o) => BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(o, 4));

    private static string FormatarEnderecoMac(byte[] d, int o) =>
        $"{d[o]:X2}:{d[o + 1]:X2}:{d[o + 2]:X2}:{d[o + 3]:X2}:{d[o + 4]:X2}:{d[o + 5]:X2}";

    private static string FormatarIpv4(byte[] d, int o) => $"{d[o]}.{d[o + 1]}.{d[o + 2]}.{d[o + 3]}";
    private static string FormatarIpv6(byte[] d, int o) => new IPAddress(d.AsSpan(o, 16)).ToString();

    private static string FormatarHexadecimal(byte[] d, int o, int n) =>
        string.Join(' ', Enumerable.Range(0, Math.Max(0, n)).Select(i => d[o + i].ToString("X2")));

    private static string DecodificarAscii(byte[] d, int o, int n)
    {
        Span<char> chars = n <= 128 ? stackalloc char[n] : new char[n];
        for (int i = 0; i < n; i++)
        {
            byte value = d[o + i];
            chars[i] = value is >= 32 and < 127 ? (char)value : '.';
        }
        return new string(chars);
    }

    private static string DecodificarTexto(byte[] d, int o, int n) =>
        Encoding.ASCII.GetString(d, o, n).Trim('\0', ' ', '\r', '\n');

    private static string FormatarBandeiras(params (bool On, string Name)[] items)
    {
        var on = items.Where(i => i.On).Select(i => i.Name).ToArray();
        return on.Length == 0 ? "nenhuma" : string.Join(", ", on);
    }

    private static string FormatarPorta(int port)
    {
        string? name = port switch
        {
            20 or 21 => "FTP", 22 => "SSH", 23 => "Telnet", 25 => "SMTP", 53 => "DNS", 67 or 68 => "DHCP",
            69 => "TFTP", 80 => "HTTP", 110 => "POP3", 123 => "NTP", 143 => "IMAP", 161 or 162 => "SNMP",
            179 => "BGP", 389 => "LDAP", 443 => "HTTPS", 445 => "SMB", 514 => "Syslog", 520 => "RIP",
            830 => "NETCONF", 1985 => "HSRP", 3389 => "RDP", 5353 => "mDNS", 5355 => "LLMNR",
            8080 => "HTTP-alt", 8443 => "HTTPS-alt",
            _ => null
        };
        return name is null ? port.ToString() : $"{port} ({name})";
    }

    private static string ObterObservacaoMac(byte[] d, int o)
    {
        string m = FormatarEnderecoMac(d, o);
        string? note = m switch
        {
            "FF:FF:FF:FF:FF:FF" => "broadcast",
            "01:00:0C:CC:CC:CC" => "multicast Cisco (CDP, VTP, DTP, UDLD)",
            "01:00:0C:CC:CC:CD" => "multicast Cisco (PVST+)",
            "01:80:C2:00:00:00" => "multicast STP",
            "01:80:C2:00:00:0E" => "multicast LLDP",
            "01:80:C2:00:00:02" => "multicast Slow Protocols (LACP)",
            _ when m.StartsWith("01:00:5E", StringComparison.Ordinal) => "multicast IPv4",
            _ when m.StartsWith("33:33", StringComparison.Ordinal) => "multicast IPv6",
            _ when (d[o] & 1) != 0 => "multicast",
            _ => null
        };
        return note is null ? "" : $"  ({note})";
    }

    private static string NomeDoProtocoloIp(int p) => p switch
    {
        1 => "ICMP", 2 => "IGMP", 6 => "TCP", 17 => "UDP", 41 => "IPv6 encapsulado", 47 => "GRE", 50 => "ESP",
        51 => "AH", 58 => "ICMPv6", 88 => "EIGRP", 89 => "OSPF", 103 => "PIM", 112 => "VRRP", 132 => "SCTP",
        _ => "outro"
    };

    private static void DecodificarCarga(byte[] d, int start, int end, CamposDoPacote f)
    {
        end = Math.Min(end, d.Length);
        if (end <= start) return;

        int length = end - start;
        f.AdicionarCampo("Dados", "Carga útil", $"{length} bytes", start, length);

        int preview = Math.Min(length, 48);
        int printable = 0;
        for (int i = start; i < start + preview; i++)
            if (d[i] is >= 32 and < 127 or 9 or 10 or 13) printable++;
        if (printable * 100 >= preview * 70)
            f.AdicionarCampo("Dados", "Prévia (ASCII)", DecodificarAscii(d, start, preview), start, preview);
    }

    private static void DecodificarEthernet(byte[] d, CamposDoPacote f)
    {
        const string L = "Ethernet";
        f.AdicionarCampo(L, "Destino (MAC)", FormatarEnderecoMac(d, 0) + ObterObservacaoMac(d, 0), 0, 6);
        f.AdicionarCampo(L, "Origem (MAC)", $"{FormatarEnderecoMac(d, 6)}  (OUI {FormatarEnderecoMac(d, 6)[..8]})", 6, 6);

        int o = 12;
        int type = LerUInt16(d, o);
        while (type is 0x8100 or 0x88A8)
        {
            int tci = LerUInt16(d, o + 2);
            f.AdicionarCampo("VLAN 802.1Q", "TPID", $"0x{type:X4}", o, 2);
            f.AdicionarCampo("VLAN 802.1Q", "Prioridade (PCP)", (tci >> 13).ToString(), o + 2, 2);
            f.AdicionarCampo("VLAN 802.1Q", "DEI", ((tci >> 12) & 1).ToString(), o + 2, 2);
            f.AdicionarCampo("VLAN 802.1Q", "VLAN ID", (tci & 0x0FFF).ToString(), o + 2, 2);
            o += 4;
            type = LerUInt16(d, o);
        }

        if (type <= 1500)
        {
            f.AdicionarCampo(L, "Comprimento (802.3)", $"{type} bytes", o, 2);
            DecodificarLlc(d, o + 2, f);
            return;
        }

        string name = type switch
        {
            0x0800 => "IPv4", 0x0806 => "ARP", 0x86DD => "IPv6", 0x88CC => "LLDP", 0x8809 => "Slow Protocols",
            0x9000 => "Loopback", 0x8863 or 0x8864 => "PPPoE", 0x8847 or 0x8848 => "MPLS", _ => "desconhecido"
        };
        f.AdicionarCampo(L, "EtherType", $"0x{type:X4} ({name})", o, 2);

        int p = o + 2;
        switch (type)
        {
            case 0x0806: DecodificarArp(d, p, f); break;
            case 0x0800: DecodificarIpv4(d, p, f); break;
            case 0x86DD: DecodificarIpv6(d, p, f); break;
            case 0x88CC: DecodificarLldp(d, p, f); break;
            case 0x8809:
                f.AdicionarCampo("Slow Protocols", "Subtipo", $"{d[p]} ({(d[p] == 1 ? "LACP" : d[p] == 2 ? "Marker" : d[p] == 3 ? "OAM" : "outro")})", p, 1);
                DecodificarCarga(d, p + 1, d.Length, f);
                break;
            default: DecodificarCarga(d, p, d.Length, f); break;
        }
    }

    private static void DecodificarArp(byte[] d, int p, CamposDoPacote f)
    {
        const string L = "ARP";
        int op = LerUInt16(d, p + 6);
        f.AdicionarCampo(L, "Tipo de hardware", $"{LerUInt16(d, p)} ({(LerUInt16(d, p) == 1 ? "Ethernet" : "outro")})", p, 2);
        f.AdicionarCampo(L, "Tipo de protocolo", $"0x{LerUInt16(d, p + 2):X4}", p + 2, 2);
        f.AdicionarCampo(L, "Tamanho do endereço de hardware", d[p + 4].ToString(), p + 4, 1);
        f.AdicionarCampo(L, "Tamanho do endereço de protocolo", d[p + 5].ToString(), p + 5, 1);
        f.AdicionarCampo(L, "Operação", $"{op} ({(op == 1 ? "requisição" : op == 2 ? "resposta" : "outra")})", p + 6, 2);
        f.AdicionarCampo(L, "MAC do remetente", FormatarEnderecoMac(d, p + 8), p + 8, 6);
        f.AdicionarCampo(L, "IP do remetente", FormatarIpv4(d, p + 14), p + 14, 4);
        f.AdicionarCampo(L, "MAC do destino", FormatarEnderecoMac(d, p + 18), p + 18, 6);
        f.AdicionarCampo(L, "IP do destino", FormatarIpv4(d, p + 24), p + 24, 4);
    }

    private static void DecodificarIpv4(byte[] d, int p, CamposDoPacote f)
    {
        const string L = "IPv4";
        int ihl = (d[p] & 0x0F) * 4;
        int total = LerUInt16(d, p + 2);
        int frag = LerUInt16(d, p + 6);
        int proto = d[p + 9];

        f.AdicionarCampo(L, "Versão", (d[p] >> 4).ToString(), p, 1);
        f.AdicionarCampo(L, "Tamanho do cabeçalho (IHL)", $"{ihl} bytes", p, 1);
        f.AdicionarCampo(L, "DSCP / ECN", $"DSCP {d[p + 1] >> 2}, ECN {d[p + 1] & 3}", p + 1, 1);
        f.AdicionarCampo(L, "Comprimento total", $"{total} bytes", p + 2, 2);
        f.AdicionarCampo(L, "Identificação", $"0x{LerUInt16(d, p + 4):X4}", p + 4, 2);
        f.AdicionarCampo(L, "Bandeiras", FormatarBandeiras(((frag & 0x4000) != 0, "DF (não fragmentar)"), ((frag & 0x2000) != 0, "MF (mais fragmentos)")), p + 6, 2);
        f.AdicionarCampo(L, "Deslocamento do fragmento", $"{(frag & 0x1FFF) * 8} bytes", p + 6, 2);
        f.AdicionarCampo(L, "TTL", d[p + 8].ToString(), p + 8, 1);
        f.AdicionarCampo(L, "Protocolo", $"{proto} ({NomeDoProtocoloIp(proto)})", p + 9, 1);
        f.AdicionarCampo(L, "Checksum do cabeçalho", $"0x{LerUInt16(d, p + 10):X4}", p + 10, 2);
        f.AdicionarCampo(L, "Origem", FormatarIpv4(d, p + 12), p + 12, 4);
        f.AdicionarCampo(L, "Destino", FormatarIpv4(d, p + 16), p + 16, 4);
        if (ihl > 20) f.AdicionarCampo(L, "Opções", FormatarHexadecimal(d, p + 20, Math.Min(ihl - 20, d.Length - (p + 20))), p + 20, ihl - 20);

        int l4 = p + ihl;
        int end = Math.Min(d.Length, p + total);

        if ((frag & 0x1FFF) != 0)
        {
            DecodificarCarga(d, l4, end, f);
            return;
        }
        DecodificarTransporte(d, proto, l4, end, f);
    }

    private static void DecodificarIpv6(byte[] d, int p, CamposDoPacote f)
    {
        const string L = "IPv6";
        uint first = LerUInt32(d, p);
        int payloadLength = LerUInt16(d, p + 4);
        int next = d[p + 6];

        f.AdicionarCampo(L, "Versão", (first >> 28).ToString(), p, 1);
        f.AdicionarCampo(L, "Classe de tráfego", ((first >> 20) & 0xFF).ToString(), p, 2);
        f.AdicionarCampo(L, "Rótulo de fluxo", $"0x{(first & 0xFFFFF):X5}", p + 1, 3);
        f.AdicionarCampo(L, "Comprimento da carga", $"{payloadLength} bytes", p + 4, 2);
        f.AdicionarCampo(L, "Próximo cabeçalho", $"{next} ({NomeDoProtocoloIp(next)})", p + 6, 1);
        f.AdicionarCampo(L, "Limite de saltos", d[p + 7].ToString(), p + 7, 1);
        f.AdicionarCampo(L, "Origem", FormatarIpv6(d, p + 8), p + 8, 16);
        f.AdicionarCampo(L, "Destino", FormatarIpv6(d, p + 24), p + 24, 16);

        int l4 = p + 40;
        int end = Math.Min(d.Length, l4 + payloadLength);
        while (next is 0 or 43 or 60 && l4 + 8 <= d.Length)
        {
            int size = (d[l4 + 1] + 1) * 8;
            f.AdicionarCampo("IPv6 extensão", $"Cabeçalho de extensão {next}", $"{size} bytes", l4, size);
            next = d[l4];
            l4 += size;
        }
        DecodificarTransporte(d, next, l4, end, f);
    }

    private static void DecodificarTransporte(byte[] d, int proto, int l4, int end, CamposDoPacote f)
    {
        switch (proto)
        {
            case 1: DecodificarIcmp(d, l4, end, f); break;
            case 2: DecodificarIgmp(d, l4, f); break;
            case 6: DecodificarTcp(d, l4, end, f); break;
            case 17: DecodificarUdp(d, l4, end, f); break;
            case 58: DecodificarIcmpv6(d, l4, end, f); break;
            case 89: DecodificarOspf(d, l4, f); break;
            default: DecodificarCarga(d, l4, end, f); break;
        }
    }

    private static void DecodificarTcp(byte[] d, int l4, int end, CamposDoPacote f)
    {
        const string L = "TCP";
        int dataOffset = (d[l4 + 12] >> 4) * 4;
        int flags = d[l4 + 13];

        f.AdicionarCampo(L, "Porta de origem", FormatarPorta(LerUInt16(d, l4)), l4, 2);
        f.AdicionarCampo(L, "Porta de destino", FormatarPorta(LerUInt16(d, l4 + 2)), l4 + 2, 2);
        f.AdicionarCampo(L, "Número de sequência", LerUInt32(d, l4 + 4).ToString(), l4 + 4, 4);
        f.AdicionarCampo(L, "Número de confirmação", LerUInt32(d, l4 + 8).ToString(), l4 + 8, 4);
        f.AdicionarCampo(L, "Tamanho do cabeçalho", $"{dataOffset} bytes", l4 + 12, 1);
        f.AdicionarCampo(L, "Bandeiras", $"0x{flags:X2}: " + FormatarBandeiras(
            ((flags & 0x80) != 0, "CWR"), ((flags & 0x40) != 0, "ECE"), ((flags & 0x20) != 0, "URG"),
            ((flags & 0x10) != 0, "ACK"), ((flags & 0x08) != 0, "PSH"), ((flags & 0x04) != 0, "RST"),
            ((flags & 0x02) != 0, "SYN"), ((flags & 0x01) != 0, "FIN")), l4 + 13, 1);
        f.AdicionarCampo(L, "Janela", LerUInt16(d, l4 + 14).ToString(), l4 + 14, 2);
        f.AdicionarCampo(L, "Checksum", $"0x{LerUInt16(d, l4 + 16):X4}", l4 + 16, 2);
        f.AdicionarCampo(L, "Ponteiro urgente", LerUInt16(d, l4 + 18).ToString(), l4 + 18, 2);
        if (dataOffset > 20)
            f.AdicionarCampo(L, "Opções", FormatarHexadecimal(d, l4 + 20, Math.Min(dataOffset - 20, d.Length - (l4 + 20))), l4 + 20, dataOffset - 20);

        DecodificarCarga(d, l4 + dataOffset, end, f);
    }

    private static void DecodificarUdp(byte[] d, int l4, int end, CamposDoPacote f)
    {
        const string L = "UDP";
        int sp = LerUInt16(d, l4), dp = LerUInt16(d, l4 + 2);

        f.AdicionarCampo(L, "Porta de origem", FormatarPorta(sp), l4, 2);
        f.AdicionarCampo(L, "Porta de destino", FormatarPorta(dp), l4 + 2, 2);
        f.AdicionarCampo(L, "Comprimento", $"{LerUInt16(d, l4 + 4)} bytes", l4 + 4, 2);
        f.AdicionarCampo(L, "Checksum", $"0x{LerUInt16(d, l4 + 6):X4}", l4 + 6, 2);

        int payload = l4 + 8;
        if (sp is 67 or 68 || dp is 67 or 68) DecodificarDhcp(d, payload, f);
        else if (sp is 53 or 5353 or 5355 || dp is 53 or 5353 or 5355) DecodificarMensagemDns(d, payload, f);
        else DecodificarCarga(d, payload, end, f);
    }

    private static string ObterTipoIcmp(int t) => t switch
    {
        0 => "resposta de eco", 3 => "destino inacessível", 5 => "redirecionamento", 8 => "pedido de eco",
        11 => "TTL excedido", 13 => "timestamp", 14 => "resposta de timestamp", _ => "outro"
    };

    private static void DecodificarIcmp(byte[] d, int l4, int end, CamposDoPacote f)
    {
        const string L = "ICMP";
        int type = d[l4];
        f.AdicionarCampo(L, "Tipo", $"{type} ({ObterTipoIcmp(type)})", l4, 1);
        f.AdicionarCampo(L, "Código", d[l4 + 1].ToString(), l4 + 1, 1);
        f.AdicionarCampo(L, "Checksum", $"0x{LerUInt16(d, l4 + 2):X4}", l4 + 2, 2);
        if (type is 0 or 8)
        {
            f.AdicionarCampo(L, "Identificador", LerUInt16(d, l4 + 4).ToString(), l4 + 4, 2);
            f.AdicionarCampo(L, "Número de sequência", LerUInt16(d, l4 + 6).ToString(), l4 + 6, 2);
        }
        DecodificarCarga(d, l4 + 8, end, f);
    }

    private static void DecodificarIcmpv6(byte[] d, int l4, int end, CamposDoPacote f)
    {
        const string L = "ICMPv6";
        int type = d[l4];
        string name = type switch
        {
            128 => "pedido de eco", 129 => "resposta de eco", 133 => "solicitação de roteador (NDP)",
            134 => "anúncio de roteador (NDP)", 135 => "solicitação de vizinho (NDP)", 136 => "anúncio de vizinho (NDP)",
            130 or 131 or 132 or 143 => "MLD (multicast)", _ => "outro"
        };
        f.AdicionarCampo(L, "Tipo", $"{type} ({name})", l4, 1);
        f.AdicionarCampo(L, "Código", d[l4 + 1].ToString(), l4 + 1, 1);
        f.AdicionarCampo(L, "Checksum", $"0x{LerUInt16(d, l4 + 2):X4}", l4 + 2, 2);
        DecodificarCarga(d, l4 + 4, end, f);
    }

    private static void DecodificarIgmp(byte[] d, int l4, CamposDoPacote f)
    {
        const string L = "IGMP";
        int type = d[l4];
        string name = type switch
        {
            0x11 => "consulta de grupo", 0x16 => "relatório v2", 0x17 => "saída de grupo", 0x22 => "relatório v3", _ => "outro"
        };
        f.AdicionarCampo(L, "Tipo", $"0x{type:X2} ({name})", l4, 1);
        f.AdicionarCampo(L, "Tempo máximo de resposta", $"{d[l4 + 1] / 10.0:0.#} s", l4 + 1, 1);
        f.AdicionarCampo(L, "Checksum", $"0x{LerUInt16(d, l4 + 2):X4}", l4 + 2, 2);
        f.AdicionarCampo(L, "Endereço do grupo", FormatarIpv4(d, l4 + 4), l4 + 4, 4);
    }

    private static void DecodificarOspf(byte[] d, int l4, CamposDoPacote f)
    {
        const string L = "OSPF";
        int type = d[l4 + 1];
        string name = type switch { 1 => "Hello", 2 => "Database Description", 3 => "LS Request", 4 => "LS Update", 5 => "LS Ack", _ => "outro" };
        f.AdicionarCampo(L, "Versão", d[l4].ToString(), l4, 1);
        f.AdicionarCampo(L, "Tipo", $"{type} ({name})", l4 + 1, 1);
        f.AdicionarCampo(L, "Comprimento", $"{LerUInt16(d, l4 + 2)} bytes", l4 + 2, 2);
        f.AdicionarCampo(L, "ID do roteador", FormatarIpv4(d, l4 + 4), l4 + 4, 4);
        f.AdicionarCampo(L, "Área", FormatarIpv4(d, l4 + 8), l4 + 8, 4);
        f.AdicionarCampo(L, "Checksum", $"0x{LerUInt16(d, l4 + 12):X4}", l4 + 12, 2);
    }

    private static void DecodificarMensagemDns(byte[] d, int p, CamposDoPacote f)
    {
        const string L = "DNS";
        int flags = LerUInt16(d, p + 2);
        f.AdicionarCampo(L, "ID da transação", $"0x{LerUInt16(d, p):X4}", p, 2);
        f.AdicionarCampo(L, "Bandeiras", $"0x{flags:X4}: {((flags & 0x8000) != 0 ? "resposta" : "consulta")}, opcode {(flags >> 11) & 0xF}, rcode {flags & 0xF}", p + 2, 2);
        f.AdicionarCampo(L, "Perguntas, respostas, autoridade, adicionais",
            $"{LerUInt16(d, p + 4)}, {LerUInt16(d, p + 6)}, {LerUInt16(d, p + 8)}, {LerUInt16(d, p + 10)}", p + 4, 8);

        if (LerUInt16(d, p + 4) < 1) return;

        int start = p + 12, o = start;
        var name = new StringBuilder();
        while (o < d.Length)
        {
            int len = d[o++];
            if (len == 0) break;
            if ((len & 0xC0) != 0 || o + len > d.Length) { name.Append('…'); break; }
            if (name.Length > 0) name.Append('.');
            name.Append(Encoding.ASCII.GetString(d, o, len));
            o += len;
        }

        int qtype = LerUInt16(d, o), qclass = LerUInt16(d, o + 2);
        string type = qtype switch { 1 => "A", 2 => "NS", 5 => "CNAME", 12 => "PTR", 15 => "MX", 16 => "TXT", 28 => "AAAA", 33 => "SRV", _ => qtype.ToString() };
        f.AdicionarCampo(L, "Pergunta", $"{name}, tipo {type}, classe {qclass}", start, o + 4 - start);
    }

    private static string NomeDaOpcaoDhcp(int code) => code switch
    {
        1 => "Máscara de sub-rede", 3 => "Roteador", 6 => "Servidor DNS", 12 => "Nome do host", 15 => "Domínio",
        28 => "Broadcast", 42 => "Servidor NTP", 43 => "Informação do fabricante", 50 => "IP solicitado",
        51 => "Tempo de concessão", 53 => "Tipo de mensagem", 54 => "Identificador do servidor",
        55 => "Lista de parâmetros", 58 => "Tempo T1", 59 => "Tempo T2", 60 => "Classe do fabricante",
        61 => "Identificador do cliente", 66 => "Servidor TFTP", 67 => "Arquivo de boot", 82 => "Informação do agente relay",
        121 => "Rotas classless", _ => "opção"
    };

    private static string ValorDaOpcaoDhcp(byte[] d, int code, int o, int len)
    {
        switch (code)
        {
            case 53:
                return d[o] switch
                {
                    1 => "Discover", 2 => "Offer", 3 => "Request", 4 => "Decline", 5 => "ACK", 6 => "NAK", 7 => "Release", 8 => "Inform", _ => d[o].ToString()
                };
            case 1 or 3 or 6 or 28 or 42 or 50 or 54 when len >= 4 && len % 4 == 0:
                return string.Join(", ", Enumerable.Range(0, len / 4).Select(i => FormatarIpv4(d, o + i * 4)));
            case 12 or 15 or 60 or 66 or 67:
                return DecodificarTexto(d, o, len);
            case 51 or 58 or 59 when len == 4:
                return $"{LerUInt32(d, o)} s";
            default:
                return FormatarHexadecimal(d, o, Math.Min(len, 24)) + (len > 24 ? " …" : "");
        }
    }

    private static void DecodificarDhcp(byte[] d, int p, CamposDoPacote f)
    {
        const string L = "DHCP";
        int op = d[p];
        f.AdicionarCampo(L, "Operação", $"{op} ({(op == 1 ? "requisição" : op == 2 ? "resposta" : "outra")})", p, 1);
        f.AdicionarCampo(L, "Tipo de hardware", d[p + 1].ToString(), p + 1, 1);
        f.AdicionarCampo(L, "Tamanho do endereço de hardware", d[p + 2].ToString(), p + 2, 1);
        f.AdicionarCampo(L, "Saltos", d[p + 3].ToString(), p + 3, 1);
        f.AdicionarCampo(L, "ID da transação", $"0x{LerUInt32(d, p + 4):X8}", p + 4, 4);
        f.AdicionarCampo(L, "Segundos", LerUInt16(d, p + 8).ToString(), p + 8, 2);
        f.AdicionarCampo(L, "Bandeiras", (LerUInt16(d, p + 10) & 0x8000) != 0 ? "broadcast" : "unicast", p + 10, 2);
        f.AdicionarCampo(L, "IP do cliente (ciaddr)", FormatarIpv4(d, p + 12), p + 12, 4);
        f.AdicionarCampo(L, "IP oferecido (yiaddr)", FormatarIpv4(d, p + 16), p + 16, 4);
        f.AdicionarCampo(L, "IP do servidor (siaddr)", FormatarIpv4(d, p + 20), p + 20, 4);
        f.AdicionarCampo(L, "IP do relay (giaddr)", FormatarIpv4(d, p + 24), p + 24, 4);
        f.AdicionarCampo(L, "MAC do cliente (chaddr)", FormatarEnderecoMac(d, p + 28), p + 28, 6);

        int o = p + 240;
        while (o + 2 <= d.Length)
        {
            int code = d[o];
            if (code == 255) { f.AdicionarCampo(L, "Fim das opções", "255", o, 1); break; }
            if (code == 0) { o++; continue; }

            int len = d[o + 1];
            if (o + 2 + len > d.Length) break;

            f.AdicionarCampo(L, $"Opção {code}: {NomeDaOpcaoDhcp(code)}", ValorDaOpcaoDhcp(d, code, o + 2, len), o, 2 + len);
            o += 2 + len;
        }
    }

    private static void DecodificarLlc(byte[] d, int p, CamposDoPacote f)
    {
        const string L = "LLC";
        f.AdicionarCampo(L, "DSAP", $"0x{d[p]:X2}", p, 1);
        f.AdicionarCampo(L, "SSAP", $"0x{d[p + 1]:X2}", p + 1, 1);
        f.AdicionarCampo(L, "Controle", $"0x{d[p + 2]:X2}", p + 2, 1);

        if (d[p] == 0x42 && d[p + 1] == 0x42)
        {
            DecodificarStp(d, p + 3, "STP", f);
            return;
        }

        if (d[p] == 0xAA && d[p + 1] == 0xAA)
        {
            bool cisco = d[p + 3] == 0 && d[p + 4] == 0 && d[p + 5] == 0x0C;
            int pid = LerUInt16(d, p + 6);
            f.AdicionarCampo("SNAP", "OUI", $"{d[p + 3]:X2}:{d[p + 4]:X2}:{d[p + 5]:X2}{(cisco ? " (Cisco)" : "")}", p + 3, 3);

            string pidName = !cisco ? "" : pid switch
            {
                0x2000 => " (CDP)", 0x010B => " (PVST+)", 0x2003 => " (VTP)", 0x2004 => " (DTP)", 0x0111 => " (UDLD)", _ => ""
            };
            f.AdicionarCampo("SNAP", "PID", $"0x{pid:X4}{pidName}", p + 6, 2);

            if (cisco && pid == 0x2000) { DecodificarCdp(d, p + 8, f); return; }
            if (cisco && pid == 0x010B) { DecodificarStp(d, p + 8, "PVST+", f); return; }
            DecodificarCarga(d, p + 8, d.Length, f);
            return;
        }

        DecodificarCarga(d, p + 3, d.Length, f);
    }

    private static void DecodificarStp(byte[] d, int b, string layer, CamposDoPacote f)
    {
        int version = d[b + 2], type = d[b + 3];
        f.AdicionarCampo(layer, "ID do protocolo", LerUInt16(d, b).ToString(), b, 2);
        f.AdicionarCampo(layer, "Versão", $"{version} ({(version == 2 ? "RSTP" : version == 3 ? "MSTP" : "STP")})", b + 2, 1);
        f.AdicionarCampo(layer, "Tipo de BPDU", $"0x{type:X2} ({(type == 0 ? "configuração" : type == 0x80 ? "TCN" : type == 2 ? "RST/MST" : "outro")})", b + 3, 1);
        if (type == 0x80) return;

        int flags = d[b + 4];
        f.AdicionarCampo(layer, "Bandeiras", $"0x{flags:X2}: " + FormatarBandeiras(
            ((flags & 0x01) != 0, "mudança de topologia (TC)"), ((flags & 0x02) != 0, "proposta"),
            ((flags & 0x40) != 0, "concordância"), ((flags & 0x80) != 0, "reconhecimento de TC")), b + 4, 1);

        int rootPriority = LerUInt16(d, b + 5), bridgePriority = LerUInt16(d, b + 17);
        f.AdicionarCampo(layer, "Prioridade da raiz", (rootPriority & 0xF000).ToString(), b + 5, 2);
        f.AdicionarCampo(layer, "VLAN/instância da raiz", (rootPriority & 0x0FFF).ToString(), b + 5, 2);
        f.AdicionarCampo(layer, "MAC da raiz", FormatarEnderecoMac(d, b + 7), b + 7, 6);
        f.AdicionarCampo(layer, "Custo até a raiz", LerUInt32(d, b + 13).ToString(), b + 13, 4);
        f.AdicionarCampo(layer, "Prioridade do bridge", (bridgePriority & 0xF000).ToString(), b + 17, 2);
        f.AdicionarCampo(layer, "VLAN/instância do bridge", (bridgePriority & 0x0FFF).ToString(), b + 17, 2);
        f.AdicionarCampo(layer, "MAC do bridge", FormatarEnderecoMac(d, b + 19), b + 19, 6);
        f.AdicionarCampo(layer, "ID da porta", $"0x{LerUInt16(d, b + 25):X4}", b + 25, 2);
        f.AdicionarCampo(layer, "Idade da mensagem", $"{LerUInt16(d, b + 27) / 256.0:0.#} s", b + 27, 2);
        f.AdicionarCampo(layer, "Idade máxima", $"{LerUInt16(d, b + 29) / 256.0:0.#} s", b + 29, 2);
        f.AdicionarCampo(layer, "Tempo de hello", $"{LerUInt16(d, b + 31) / 256.0:0.#} s", b + 31, 2);
        f.AdicionarCampo(layer, "Atraso de encaminhamento", $"{LerUInt16(d, b + 33) / 256.0:0.#} s", b + 33, 2);
    }

    private static string NomeTlvCdp(int type) => type switch
    {
        0x01 => "ID do dispositivo", 0x02 => "Endereços", 0x03 => "ID da porta", 0x04 => "Capacidades",
        0x05 => "Versão do software", 0x06 => "Plataforma", 0x07 => "Prefixos IP", 0x08 => "Protocol Hello",
        0x09 => "Domínio VTP", 0x0A => "VLAN nativa", 0x0B => "Duplex", 0x16 => "Endereço de gerência",
        0x1A => "Energia disponível", _ => "TLV"
    };

    private static void DecodificarCdp(byte[] d, int b, CamposDoPacote f)
    {
        const string L = "CDP";
        f.AdicionarCampo(L, "Versão", d[b].ToString(), b, 1);
        f.AdicionarCampo(L, "TTL (validade)", $"{d[b + 1]} s", b + 1, 1);
        f.AdicionarCampo(L, "Checksum", $"0x{LerUInt16(d, b + 2):X4}", b + 2, 2);

        int p = b + 4;
        while (p + 4 <= d.Length)
        {
            int type = LerUInt16(d, p), len = LerUInt16(d, p + 2);
            if (len < 4 || p + len > d.Length) break;

            int vo = p + 4, vl = len - 4;
            string name = NomeTlvCdp(type);

            switch (type)
            {
                case 0x01 or 0x03 or 0x05 or 0x06 or 0x09:
                    f.AdicionarCampo(L, name, DecodificarTexto(d, vo, vl), p, len);
                    break;
                case 0x02 or 0x16:
                    DecodificarEnderecosCdp(d, vo, vl, name, f);
                    break;
                case 0x04 when vl >= 4:
                    uint caps = LerUInt32(d, vo);
                    f.AdicionarCampo(L, name, $"0x{caps:X8}: " + FormatarBandeiras(
                        ((caps & 0x01) != 0, "roteador"), ((caps & 0x02) != 0, "bridge transparente"),
                        ((caps & 0x08) != 0, "switch"), ((caps & 0x10) != 0, "host"),
                        ((caps & 0x20) != 0, "IGMP"), ((caps & 0x40) != 0, "repetidor"), ((caps & 0x80) != 0, "telefone VoIP")), p, len);
                    break;
                case 0x0A when vl >= 2:
                    f.AdicionarCampo(L, name, LerUInt16(d, vo).ToString(), p, len);
                    break;
                case 0x0B when vl >= 1:
                    f.AdicionarCampo(L, name, d[vo] == 1 ? "full-duplex" : "half-duplex", p, len);
                    break;
                default:
                    f.AdicionarCampo(L, $"{name} (0x{type:X4})", FormatarHexadecimal(d, vo, Math.Min(vl, 32)) + (vl > 32 ? " …" : ""), p, len);
                    break;
            }
            p += len;
        }
    }

    private static void DecodificarEnderecosCdp(byte[] d, int vo, int vl, string name, CamposDoPacote f)
    {
        if (vl < 4) return;

        uint count = LerUInt32(d, vo);
        int o = vo + 4, end = vo + vl;
        for (uint i = 0; i < count && o + 2 <= end; i++)
        {
            int start = o;
            int protocolType = d[o], protocolLength = d[o + 1];
            o += 2 + protocolLength;
            if (o + 2 > end) break;

            int addressLength = LerUInt16(d, o);
            o += 2;
            if (o + addressLength > end) break;

            if (addressLength == 4)
                f.AdicionarCampo("CDP", name, $"{FormatarIpv4(d, o)} (IPv4)", start, o + addressLength - start);
            else if (addressLength == 16 && protocolType == 2)
                f.AdicionarCampo("CDP", name, $"{FormatarIpv6(d, o)} (IPv6)", start, o + addressLength - start);
            else
                f.AdicionarCampo("CDP", name, FormatarHexadecimal(d, o, addressLength), start, o + addressLength - start);

            o += addressLength;
        }
    }

    private static string DecodificarIdentificadorLldp(byte[] d, int vo, int len, bool chassis)
    {
        if (len < 2) return FormatarHexadecimal(d, vo, len);

        int subtype = d[vo];
        int vl = len - 1;
        string[] chassisNames = ["", "componente do chassi", "alias da interface", "componente da porta", "endereço MAC", "endereço de rede", "nome da interface", "local"];
        string[] portNames = ["", "alias da interface", "componente da porta", "endereço MAC", "endereço de rede", "nome da interface", "ID do circuito do agente", "local"];
        string[] names = chassis ? chassisNames : portNames;
        string kind = subtype < names.Length ? names[subtype] : $"subtipo {subtype}";

        bool isMac = chassis ? subtype == 4 : subtype == 3;
        bool isAddress = chassis ? subtype == 5 : subtype == 4;

        string value = isMac && vl == 6 ? FormatarEnderecoMac(d, vo + 1)
            : isAddress && vl == 5 && d[vo + 1] == 1 ? FormatarIpv4(d, vo + 2)
            : DecodificarTexto(d, vo + 1, vl);

        return $"{kind}: {value}";
    }

    private static string DecodificarCapacidadesLldp(int caps) => FormatarBandeiras(
        ((caps & 0x02) != 0, "repetidor"), ((caps & 0x04) != 0, "switch/bridge"), ((caps & 0x08) != 0, "AP Wi-Fi"),
        ((caps & 0x10) != 0, "roteador"), ((caps & 0x20) != 0, "telefone"), ((caps & 0x80) != 0, "estação"));

    private static void DecodificarLldp(byte[] d, int b, CamposDoPacote f)
    {
        const string L = "LLDP";
        int p = b;
        while (p + 2 <= d.Length)
        {
            int header = LerUInt16(d, p);
            int type = header >> 9, len = header & 0x1FF;
            int vo = p + 2;

            if (type == 0)
            {
                f.AdicionarCampo(L, "Fim do LLDPDU", "TLV 0", p, 2);
                break;
            }
            if (vo + len > d.Length) break;

            switch (type)
            {
                case 1: f.AdicionarCampo(L, "ID do chassi", DecodificarIdentificadorLldp(d, vo, len, true), p, 2 + len); break;
                case 2: f.AdicionarCampo(L, "ID da porta", DecodificarIdentificadorLldp(d, vo, len, false), p, 2 + len); break;
                case 3 when len >= 2: f.AdicionarCampo(L, "TTL (validade)", $"{LerUInt16(d, vo)} s", p, 2 + len); break;
                case 4: f.AdicionarCampo(L, "Descrição da porta", DecodificarTexto(d, vo, len), p, 2 + len); break;
                case 5: f.AdicionarCampo(L, "Nome do sistema", DecodificarTexto(d, vo, len), p, 2 + len); break;
                case 6: f.AdicionarCampo(L, "Descrição do sistema", DecodificarTexto(d, vo, len), p, 2 + len); break;
                case 7 when len >= 4:
                    f.AdicionarCampo(L, "Capacidades suportadas", DecodificarCapacidadesLldp(LerUInt16(d, vo)), p, 2 + len);
                    f.AdicionarCampo(L, "Capacidades ativas", DecodificarCapacidadesLldp(LerUInt16(d, vo + 2)), p, 2 + len);
                    break;
                case 8: DecodificarGerenciaLldp(d, p, vo, len, f); break;
                case 127 when len >= 4: DecodificarTlvOrganizacionalLldp(d, p, vo, len, f); break;
                default: f.AdicionarCampo(L, $"TLV {type}", FormatarHexadecimal(d, vo, Math.Min(len, 32)), p, 2 + len); break;
            }
            p = vo + len;
        }
    }

    private static void DecodificarGerenciaLldp(byte[] d, int p, int vo, int len, CamposDoPacote f)
    {
        const string L = "LLDP";
        int addressLength = d[vo];
        int subtype = d[vo + 1];

        string address = subtype == 1 && addressLength == 5 ? $"{FormatarIpv4(d, vo + 2)} (IPv4)"
            : subtype == 2 && addressLength == 17 ? $"{FormatarIpv6(d, vo + 2)} (IPv6)"
            : $"{FormatarHexadecimal(d, vo + 2, addressLength - 1)} (tipo {subtype})";
        f.AdicionarCampo(L, "Endereço de gerência", address, p, 2 + len);

        int io = vo + 1 + addressLength;
        if (io + 5 <= vo + len)
        {
            int ifSubtype = d[io];
            string kind = ifSubtype == 2 ? "ifIndex" : ifSubtype == 3 ? "número da porta do sistema" : "desconhecido";
            f.AdicionarCampo(L, "Numeração da interface de gerência", $"{kind}: {LerUInt32(d, io + 1)}", io, 5);
        }
    }

    private static void DecodificarTlvOrganizacionalLldp(byte[] d, int p, int vo, int len, CamposDoPacote f)
    {
        const string L = "LLDP";
        string oui = $"{d[vo]:X2}:{d[vo + 1]:X2}:{d[vo + 2]:X2}";
        int subtype = d[vo + 3];

        if (oui == "00:80:C2" && subtype == 1 && len >= 6)
            f.AdicionarCampo(L, "VLAN ID da porta (IEEE 802.1)", LerUInt16(d, vo + 4).ToString(), p, 2 + len);
        else if (oui == "00:80:C2" && subtype == 3 && len >= 7)
            f.AdicionarCampo(L, "Nome da VLAN (IEEE 802.1)",
                $"VLAN {LerUInt16(d, vo + 4)}: {DecodificarTexto(d, vo + 7, Math.Min(d[vo + 6], len - 7))}", p, 2 + len);
        else
            f.AdicionarCampo(L, "Específico do fabricante", $"OUI {oui}, subtipo {subtype}: {FormatarHexadecimal(d, vo + 4, Math.Min(len - 4, 24))}", p, 2 + len);
    }
}
