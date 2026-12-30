using System.Buffers.Binary;
using System.Net;
using System.Text;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public static class DecodificadorDeQuadros
{

    internal static ushort U16(byte[] d, int o) => BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(o, 2));
    internal static uint U32(byte[] d, int o) => BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(o, 4));

    internal static string Mac(byte[] d, int o) =>
        $"{d[o]:X2}:{d[o + 1]:X2}:{d[o + 2]:X2}:{d[o + 3]:X2}:{d[o + 4]:X2}:{d[o + 5]:X2}";

    internal static string MacOf(ReadOnlySpan<byte> v) =>
        $"{v[0]:X2}:{v[1]:X2}:{v[2]:X2}:{v[3]:X2}:{v[4]:X2}:{v[5]:X2}";

    internal static string Text(ReadOnlySpan<byte> v) =>
        Encoding.ASCII.GetString(v).Trim('\0', ' ', '\r', '\n');

    internal static string ObterPrimeiraLinha(string s)
    {
        int i = s.IndexOfAny(['\r', '\n']);
        if (i >= 0) s = s[..i];
        return s.Length > 120 ? s[..120] : s;
    }

    private static QuadroDecodificado F(string protocol, string src, string dst, string info) =>
        new(protocol, src, dst, info);

    internal static readonly Dictionary<int, string> TcpNames = new()
    {
        [20] = "FTP", [21] = "FTP", [22] = "SSH", [23] = "Telnet", [25] = "SMTP", [49] = "TACACS+",
        [53] = "DNS", [80] = "HTTP", [110] = "POP3", [139] = "NetBIOS", [143] = "IMAP", [179] = "BGP",
        [389] = "LDAP", [443] = "HTTPS", [445] = "SMB", [465] = "SMTP", [587] = "SMTP", [636] = "LDAPS",
        [646] = "LDP", [830] = "NETCONF", [993] = "IMAPS", [995] = "POP3S", [1433] = "SQL Server",
        [3306] = "MySQL", [3389] = "RDP", [5432] = "PostgreSQL", [5900] = "VNC", [8080] = "HTTP", [8443] = "HTTPS"
    };

    internal static readonly Dictionary<int, string> UdpNames = new()
    {
        [53] = "DNS", [67] = "DHCP", [68] = "DHCP", [69] = "TFTP", [123] = "NTP", [137] = "NBNS", [138] = "NBDS",
        [161] = "SNMP", [162] = "SNMP", [443] = "QUIC", [500] = "IKE", [514] = "Syslog", [520] = "RIP",
        [646] = "LDP", [1701] = "L2TP", [1812] = "RADIUS", [1813] = "RADIUS", [1900] = "SSDP", [1985] = "HSRP",
        [3478] = "STUN", [3784] = "BFD", [4500] = "IPsec NAT-T", [4789] = "VXLAN", [5060] = "SIP",
        [5246] = "CAPWAP", [5353] = "mDNS", [5355] = "LLMNR"
    };

    internal static string ObterNomeDoProtocolo(Dictionary<int, string> map, int sp, int dp, string fallback) =>
        map.TryGetValue(dp, out var n) ? n : map.TryGetValue(sp, out n) ? n : fallback;

    public static QuadroDecodificado? Decodificar(byte[] d, string iface) =>
        Decodificar(d, iface, true, true);

    public static QuadroDecodificado? Decodificar(
        byte[] d,
        string iface,
        bool origemFisicaDisponivel,
        bool destinoFisicoDisponivel)
    {
        if (d.Length < 14) return null;

        string dst = destinoFisicoDisponivel ? Mac(d, 0) : "—";
        string src = origemFisicaDisponivel ? Mac(d, 6) : "—";
        int offset = 12;
        int type = U16(d, offset);
        int? vlan = null;

        while (type is 0x8100 or 0x88A8 && d.Length >= offset + 6)
        {
            vlan = U16(d, offset + 2) & 0x0FFF;
            offset += 4;
            type = U16(d, offset);
        }

        int p = offset + 2;

        try
        {
            if (type <= 1500) return DecodificarLlc(d, p, iface, src, dst, vlan);

            return type switch
            {
                0x0806 => DecodificarArp(d, p, src, dst),
                0x0800 => DecodificarIpv4(d, p, src, dst),
                0x86DD => DecodificarIpv6(d, p, src, dst),
                0x88CC => DecodificarLldp(d, p, iface, src, dst, vlan),
                0x8809 => d.Length > p && d[p] == 1
                    ? F("LACP", src, dst, "Agregação de links (LACP)")
                    : F("Slow Protocols", src, dst, "Protocolos lentos 802.3"),
                0x9000 => F("Loopback", src, dst, "Keepalive de loopback da porta/switch"),
                0x8863 => F("PPPoE", src, dst, "Descoberta PPPoE"),
                0x8864 => F("PPPoE", src, dst, "Sessão PPPoE"),
                0x8847 or 0x8848 => F("MPLS", src, dst, "Quadro MPLS"),
                _ => F($"Ethernet 0x{type:X4}", src, dst, $"EtherType 0x{type:X4}")
            };
        }
        catch (Exception)
        {

            return F("Malformado", src, dst, "Quadro truncado ou inválido");
        }
    }

    private static QuadroDecodificado DecodificarLlc(byte[] d, int p, string iface, string src, string dst, int? vlan)
    {
        if (d.Length < p + 3) return F("LLC", src, dst, "LLC truncado");

        byte dsap = d[p], ssap = d[p + 1];
        if (dsap == 0x42 && ssap == 0x42) return DecodificarStp(d, p + 3, "STP", iface, src, dst, vlan);

        if (dsap == 0xAA && ssap == 0xAA && d.Length >= p + 8)
        {
            uint oui = (uint)(d[p + 3] << 16 | d[p + 4] << 8 | d[p + 5]);
            int pid = U16(d, p + 6);
            int body = p + 8;

            if (oui == 0x00000C)
            {
                return pid switch
                {
                    0x2000 => DecodificarCdp(d, body, iface, src, dst, vlan),
                    0x010B => DecodificarStp(d, body, "PVST+", iface, src, dst, vlan),
                    0x2003 => F("VTP", src, dst, "VLAN Trunking Protocol"),
                    0x2004 => F("DTP", src, dst, "Dynamic Trunking Protocol"),
                    0x0111 => F("UDLD", src, dst, "Detecção de link unidirecional"),
                    _ => F($"Cisco 0x{pid:X4}", src, dst, "Protocolo proprietário Cisco")
                };
            }
            return F("LLC/SNAP", src, dst, $"SNAP OUI {oui:X6}, PID 0x{pid:X4}");
        }

        return F("LLC", src, dst, $"LLC DSAP 0x{dsap:X2}, SSAP 0x{ssap:X2}");
    }

    private static QuadroDecodificado DecodificarStp(byte[] d, int b, string name, string iface, string src, string dst, int? vlan)
    {
        if (d.Length < b + 4) return F(name, src, dst, "BPDU truncado");

        int bpduType = d[b + 3];
        if (bpduType == 0x80) return F(name, src, dst, "BPDU de mudança de topologia (TCN)");
        if (d.Length < b + 27) return F(name, src, dst, "BPDU truncado");

        ushort rootPriority = U16(d, b + 5);
        string rootMac = Mac(d, b + 7);
        uint cost = U32(d, b + 13);
        ushort bridgePriority = U16(d, b + 17);
        string bridgeMac = Mac(d, b + 19);
        ushort portId = U16(d, b + 25);

        string kind = bpduType == 0x02 ? "RSTP" : "BPDU";
        int ext = bridgePriority & 0x0FFF;
        int? vlanId = vlan;
        if (vlanId is null && ext > 0) vlanId = ext;

        string info = $"{kind}: raiz {rootPriority & 0xF000}/{rootMac}, custo {cost}, "
                      + $"bridge {bridgePriority & 0xF000}/{bridgeMac}, porta 0x{portId:X4}";

        var neighbor = new InformacaoDeVizinho(
            iface, name, $"Bridge {bridgeMac}", $"0x{portId:X4}", null, null, "Bridge/Switch",
            [], src, vlanId, DateTime.Now);

        return new QuadroDecodificado(name, src, dst, info, neighbor);
    }

    private static QuadroDecodificado DecodificarCdp(byte[] d, int b, string iface, string src, string dst, int? vlan)
    {
        string? device = null, port = null, platform = null, software = null, caps = null;
        var ips = new List<IPAddress>();
        int? nativeVlan = null;

        int p = b + 4;
        while (p + 4 <= d.Length)
        {
            int type = U16(d, p);
            int len = U16(d, p + 2);
            if (len < 4 || p + len > d.Length) break;

            var value = d.AsSpan(p + 4, len - 4);
            switch (type)
            {
                case 0x0001: device = Text(value); break;
                case 0x0002:
                case 0x0016: ips.AddRange(DecodificarEnderecosCdp(value)); break;
                case 0x0003: port = Text(value); break;
                case 0x0004:
                    if (value.Length >= 4) caps = DecodificarCapacidadesCdp(BinaryPrimitives.ReadUInt32BigEndian(value));
                    break;
                case 0x0005: software = ObterPrimeiraLinha(Text(value)); break;
                case 0x0006: platform = Text(value); break;
                case 0x000A:
                    if (value.Length >= 2) nativeVlan = BinaryPrimitives.ReadUInt16BigEndian(value);
                    break;
            }
            p += len;
        }

        var distinct = ips.DistinctBy(i => i.ToString()).ToList();
        var neighbor = new InformacaoDeVizinho(
            iface, "CDP", device ?? src, port, platform, software, caps, distinct, src, nativeVlan ?? vlan, DateTime.Now);

        string info = $"CDP: {device ?? src}, porta {port ?? "?"}, plataforma {platform ?? "?"}"
                      + (distinct.Count > 0 ? $", IP {string.Join(", ", distinct)}" : "");

        var v4 = distinct.FirstOrDefault(i => i.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
        return new QuadroDecodificado("CDP", src, dst, info, neighbor, v4, v4 is null ? null : src);
    }

    internal static List<IPAddress> DecodificarEnderecosCdp(ReadOnlySpan<byte> v)
    {
        var result = new List<IPAddress>();
        if (v.Length < 4) return result;

        uint count = BinaryPrimitives.ReadUInt32BigEndian(v);
        int o = 4;
        for (uint i = 0; i < count && o + 2 <= v.Length; i++)
        {
            int protocolType = v[o], protocolLength = v[o + 1];
            o += 2;
            if (o + protocolLength + 2 > v.Length) break;

            var protocol = v.Slice(o, protocolLength);
            o += protocolLength;

            int addressLength = BinaryPrimitives.ReadUInt16BigEndian(v.Slice(o, 2));
            o += 2;
            if (o + addressLength > v.Length) break;

            var address = v.Slice(o, addressLength);
            o += addressLength;

            if (protocolType == 1 && protocolLength == 1 && protocol[0] == 0xCC && addressLength == 4)
                result.Add(new IPAddress(address));
            else if (protocolType == 2 && addressLength == 16)
                result.Add(new IPAddress(address));
        }
        return result;
    }

    internal static string DecodificarCapacidadesCdp(uint flags)
    {
        var list = new List<string>();
        if ((flags & 0x01) != 0) list.Add("Roteador");
        if ((flags & 0x02) != 0) list.Add("Bridge");
        if ((flags & 0x04) != 0) list.Add("Source-route bridge");
        if ((flags & 0x08) != 0) list.Add("Switch");
        if ((flags & 0x10) != 0) list.Add("Host");
        if ((flags & 0x20) != 0) list.Add("IGMP");
        if ((flags & 0x40) != 0) list.Add("Repetidor");
        if ((flags & 0x80) != 0) list.Add("Telefone VoIP");
        return string.Join(", ", list);
    }

    private static QuadroDecodificado DecodificarLldp(byte[] d, int b, string iface, string src, string dst, int? vlan)
    {
        string? chassis = null, port = null, portDescription = null, systemName = null, systemDescription = null, caps = null;
        var ips = new List<IPAddress>();

        int p = b;
        while (p + 2 <= d.Length)
        {
            int header = U16(d, p);
            int type = header >> 9, len = header & 0x1FF;
            p += 2;
            if (type == 0 || p + len > d.Length) break;

            var v = d.AsSpan(p, len);
            switch (type)
            {
                case 1: chassis = DecodificarIdentificadorLldp(v); break;
                case 2: port = DecodificarIdentificadorLldp(v); break;
                case 4: portDescription = Text(v); break;
                case 5: systemName = Text(v); break;
                case 6: systemDescription = ObterPrimeiraLinha(Text(v)); break;
                case 7:
                    if (v.Length >= 2) caps = DecodificarCapacidadesLldp(BinaryPrimitives.ReadUInt16BigEndian(v));
                    break;
                case 8:
                    var ip = DecodificarEnderecoDeGerenciaLldp(v);
                    if (ip is not null) ips.Add(ip);
                    break;
            }
            p += len;
        }

        if (ips.Count == 0 && chassis is not null && IPAddress.TryParse(chassis, out var chassisIp))
            ips.Add(chassisIp);

        string device = systemName ?? chassis ?? src;
        var neighbor = new InformacaoDeVizinho(
            iface, "LLDP", device, port ?? portDescription, systemDescription, null, caps, ips, src, vlan, DateTime.Now);

        string info = $"LLDP: {device}, porta {port ?? portDescription ?? "?"}"
                      + (systemDescription is null ? "" : $", {systemDescription}")
                      + (ips.Count > 0 ? $", IP {string.Join(", ", ips)}" : "");

        var v4 = ips.FirstOrDefault(i => i.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
        return new QuadroDecodificado("LLDP", src, dst, info, neighbor, v4, v4 is null ? null : src);
    }

    internal static string? DecodificarIdentificadorLldp(ReadOnlySpan<byte> v)
    {
        if (v.Length < 2) return null;
        byte subtype = v[0];
        var value = v[1..];

        if (subtype is 3 or 4 && value.Length == 6) return MacOf(value);
        if (subtype == 5 && value.Length == 5 && value[0] == 1) return new IPAddress(value.Slice(1, 4)).ToString();
        return Text(value);
    }

    internal static IPAddress? DecodificarEnderecoDeGerenciaLldp(ReadOnlySpan<byte> v)
    {
        if (v.Length < 3) return null;
        int addressLength = v[0];
        if (addressLength < 2 || 1 + addressLength > v.Length) return null;

        int subtype = v[1];
        var address = v.Slice(2, addressLength - 1);
        if (subtype == 1 && address.Length == 4) return new IPAddress(address);
        if (subtype == 2 && address.Length == 16) return new IPAddress(address);
        return null;
    }

    internal static string DecodificarCapacidadesLldp(ushort flags)
    {
        var list = new List<string>();
        if ((flags & 0x02) != 0) list.Add("Repetidor");
        if ((flags & 0x04) != 0) list.Add("Switch/Bridge");
        if ((flags & 0x08) != 0) list.Add("AP Wi-Fi");
        if ((flags & 0x10) != 0) list.Add("Roteador");
        if ((flags & 0x20) != 0) list.Add("Telefone");
        if ((flags & 0x80) != 0) list.Add("Estação");
        return string.Join(", ", list);
    }

    private static QuadroDecodificado DecodificarArp(byte[] d, int p, string src, string dst)
    {
        if (d.Length < p + 28) return F("ARP", src, dst, "ARP truncado");

        int op = U16(d, p + 6);
        string sha = Mac(d, p + 8);
        var spa = new IPAddress(d.AsSpan(p + 14, 4));
        var tpa = new IPAddress(d.AsSpan(p + 24, 4));
        bool gratuitous = spa.Equals(tpa);

        string info = op switch
        {
            1 when gratuitous => $"ARP gratuito: {spa} está em {sha}",
            1 => $"Quem tem {tpa}? Diga a {spa}",
            2 => $"{spa} está em {sha}",
            _ => $"ARP operação {op}"
        };

        bool valid = !spa.Equals(IPAddress.Any);
        return new QuadroDecodificado("ARP", spa.ToString(), tpa.ToString(), info, null,
            valid ? spa : null, valid ? sha : null);
    }

    private static bool EhEnderecoDeGrupo(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b[0] is >= 224 and < 240 || (b[0] == 255 && b[1] == 255 && b[2] == 255 && b[3] == 255) || b[3] == 255;
    }

    private static QuadroDecodificado DecodificarIpv4(byte[] d, int p, string srcMac, string dstMac)
    {
        if (d.Length < p + 20) return F("IPv4", srcMac, dstMac, "IPv4 truncado");

        int ihl = (d[p] & 0x0F) * 4;
        int proto = d[p + 9];
        int fragment = U16(d, p + 6) & 0x1FFF;
        var src = new IPAddress(d.AsSpan(p + 12, 4));
        var dst = new IPAddress(d.AsSpan(p + 16, 4));
        int l4 = p + ihl;

        IPAddress? hostIp = EhEnderecoDeGrupo(dst) && !src.Equals(IPAddress.Any) ? src : null;
        string? hostMac = hostIp is null || srcMac == "—" ? null : srcMac;

        QuadroDecodificado ConstruirQuadro(string protocol, string info, ushort? sp = null, ushort? dp = null) =>
            new(protocol,
                sp is null ? src.ToString() : $"{src}:{sp}",
                dp is null ? dst.ToString() : $"{dst}:{dp}",
                info, null, hostIp, hostMac, src, dst);

        if (fragment != 0) return ConstruirQuadro("IPv4", "Fragmento IPv4 (sem cabeçalho de transporte)");

        switch (proto)
        {
            case 1:
                return ConstruirQuadro("ICMP", ObterInformacaoIcmp(d, l4));
            case 2:
                return ConstruirQuadro("IGMP", d[l4] switch
                {
                    0x11 => "Consulta de grupo multicast (IGMP)",
                    0x16 or 0x22 => "Relatório de grupo multicast (IGMP)",
                    0x17 => "Saída de grupo multicast (IGMP)",
                    _ => "IGMP"
                });
            case 6:
            {
                ushort sp = U16(d, l4), dp = U16(d, l4 + 2);
                string flags = FormatarBandeirasTcp(d[l4 + 13]);
                return ConstruirQuadro(ObterNomeDoProtocolo(TcpNames, sp, dp, "TCP"), $"{sp} → {dp} [{flags}]", sp, dp);
            }
            case 17:
            {
                ushort sp = U16(d, l4), dp = U16(d, l4 + 2);
                int payload = l4 + 8;
                string name = ObterNomeDoProtocolo(UdpNames, sp, dp, "UDP");
                string info = name switch
                {
                    "DHCP" => ObterInformacaoDhcp(d, payload),
                    "DNS" or "mDNS" or "LLMNR" => ObterInformacaoDns(d, payload),
                    _ => $"{sp} → {dp}, {Math.Max(0, d.Length - payload)} bytes"
                };
                return ConstruirQuadro(name, info, sp, dp);
            }
            case 47: return ConstruirQuadro("GRE", "Encapsulamento GRE");
            case 50: return ConstruirQuadro("ESP", "IPsec ESP");
            case 51: return ConstruirQuadro("AH", "IPsec AH");
            case 88: return ConstruirQuadro("EIGRP", "Roteamento EIGRP");
            case 89: return ConstruirQuadro("OSPF", ObterInformacaoOspf(d, l4));
            case 103: return ConstruirQuadro("PIM", "Multicast PIM");
            case 112: return ConstruirQuadro("VRRP", "Redundância de gateway VRRP");
            case 132: return ConstruirQuadro("SCTP", "SCTP");
            default: return ConstruirQuadro($"IP/{proto}", $"Protocolo IP {proto}");
        }
    }

    internal static string FormatarBandeirasTcp(byte f)
    {
        var list = new List<string>();
        if ((f & 0x02) != 0) list.Add("SYN");
        if ((f & 0x10) != 0) list.Add("ACK");
        if ((f & 0x08) != 0) list.Add("PSH");
        if ((f & 0x01) != 0) list.Add("FIN");
        if ((f & 0x04) != 0) list.Add("RST");
        return list.Count == 0 ? "-" : string.Join(",", list);
    }

    internal static string ObterInformacaoIcmp(byte[] d, int l4)
    {
        int type = d[l4], code = d[l4 + 1];
        return type switch
        {
            0 => "Resposta de eco (ping)",
            8 => "Pedido de eco (ping)",
            3 => $"Destino inacessível (código {code})",
            5 => "Redirecionamento",
            11 => "TTL excedido",
            _ => $"ICMP tipo {type}, código {code}"
        };
    }

    private static string ObterInformacaoOspf(byte[] d, int l4)
    {
        int type = d[l4 + 1];
        string name = type switch { 1 => "Hello", 2 => "Database Description", 3 => "LS Request", 4 => "LS Update", 5 => "LS Ack", _ => $"tipo {type}" };
        var routerId = new IPAddress(d.AsSpan(l4 + 4, 4));
        return $"OSPF {name}, roteador {routerId}";
    }

    internal static string ObterInformacaoDns(byte[] d, int p)
    {
        if (d.Length < p + 12) return "DNS truncado";

        bool response = (U16(d, p + 2) & 0x8000) != 0;
        int questions = U16(d, p + 4);
        if (questions < 1) return response ? "Resposta DNS" : "Consulta DNS";

        var name = new StringBuilder();
        int o = p + 12;
        while (o < d.Length)
        {
            int len = d[o++];
            if (len == 0) break;
            if ((len & 0xC0) != 0 || o + len > d.Length)
            {
                name.Append('…');
                break;
            }
            if (name.Length > 0) name.Append('.');
            name.Append(Encoding.ASCII.GetString(d, o, len));
            o += len;
        }

        int qtype = o + 2 <= d.Length ? U16(d, o) : 0;
        string type = qtype switch
        {
            1 => "A", 2 => "NS", 5 => "CNAME", 6 => "SOA", 12 => "PTR", 15 => "MX",
            16 => "TXT", 28 => "AAAA", 33 => "SRV", 255 => "ANY", _ => qtype.ToString()
        };
        return $"{(response ? "Resposta" : "Consulta")} {type} {name}";
    }

    internal static string ObterInformacaoDhcp(byte[] d, int p)
    {
        if (d.Length < p + 240) return "DHCP/BOOTP truncado";

        int op = d[p];
        var yiaddr = new IPAddress(d.AsSpan(p + 16, 4));
        string client = Mac(d, p + 28);
        string? type = null, hostname = null;
        IPAddress? server = null, requested = null;

        int o = p + 240;
        while (o + 2 <= d.Length)
        {
            int code = d[o];
            if (code == 255) break;
            if (code == 0) { o++; continue; }

            int len = d[o + 1];
            if (o + 2 + len > d.Length) break;

            switch (code)
            {
                case 53 when len >= 1:
                    type = d[o + 2] switch
                    {
                        1 => "Discover", 2 => "Offer", 3 => "Request", 4 => "Decline",
                        5 => "ACK", 6 => "NAK", 7 => "Release", 8 => "Inform", _ => "?"
                    };
                    break;
                case 54 when len == 4: server = new IPAddress(d.AsSpan(o + 2, 4)); break;
                case 50 when len == 4: requested = new IPAddress(d.AsSpan(o + 2, 4)); break;
                case 12: hostname = Encoding.ASCII.GetString(d, o + 2, len); break;
            }
            o += 2 + len;
        }

        var sb = new StringBuilder($"DHCP {type ?? (op == 1 ? "BOOTREQUEST" : "BOOTREPLY")}, cliente {client}");
        if (!yiaddr.Equals(IPAddress.Any)) sb.Append($", atribui {yiaddr}");
        if (requested is not null) sb.Append($", pede {requested}");
        if (server is not null) sb.Append($", servidor {server}");
        if (hostname is not null) sb.Append($", nome {hostname}");
        return sb.ToString();
    }

    private static QuadroDecodificado DecodificarIpv6(byte[] d, int p, string srcMac, string dstMac)
    {
        if (d.Length < p + 40) return F("IPv6", srcMac, dstMac, "IPv6 truncado");

        int next = d[p + 6];
        var src = new IPAddress(d.AsSpan(p + 8, 16));
        var dst = new IPAddress(d.AsSpan(p + 24, 16));
        int l4 = p + 40;

        while (next is 0 or 43 or 60 && d.Length >= l4 + 8)
        {
            next = d[l4];
            l4 += (d[l4 + 1] + 1) * 8;
        }

        switch (next)
        {
            case 58:
            {
                int type = d[l4];
                (string protocol, string info) = type switch
                {
                    133 => ("NDP", "Solicitação de roteador (RS)"),
                    134 => ("NDP", "Anúncio de roteador (RA)"),
                    135 => ("NDP", "Solicitação de vizinho (NS)"),
                    136 => ("NDP", "Anúncio de vizinho (NA)"),
                    130 or 131 or 132 or 143 => ("MLD", "Gerenciamento de grupos multicast IPv6"),
                    128 => ("ICMPv6", "Pedido de eco (ping)"),
                    129 => ("ICMPv6", "Resposta de eco (ping)"),
                    _ => ("ICMPv6", $"ICMPv6 tipo {type}")
                };
                return F(protocol, src.ToString(), dst.ToString(), info);
            }
            case 6:
            {
                ushort sp = U16(d, l4), dp = U16(d, l4 + 2);
                return F(ObterNomeDoProtocolo(TcpNames, sp, dp, "TCP") + " (v6)", $"[{src}]:{sp}", $"[{dst}]:{dp}", $"{sp} → {dp} [{FormatarBandeirasTcp(d[l4 + 13])}]");
            }
            case 17:
            {
                ushort sp = U16(d, l4), dp = U16(d, l4 + 2);
                bool dhcp6 = (sp is 546 or 547) || (dp is 546 or 547);
                string name = dhcp6 ? "DHCPv6" : ObterNomeDoProtocolo(UdpNames, sp, dp, "UDP");
                return F(name + " (v6)", $"[{src}]:{sp}", $"[{dst}]:{dp}", $"{sp} → {dp}");
            }
            case 89: return F("OSPFv3", src.ToString(), dst.ToString(), "Roteamento OSPFv3");
            default: return F($"IPv6/{next}", src.ToString(), dst.ToString(), $"Próximo cabeçalho {next}");
        }
    }
}
