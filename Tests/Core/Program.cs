using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Services;
using System.Buffers.Binary;

var testes = new (string Nome, Action Executar)[]
{
    ("Catálogo possui capacidades identificadas", TestarIdentificadores),
    ("Catálogo não contém descrições vazias", TestarDescricoes),
    ("Analisador óptico respeita limites configurados", TestarLimitesOpticos),
    ("Analisador DWDM calcula ocupação e conversão de frequência", TestarDwdm),
    ("Contratos aceitam dados IPv4 e IPv6", TestarEnderecos),
    ("Agregador aceita quadro Ethernet IPv4 e TCP", TestarQuadroIpv4),
    ("Agregador aceita quadro Ethernet com VLAN", TestarQuadroVlan),
    ("Agregador rejeita quadros truncados", TestarQuadroTruncado),
    ("Normalizador preserva Ethernet sem copiar", TestarNormalizadorEthernet),
    ("Normalizador preserva metadados de MAC físico", TestarMetadadosDeEnderecosFisicos),
    ("Decodificador não inventa MAC em enlaces sem endereço físico", TestarMacDesconhecido),
    ("Normalizador converte Linux Cooked v1", TestarNormalizadorLinuxCozidoV1),
    ("Normalizador converte Linux Cooked v2", TestarNormalizadorLinuxCozidoV2),
    ("Normalizador identifica IPv4 e IPv6 brutos", TestarNormalizadorIpBruto),
    ("Normalizador converte encapsulamento de loopback", TestarNormalizadorLoopback),
    ("Normalizador rejeita formatos truncados e desconhecidos", TestarNormalizadorInvalido),
    ("Normalizador valida IHL e comprimento IPv4", TestarCabecalhoIpv4Invalido),
    ("Normalizador valida cabeçalho IPv6 truncado", TestarCabecalhoIpv6Truncado),
    ("Normalizador respeita limite de tamanho", TestarLimiteDeTamanho),
    ("Normalizador converte loopback IPv6", TestarLoopbackIpv6)
};

int falhas = 0;
foreach (var teste in testes)
{
    try
    {
        teste.Executar();
        Console.WriteLine($"[OK] {teste.Nome}");
    }
    catch (Exception ex)
    {
        falhas++;
        Console.WriteLine($"[FALHA] {teste.Nome}: {ex.Message}");
    }
}

Console.WriteLine($"Resultado: {testes.Length - falhas}/{testes.Length} verificações aprovadas.");
return falhas == 0 ? 0 : 1;

static void TestarIdentificadores()
{
    var capacidades = CatalogoDeCapacidadesDaPlataforma.Consultar();
    Exigir(capacidades.Count >= 8, "O catálogo contém menos capacidades do que o esperado.");
    Exigir(capacidades.Select(c => c.Identificador).Distinct(StringComparer.Ordinal).Count() == capacidades.Count,
        "Existem identificadores repetidos.");
}

static void TestarDescricoes()
{
    var capacidades = CatalogoDeCapacidadesDaPlataforma.Consultar();
    Exigir(capacidades.All(c => !string.IsNullOrWhiteSpace(c.Descricao)), "Existe uma capacidade sem descrição.");
    Exigir(capacidades.All(c => Enum.IsDefined(c.Estado)), "Existe um estado de disponibilidade desconhecido.");
}

static void TestarEnderecos()
{
    var ipv4 = System.Net.IPAddress.Parse("192.0.2.1");
    var ipv6 = System.Net.IPAddress.Parse("2001:db8::1");
    var conexao4 = new ConexaoLocal("TCP", ipv4, 443, ipv6, 53000, "Established", 123, "processo-teste");
    var vizinho6 = new VizinhoDeRede(ipv6, "00:11:22:33:44:55", "eth0", "Reachable");
    Exigir(conexao4.EnderecoLocal.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork, "IPv4 não foi preservado.");
    Exigir(conexao4.EnderecoRemoto?.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6, "IPv6 não foi preservado.");
    Exigir(vizinho6.Endereco.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6, "Vizinho IPv6 não foi preservado.");
}

static void Exigir(bool condicao, string mensagem)
{
    if (!condicao) throw new InvalidOperationException(mensagem);
}

static void TestarQuadroIpv4()
{
    var agregador = new AgregadorDeTrafego();
    byte[] quadro = CriarQuadroEthernet(false);
    Exigir(agregador.AdicionarQuadroEthernet(quadro), "O quadro Ethernet IPv4 foi rejeitado.");
    Exigir(Interlocked.Read(ref agregador.TotalPackets) == 1, "O contador de pacotes não foi atualizado.");
    Exigir(agregador.ObterInstantaneo(1).Count == 2, "Os dois endereços IPv4 não foram contabilizados.");
    Exigir(agregador.ObterPrincipaisPortas(4).Any(p => p.Port == 443 && p.Protocol == "TCP"), "A porta TCP de destino não foi contabilizada.");
}

static void TestarQuadroVlan()
{
    var agregador = new AgregadorDeTrafego();
    byte[] quadro = CriarQuadroEthernet(true);
    Exigir(agregador.AdicionarQuadroEthernet(quadro), "O quadro 802.1Q foi rejeitado.");
    Exigir(Interlocked.Read(ref agregador.TotalPackets) == 1, "O quadro VLAN não foi contabilizado.");
}

static void TestarQuadroTruncado()
{
    var agregador = new AgregadorDeTrafego();
    Exigir(!agregador.AdicionarQuadroEthernet(new byte[12]), "Quadro menor que o cabeçalho Ethernet foi aceito.");
    Exigir(Interlocked.Read(ref agregador.TotalPackets) == 0, "Quadro inválido alterou os contadores.");
}

static byte[] CriarQuadroEthernet(bool vlan)
{
    int cabecalho = vlan ? 18 : 14;
    byte[] quadro = new byte[cabecalho + 40];
    quadro[0] = 0x00; quadro[6] = 0x02;
    if (vlan)
    {
        BinaryPrimitives.WriteUInt16BigEndian(quadro.AsSpan(12, 2), 0x8100);
        BinaryPrimitives.WriteUInt16BigEndian(quadro.AsSpan(14, 2), 100);
        BinaryPrimitives.WriteUInt16BigEndian(quadro.AsSpan(16, 2), 0x0800);
    }
    else BinaryPrimitives.WriteUInt16BigEndian(quadro.AsSpan(12, 2), 0x0800);

    Span<byte> ip = quadro.AsSpan(cabecalho, 40);
    ip[0] = 0x45;
    BinaryPrimitives.WriteUInt16BigEndian(ip.Slice(2, 2), 40);
    ip[8] = 64; ip[9] = 6;
    ip[12] = 192; ip[13] = 0; ip[14] = 2; ip[15] = 10;
    ip[16] = 198; ip[17] = 51; ip[18] = 100; ip[19] = 20;
    BinaryPrimitives.WriteUInt16BigEndian(ip.Slice(20, 2), 53000);
    BinaryPrimitives.WriteUInt16BigEndian(ip.Slice(22, 2), 443);
    return quadro;
}

static void TestarNormalizadorEthernet()
{
    byte[] quadro = CriarQuadroEthernet(false);
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(1, quadro, out var normalizado, out var motivo), motivo);
    Exigir(ReferenceEquals(quadro, normalizado), "Quadro Ethernet foi copiado desnecessariamente.");
}

static void TestarMetadadosDeEnderecosFisicos()
{
    byte[] ethernet = CriarQuadroEthernet(false);
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(1, ethernet, out _, out _, out bool origemEthernet, out bool destinoEthernet),
        "Quadro Ethernet válido foi rejeitado.");
    Exigir(origemEthernet && destinoEthernet, "Endereços físicos Ethernet não foram identificados.");

    byte[] ip = CriarPacoteIpv4();
    byte[] cozido = new byte[16 + ip.Length];
    BinaryPrimitives.WriteUInt16BigEndian(cozido.AsSpan(2, 2), 1);
    BinaryPrimitives.WriteUInt16BigEndian(cozido.AsSpan(4, 2), 6);
    new byte[] { 0x02, 0x11, 0x22, 0x33, 0x44, 0x55 }.CopyTo(cozido, 6);
    BinaryPrimitives.WriteUInt16BigEndian(cozido.AsSpan(14, 2), 0x0800);
    ip.CopyTo(cozido, 16);
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(113, cozido, out _, out _, out bool origemCozido, out bool destinoCozido),
        "Linux Cooked válido foi rejeitado.");
    Exigir(origemCozido && !destinoCozido, "Linux Cooked deve identificar somente o endereço de origem.");
    byte[] cozidoL2 = new byte[18];
    BinaryPrimitives.WriteUInt16BigEndian(cozidoL2.AsSpan(2, 2), 1);
    BinaryPrimitives.WriteUInt16BigEndian(cozidoL2.AsSpan(4, 2), 6);
    new byte[] { 0x02, 0x11, 0x22, 0x33, 0x44, 0x55 }.CopyTo(cozidoL2, 6);
    BinaryPrimitives.WriteUInt16BigEndian(cozidoL2.AsSpan(14, 2), 0x88B5);
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(113, cozidoL2, out var quadroCozido, out var motivoCozido,
        out bool origemCozidoConhecida, out bool destinoCozidoConhecido), motivoCozido);
    var decodificadoCozido = DecodificadorDeQuadros.Decodificar(
        quadroCozido, "eth0", origemCozidoConhecida, destinoCozidoConhecido);
    Exigir(decodificadoCozido?.Source == "02:11:22:33:44:55" && decodificadoCozido.Destination == "—",
        "Linux Cooked deve preservar MAC de origem e marcar destino como desconhecido.");

    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(12, ip, out _, out _, out bool origemBruto, out bool destinoBruto),
        "Pacote IP bruto válido foi rejeitado.");
    Exigir(!origemBruto && !destinoBruto, "Pacote IP bruto não contém endereços MAC físicos.");
}

static void TestarMacDesconhecido()
{
    byte[] ipv4 = CriarPacoteIpv4();
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(12, ipv4, out var quadro, out var motivo,
        out bool origemConhecida, out bool destinoConhecido), motivo);
    var decodificado = DecodificadorDeQuadros.Decodificar(quadro, "captura-teste", origemConhecida, destinoConhecido);
    Exigir(decodificado is not null, "Quadro IP normalizado não foi decodificado.");
    Exigir(decodificado!.Source.StartsWith("192.0.2.10", StringComparison.Ordinal)
        && decodificado.Destination.StartsWith("198.51.100.20", StringComparison.Ordinal),
        "O decodificador não preservou os endpoints IP do pacote bruto.");
    Exigir(!decodificado.Source.Contains("00:00:00:00:00:00", StringComparison.Ordinal)
        && !decodificado.Destination.Contains("00:00:00:00:00:00", StringComparison.Ordinal),
        "Um MAC sintético foi exposto como endpoint de rede.");

    byte[] multicast = CriarPacoteIpv4();
    multicast[16] = 224;
    multicast[17] = 0;
    multicast[18] = 0;
    multicast[19] = 1;
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(12, multicast, out var quadroMulticast, out var motivoMulticast,
        out bool origemMulticastConhecida, out bool destinoMulticastConhecido), motivoMulticast);
    var decodificadoMulticast = DecodificadorDeQuadros.Decodificar(
        quadroMulticast, "captura-teste", origemMulticastConhecida, destinoMulticastConhecido);
    Exigir(decodificadoMulticast?.HostMac is null,
        "O endereço MAC sintético foi associado a um host multicast.");
}

static void TestarNormalizadorLinuxCozidoV1()
{
    byte[] ip = CriarPacoteIpv4();
    byte[] cozido = new byte[16 + ip.Length];
    BinaryPrimitives.WriteUInt16BigEndian(cozido.AsSpan(2, 2), 1);
    BinaryPrimitives.WriteUInt16BigEndian(cozido.AsSpan(4, 2), 6);
    new byte[] { 0x02, 0x11, 0x22, 0x33, 0x44, 0x55 }.CopyTo(cozido, 6);
    BinaryPrimitives.WriteUInt16BigEndian(cozido.AsSpan(14, 2), 0x0800);
    ip.CopyTo(cozido, 16);

    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(113, cozido, out var ethernet, out var motivo), motivo);
    Exigir(ethernet.Length == 14 + ip.Length, "Tamanho Ethernet convertido incorreto.");
    Exigir(BinaryPrimitives.ReadUInt16BigEndian(ethernet.AsSpan(12, 2)) == 0x0800, "EtherType não foi preservado.");
    Exigir(ethernet.AsSpan(6, 6).SequenceEqual(new byte[] { 0x02, 0x11, 0x22, 0x33, 0x44, 0x55 }), "Endereço de origem não foi convertido.");
    Exigir(ethernet.AsSpan(14).SequenceEqual(ip), "Payload IP foi alterado.");
}

static void TestarNormalizadorLinuxCozidoV2()
{
    byte[] ip = CriarPacoteIpv4();
    byte[] cozido = new byte[20 + ip.Length];
    BinaryPrimitives.WriteUInt16BigEndian(cozido.AsSpan(0, 2), 0x0800);
    BinaryPrimitives.WriteUInt16BigEndian(cozido.AsSpan(8, 2), 1);
    cozido[11] = 6;
    new byte[] { 0x02, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE }.CopyTo(cozido, 12);
    ip.CopyTo(cozido, 20);

    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(276, cozido, out var ethernet, out var motivo), motivo);
    Exigir(BinaryPrimitives.ReadUInt16BigEndian(ethernet.AsSpan(12, 2)) == 0x0800, "EtherType do cabeçalho v2 incorreto.");
    Exigir(ethernet.AsSpan(6, 6).SequenceEqual(new byte[] { 0x02, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE }), "Endereço de origem do cabeçalho v2 incorreto.");
    Exigir(ethernet.AsSpan(14).SequenceEqual(ip), "Payload do cabeçalho v2 foi alterado.");
}

static void TestarNormalizadorIpBruto()
{
    byte[] ipv4 = CriarPacoteIpv4();
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(12, ipv4, out var quadro4, out var motivo4), motivo4);
    Exigir(BinaryPrimitives.ReadUInt16BigEndian(quadro4.AsSpan(12, 2)) == 0x0800, "IPv4 bruto não recebeu EtherType IPv4.");

    byte[] ipv6 = new byte[40];
    ipv6[0] = 0x60;
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(12, ipv6, out var quadro6, out var motivo6), motivo6);
    Exigir(BinaryPrimitives.ReadUInt16BigEndian(quadro6.AsSpan(12, 2)) == 0x86DD, "IPv6 bruto não recebeu EtherType IPv6.");
}

static void TestarNormalizadorInvalido()
{
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(113, new byte[15], out _, out _), "Linux Cooked v1 truncado foi aceito.");
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(276, new byte[19], out _, out _), "Linux Cooked v2 truncado foi aceito.");
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(12, [0x70], out _, out _), "Pacote IP bruto com versão inválida foi aceito.");
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(999, new byte[64], out _, out _), "Tipo de enlace desconhecido foi aceito.");
}

static byte[] CriarPacoteIpv4()
{
    byte[] pacote = new byte[40];
    pacote[0] = 0x45;
    BinaryPrimitives.WriteUInt16BigEndian(pacote.AsSpan(2, 2), 40);
    pacote[8] = 64;
    pacote[9] = 6;
    pacote[12] = 192;
    pacote[13] = 0;
    pacote[14] = 2;
    pacote[15] = 10;
    pacote[16] = 198;
    pacote[17] = 51;
    pacote[18] = 100;
    pacote[19] = 20;
    BinaryPrimitives.WriteUInt16BigEndian(pacote.AsSpan(20, 2), 53000);
    BinaryPrimitives.WriteUInt16BigEndian(pacote.AsSpan(22, 2), 443);
    return pacote;
}

static void TestarNormalizadorLoopback()
{
    byte[] ip = CriarPacoteIpv4();
    byte[] nulo = new byte[4 + ip.Length];
    BitConverter.TryWriteBytes(nulo.AsSpan(0, 4), 2);
    ip.CopyTo(nulo, 4);
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(0, nulo, out var ethernetNulo, out var motivoNulo), motivoNulo);
    Exigir(BinaryPrimitives.ReadUInt16BigEndian(ethernetNulo.AsSpan(12, 2)) == 0x0800, "DLT_NULL não foi convertido para Ethernet IPv4.");

    byte[] retorno = new byte[4 + ip.Length];
    BinaryPrimitives.WriteUInt32BigEndian(retorno.AsSpan(0, 4), 2);
    ip.CopyTo(retorno, 4);
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(108, retorno, out var ethernetRetorno, out var motivoRetorno), motivoRetorno);
    Exigir(BinaryPrimitives.ReadUInt16BigEndian(ethernetRetorno.AsSpan(12, 2)) == 0x0800, "DLT_LOOP não foi convertido para Ethernet IPv4.");
}

static void TestarCabecalhoIpv4Invalido()
{
    byte[] ihlInvalido = CriarPacoteIpv4();
    ihlInvalido[0] = 0x44;
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(12, ihlInvalido, out _, out _), "IHL IPv4 menor que cinco foi aceito.");

    byte[] cabecalhoEstendidoTruncado = CriarPacoteIpv4();
    cabecalhoEstendidoTruncado[0] = 0x4F;
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(12, cabecalhoEstendidoTruncado, out _, out _), "Cabeçalho IPv4 com IHL maior que os dados capturados foi aceito.");

    byte[] comprimentoInvalido = CriarPacoteIpv4();
    BinaryPrimitives.WriteUInt16BigEndian(comprimentoInvalido.AsSpan(2, 2), 16);
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(12, comprimentoInvalido, out _, out _), "Comprimento total IPv4 menor que IHL foi aceito.");
}

static void TestarCabecalhoIpv6Truncado()
{
    byte[] ipv6Truncado = new byte[39];
    ipv6Truncado[0] = 0x60;
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(12, ipv6Truncado, out _, out _), "Cabeçalho IPv6 truncado foi aceito.");
}

static void TestarLimiteDeTamanho()
{
    byte[] grande = new byte[1_048_577];
    grande[0] = 0x45;
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(12, grande, out _, out _), "Quadro acima de 1 MiB foi aceito.");

    byte[] noLimite = new byte[1_048_576];
    noLimite[0] = 0x45;
    BinaryPrimitives.WriteUInt16BigEndian(noLimite.AsSpan(2, 2), 1_048_576);
    Exigir(!NormalizadorDeQuadrosCapturados.TentarNormalizar(12, noLimite, out _, out _),
        "Pacote convertido que excede 1 MiB após o cabeçalho sintético foi aceito.");
}

static void TestarLoopbackIpv6()
{
    byte[] ipv6 = new byte[40];
    ipv6[0] = 0x60;
    byte[] retorno = new byte[4 + ipv6.Length];
    BinaryPrimitives.WriteUInt32BigEndian(retorno.AsSpan(0, 4), 30);
    ipv6.CopyTo(retorno, 4);
    Exigir(NormalizadorDeQuadrosCapturados.TentarNormalizar(108, retorno, out var ethernet, out var motivo), motivo);
    Exigir(BinaryPrimitives.ReadUInt16BigEndian(ethernet.AsSpan(12, 2)) == 0x86DD, "Loopback IPv6 não recebeu EtherType IPv6.");
}

static void TestarLimitesOpticos()
{
    var analisador = new AnalisadorDeSaudeOptica();
    var leitura = new Netgatewaysaver.Models.LeituraOptica(Guid.NewGuid(),
        Netgatewaysaver.Models.TipoDeMetricaOptica.PotenciaRxDbm, -24, "dBm",
        DateTime.UtcNow, "teste");
    var limite = new Netgatewaysaver.Models.LimiteDeMetricaOptica(
        Netgatewaysaver.Models.TipoDeMetricaOptica.PotenciaRxDbm, -28, -25, -5, 0, "dBm");
    Exigir(analisador.Avaliar(leitura, limite).Severidade == Netgatewaysaver.Models.Severidade.Warning,
        "Potência abaixo do limite de atenção não foi classificada como aviso.");
    var leituraCritica = leitura with { Valor = -30 };
    Exigir(analisador.Avaliar(leituraCritica, limite).Severidade == Netgatewaysaver.Models.Severidade.Critical,
        "Potência abaixo do limite crítico não foi classificada como crítica.");
}

static void TestarDwdm()
{
    var analisador = new AnalisadorDeSaudeOptica();
    var canais = new[]
    {
        new Netgatewaysaver.Models.CanalDwdm("C1", 193.1, 1552.52, 50, 100_000_000_000, "QPSK", true),
        new Netgatewaysaver.Models.CanalDwdm("C2", 193.15, 1552.12, 50, 100_000_000_000, "QPSK", false)
    };
    var ocupacao = analisador.CalcularOcupacao(canais);
    Exigir(ocupacao.CanaisAtivos == 1 && Math.Abs(ocupacao.OcupacaoPercentual - 50) < 0.001,
        "Ocupação de canais DWDM incorreta.");
    double comprimento = AnalisadorDeSaudeOptica.ConverterFrequenciaParaComprimentoDeOnda(193.1);
    Exigir(Math.Abs(comprimento - 1552.524) < 0.01, "Conversão de frequência para comprimento de onda incorreta.");
}
