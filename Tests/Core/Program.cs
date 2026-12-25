using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Campo;
using Netgatewaysaver.Models;
using System.Buffers.Binary;

var testes = new (string Nome, Action Executar)[]
{
    ("Catálogo possui capacidades identificadas", TestarIdentificadores),
    ("Catálogo não contém descrições vazias", TestarDescricoes),
    ("Analisador óptico respeita limites configurados", TestarLimitesOpticos),
    ("Analisador DWDM calcula ocupação e conversão de frequência", TestarDwdm),
    ("Integridade de vínculos de campo", TestarIntegridadeDeVinculosDeCampo),
    ("Ingestão óptica rejeita unidade incompatível e timestamps inválidos", TestarIngestaoOptica),
    ("Ingestão óptica elimina duplicidade e detecta telemetria desatualizada", TestarAtualidadeOptica),
    ("Alarmes ópticos aplicam confirmação, histerese e ordenação temporal", TestarAlarmesOpticos),
    ("Inventário físico valida portas e conexões", TestarValidacaoDePortas),
    ("Mapa físico respeita sentido e confirmação das conexões", TestarCaminhoFisico),
    ("Falha de porta correlaciona circuitos, enlaces lógicos e canais DWDM", TestarImpactoDePorta),
    ("Contratos aceitam dados IPv4 e IPv6", TestarEnderecos),
    ("Simulador de contingência encontra caminho alternativo e prefixo BGP redundante", TestarSimulacaoDeContingencia),
    ("Simulador de contingência não inventa enlace ausente", TestarEnlaceAusenteNaContingencia),
    ("Simulador preserva custo e direção OSPF sem espelhar adjacência", TestarDirecionalidadeOspf),
    ("Simulador rejeita custo OSPF zero", TestarCustoOspfZero),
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
    ("Normalizador converte loopback IPv6", TestarLoopbackIpv6),
    ("Inventário PON valida coordenadas e ocupação de CTO", TestarValidacaoCto),
    ("Consulta geográfica seleciona CTOs dentro do trecho", TestarCtosNoRetangulo),
    ("Inventário OLT preserva identidade e contagem de portas PON", TestarInventarioOlt),
    ("Ordem de serviço percorre fluxo controlado até validação", TestarFluxoOrdemDeServico),
    ("Execução de campo exige técnico atribuído e registra histórico", TestarExecucaoDeCampo),
    ("Ordem de serviço impede transições inválidas e auto validação", TestarRegrasOrdemDeServico),
    ("Ordens e histórico sobrevivem à reabertura do repositório", TestarPersistenciaDeOrdens),
    ("Paginação de ordens usa cursor composto e rejeita cursor adulterado", TestarPaginacaoDeOrdens),
    ("Repositório rejeita atualização obsoleta por versão", TestarConflitoDeVersaoDeOrdem),
    ("Armazenamento de evidências calcula hash e bloqueia caminho externo", TestarArmazenamentoDeEvidencias)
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

static void TestarSimulacaoDeContingencia()
{
    var enlaces = new LigacaoDeRoteamento[]
    {
        new("10.0.0.1", "10.0.0.2", 10, 1_000_000_000, "OSPF", 7, "GigabitEthernet0/0/7"),
        new("10.0.0.2", "10.0.0.4", 10, 1_000_000_000, "OSPF", 8, "GigabitEthernet0/0/8"),
        new("10.0.0.1", "10.0.0.3", 20, 10_000_000_000, "OSPF", 9, "TenGigabitEthernet0/0/9"),
        new("10.0.0.3", "10.0.0.4", 20, 10_000_000_000, "OSPF", 10, "TenGigabitEthernet0/0/10")
    };
    var rotas = new EntradaDeRota[]
    {
        new("R1", "10.0.0.1", "203.0.113.0", "255.255.255.0", "10.0.0.2", 7, 10, "OSPF", "teste")
    };
    var bgp = new RotaBgp[]
    {
        new("R1", "10.0.0.2", "203.0.113.0/24", "10.0.0.2", "64501", "0", "100", true, "teste"),
        new("R1", "10.0.0.3", "203.0.113.0/24", "10.0.0.3", "64502", "0", "90", false, "teste")
    };

    var resultado = new AnalisadorDeContingencia().SimularFalhaDeEnlace(
        enlaces, rotas, bgp, "10.0.0.1", "10.0.0.2", "10.0.0.1", "10.0.0.4");

    Exigir(resultado.EnlaceEncontrado, "O enlace existente não foi reconhecido.");
    Exigir(resultado.EnlaceNoCaminhoPrincipal, "O enlace não foi identificado no caminho principal.");
    Exigir(resultado.CaminhoAlternativo is not null, "O caminho alternativo não foi encontrado.");
    Exigir(resultado.CaminhoAlternativo!.Nodes.SequenceEqual(new[] { "10.0.0.1", "10.0.0.3", "10.0.0.4" }),
        "O caminho alternativo calculado está incorreto.");
    Exigir(resultado.PrefixosRelacionados.Count == 1 && resultado.PrefixosRelacionados[0].QuantidadeDePeersAlternativos == 1,
        "O prefixo BGP redundante não foi correlacionado corretamente.");
    Exigir(resultado.Observacoes.Any(o => o.Contains("FIB", StringComparison.OrdinalIgnoreCase)),
        "A análise não alertou que a FIB precisa ser confirmada.");
}

static void TestarCustoOspfZero()
{
    var enlace = new LigacaoDeRoteamento("10.0.0.1", "10.0.0.2", 0, 1_000_000_000, "OSPF");
    var resultado = new AnalisadorDeContingencia().SimularFalhaDeEnlace(
        [enlace], Array.Empty<EntradaDeRota>(), Array.Empty<RotaBgp>(),
        "10.0.0.1", "10.0.0.2", "10.0.0.1", "10.0.0.2");
    Exigir(resultado.EnlaceEncontrado, "O enlace foi perdido da detecção por causa da métrica inválida.");
    Exigir(resultado.CaminhoPrincipal is null, "O custo OSPF zero foi aceito no cálculo.");
    Exigir(resultado.Observacoes.Any(o => o.Contains("custo de saída positivo", StringComparison.OrdinalIgnoreCase)),
        "A métrica OSPF inválida não foi explicada ao operador.");
}

static void TestarDirecionalidadeOspf()
{
    var enlaceSomenteRetorno = new LigacaoDeRoteamento("10.0.0.2", "10.0.0.1", 7, 1_000_000_000, "OSPF");
    var resultado = new AnalisadorDeContingencia().SimularFalhaDeEnlace(
        [enlaceSomenteRetorno], Array.Empty<EntradaDeRota>(), Array.Empty<RotaBgp>(),
        "10.0.0.1", "10.0.0.2", "10.0.0.1", "10.0.0.2");
    Exigir(resultado.EnlaceEncontrado, "O enlace físico não foi reconhecido pela adjacência reversa.");
    Exigir(resultado.CaminhoPrincipal is null, "O simulador inventou uma aresta de retorno e espelhou o custo OSPF.");
}

static void TestarEnlaceAusenteNaContingencia()
{
    var resultado = new AnalisadorDeContingencia().SimularFalhaDeEnlace(
        Array.Empty<LigacaoDeRoteamento>(), Array.Empty<EntradaDeRota>(), Array.Empty<RotaBgp>(),
        "10.0.0.1", "10.0.0.2");
    Exigir(!resultado.EnlaceEncontrado, "Um enlace não coletado foi tratado como existente.");
    Exigir(resultado.CaminhoAlternativo is null, "Foi inventado um caminho alternativo para enlace ausente.");
}


static void TestarValidacaoDePortas()
{
    var ponto = new PontoFisicoDeRede(Guid.NewGuid(), "POP-01", TipoDePontoFisico.Pop, "São Paulo");
    var porta = new PortaFisicaInventariada(Guid.NewGuid(), ponto.Id, "TenGigabitEthernet0/0/0", "Cisco", "NCS", MeioFisicoDePorta.FibraMonomodo, IfName: "Te0/0/0", IfIndex: 10, AtualizadoEmUtc: DateTime.UtcNow);
    var conexao = new ConexaoFisicaInventariada(Guid.NewGuid(), porta.Id, Guid.NewGuid(), TipoDeConexaoFisica.Fibra, SentidoDaConexaoFisica.Bidirecional, OrigemDeEvidenciaTopologica.InventarioManual, 1, DateTime.UtcNow, true);
    var resultado = new CorrelacionadorDeTopologiaFisica().Validar([ponto], [porta], [conexao]);
    Exigir(!resultado.Valido, "Conexão com porta de destino inexistente deveria ser rejeitada.");
    Exigir(resultado.Erros.Count > 0, "Validação deveria explicar a referência inválida.");
}

static void TestarCaminhoFisico()
{
    var portaA = new PortaFisicaInventariada(Guid.NewGuid(), Guid.NewGuid(), "A", "Huawei", "OSN", MeioFisicoDePorta.FibraMonomodo);
    var portaB = new PortaFisicaInventariada(Guid.NewGuid(), Guid.NewGuid(), "B", "Huawei", "OSN", MeioFisicoDePorta.FibraMonomodo);
    var portaC = new PortaFisicaInventariada(Guid.NewGuid(), Guid.NewGuid(), "C", "Cisco", "NCS", MeioFisicoDePorta.FibraMonomodo);
    var conexaoAB = new ConexaoFisicaInventariada(Guid.NewGuid(), portaA.Id, portaB.Id, TipoDeConexaoFisica.Fibra, SentidoDaConexaoFisica.Bidirecional, OrigemDeEvidenciaTopologica.NmsOptico, 0.95, DateTime.UtcNow, true);
    var conexaoBC = new ConexaoFisicaInventariada(Guid.NewGuid(), portaB.Id, portaC.Id, TipoDeConexaoFisica.Dwdm, SentidoDaConexaoFisica.Unidirecional, OrigemDeEvidenciaTopologica.ApiFabricante, 0.8, DateTime.UtcNow, false);
    var correlacionador = new CorrelacionadorDeTopologiaFisica();
    var portas = new[] { portaA, portaB, portaC };
    var caminho = correlacionador.EncontrarCaminho(portaA.Id, portaC.Id, portas, [conexaoAB, conexaoBC]);
    Exigir(caminho.Encontrado && caminho.Trechos.Count == 2, "Caminho físico válido não foi encontrado.");
    Exigir(!caminho.TodosOsTrechosConfirmados, "Caminho com conexão inferida não pode ser marcado como totalmente confirmado.");
    var somenteConfirmadas = correlacionador.EncontrarCaminho(portaA.Id, portaC.Id, portas, [conexaoAB, conexaoBC], true);
    Exigir(!somenteConfirmadas.Encontrado, "O caminho não pode atravessar conexão não confirmada quando esse filtro está ativo.");
    var desconhecida = conexaoAB with { Sentido = SentidoDaConexaoFisica.Desconhecido };
    var semSentido = correlacionador.EncontrarCaminho(portaB.Id, portaA.Id, portas, [desconhecida]);
    Exigir(!semSentido.Encontrado, "Sentido desconhecido não pode ser presumido como bidirecional.");
}


static void TestarImpactoDePorta()
{
    var elementoOptico = Guid.NewGuid();
    var portaA = new PortaFisicaInventariada(Guid.NewGuid(), Guid.NewGuid(), "1/1/1", "Huawei", "OSN", MeioFisicoDePorta.FibraMonomodo, ElementoOpticoId: elementoOptico, IdentificadorDoCanalDwdm: "C96");
    var portaB = new PortaFisicaInventariada(Guid.NewGuid(), Guid.NewGuid(), "1/1/2", "Huawei", "OSN", MeioFisicoDePorta.FibraMonomodo, ElementoOpticoId: elementoOptico, IdentificadorDoCanalDwdm: "C96");
    var conexao = new ConexaoFisicaInventariada(Guid.NewGuid(), portaA.Id, portaB.Id, TipoDeConexaoFisica.Dwdm, SentidoDaConexaoFisica.Bidirecional, OrigemDeEvidenciaTopologica.NmsOptico, 1, DateTime.UtcNow, true, IdentificadorDoCircuito: "CIR-100");
    var enlace = new EnlaceInventariado(Guid.NewGuid(), portaA.Id, portaB.Id, CamadaDeRede.L2, "Ethernet", 100_000_000_000, null, null, "CIR-100", OrigemDeEvidenciaTopologica.NmsOptico, 1, DateTime.UtcNow, true);
    var resultado = new AnalisadorDeImpactoFisico().AnalisarFalhaDePorta(portaA.Id, [portaA, portaB], [conexao], [enlace]);
    Exigir(resultado.ConexoesFisicasAfetadas.Contains(conexao.Id), "A conexão física afetada não foi identificada.");
    Exigir(resultado.EnlacesLogicosAfetados.Contains(enlace.Id), "O enlace lógico associado ao circuito não foi correlacionado.");
    Exigir(resultado.CanaisDwdmAfetados.Contains("C96"), "O canal DWDM não foi identificado.");
}


static void TestarIngestaoOptica()
{
    var agora = DateTime.UtcNow;
    var id = Guid.NewGuid();
    var boa = new LeituraOpticaRecebida(
        new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -12.5, "dBm", agora, "SNMPv3"),
        "pop01", "sample-1", agora);
    var unidadeRuim = boa with { Leitura = boa.Leitura with { Unidade = "mW" }, IdentificadorDaAmostra = "sample-2" };
    var processador = new ProcessadorDeTelemetriaOptica();
    var resultado = processador.ValidarLote([boa, unidadeRuim], agora, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(10));
    Exigir(resultado.Aceitas.Count == 1, "A leitura válida deveria ser aceita.");
    Exigir(resultado.Rejeitadas.Count == 1 && resultado.Rejeitadas[0].Estado == EstadoDaLeituraOptica.UnidadeIncompativel,
        "A unidade incompatível deveria ser rejeitada sem conversão implícita.");
}

static void TestarAtualidadeOptica()
{
    var agora = DateTime.UtcNow;
    var id = Guid.NewGuid();
    var amostras = new[]
    {
        new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -10, "dBm", agora.AddMinutes(-4), "NMS"),
        new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -13, "dBm", agora.AddMinutes(-2), "NMS")
    };
    var processador = new ProcessadorDeTelemetriaOptica();
    var lote = new LeituraOpticaRecebida(amostras[0], "nms", "sample-x", agora);
    var duplicado = processador.ValidarLote([lote, lote], agora, TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(5));
    Exigir(duplicado.Aceitas.Count == 1 && duplicado.Duplicadas == 1, "Amostra repetida no lote não foi deduplicada.");
    var estado = processador.AvaliarAtualidade(id, TipoDeMetricaOptica.PotenciaRxDbm, amostras,
        agora, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10));
    Exigir(estado.Desatualizada, "A telemetria deveria ser marcada como desatualizada.");
    Exigir(estado.VariacaoAbsoluta == -3, "A tendência de potência não foi calculada corretamente.");
}


static void TestarAlarmesOpticos()
{
    var agora = DateTime.UtcNow;
    var id = Guid.NewGuid();
    var politica = new PoliticaDeAlarmeOptico(
        new LimiteDeMetricaOptica(TipoDeMetricaOptica.PotenciaRxDbm, -25, -22, -8, -5, "dBm"),
        1.0, 2, 2, TimeSpan.FromMinutes(2));
    var avaliador = new AvaliadorDeAlarmesOpticos();
    var primeira = avaliador.Avaliar(new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -23, "dBm", agora, "NMS"), politica);
    Exigir(primeira.SeveridadeAtual == Severidade.Ok && !primeira.TransicaoConfirmada, "Um único ponto não deve ativar o alarme.");
    var segunda = avaliador.Avaliar(new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -23, "dBm", agora.AddSeconds(30), "NMS"), politica);
    Exigir(segunda.SeveridadeAtual == Severidade.Warning && segunda.TransicaoConfirmada, "Duas amostras consecutivas devem confirmar o aviso.");
    var dentroDaHisterese = avaliador.Avaliar(new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -21.5, "dBm", agora.AddSeconds(60), "NMS"), politica);
    Exigir(dentroDaHisterese.SeveridadeAtual == Severidade.Warning, "A histerese deve evitar oscilação prematura.");
    var limpeza1 = avaliador.Avaliar(new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -20, "dBm", agora.AddSeconds(90), "NMS"), politica);
    var limpeza2 = avaliador.Avaliar(new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -20, "dBm", agora.AddSeconds(120), "NMS"), politica);
    Exigir(limpeza2.SeveridadeAtual == Severidade.Ok && limpeza2.TransicaoConfirmada, "A limpeza deve exigir confirmação consecutiva.");
    var atrasada = avaliador.Avaliar(new LeituraOptica(id, TipoDeMetricaOptica.PotenciaRxDbm, -30, "dBm", agora.AddSeconds(100), "NMS"), politica);
    Exigir(atrasada.SeveridadeAtual == Severidade.Ok, "Amostra atrasada não pode reabrir o alarme.");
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

static void TestarValidacaoCto()
{
    var validador = new ValidadorDeInventarioPon();
    var cto = new CtoInventariada(Guid.NewGuid(), "CTO-001", "POP-CENTRO", "Rua de teste",
        -23.55, -46.63, OrigemDeCoordenada.GpsCampo, 760, 16, 8, EstadoDeCto.Ativa,
        Guid.NewGuid(), Guid.NewGuid(), "SPL-01", "ALIM-01", "DIST-01", -8.5, -17.2, DateTime.UtcNow);
    Exigir(validador.ValidarCto(cto).Valido, "CTO válida foi rejeitada.");
    Exigir(!validador.ValidarCto(cto with { Latitude = 120 }).Valido, "Latitude fora do intervalo foi aceita.");
    Exigir(!validador.ValidarCto(cto with { PortasOcupadas = 17 }).Valido, "Ocupação superior à capacidade foi aceita.");
}

static void TestarCtosNoRetangulo()
{
    var validador = new ValidadorDeInventarioPon();
    CtoInventariada Criar(double lat, double lon, string id) => new(Guid.NewGuid(), id, "POP", "local",
        lat, lon, OrigemDeCoordenada.GpsCampo, null, 8, 2, EstadoDeCto.Ativa, null, null,
        null, null, null, null, null, DateTime.UtcNow);
    var ctos = new[] { Criar(-23.5, -46.6, "A"), Criar(-22.0, -45.0, "B") };
    var resultado = validador.DentroDoRetangulo(ctos, -24, -47, -23, -46);
    Exigir(resultado.Count == 1 && resultado[0].Identificador == "A", "Filtro geográfico retornou CTOs incorretas.");
}

static void TestarInventarioOlt()
{
    var olt = new OltInventariada(Guid.NewGuid(), "OLT-POP01", "Huawei", "MA5800", "OLT-001",
        "POP-CENTRO", "192.0.2.10", 16, 128, DateTime.UtcNow, "release-controlada");
    var porta = new PortaPonInventariada(Guid.NewGuid(), olt.Id, "0/1/0", TecnologiaPon.Gpon,
        0, 1, 64, 61, 4.8, -21.4, EstadoDePortaPon.Ativa, "perfil-pon-01", DateTime.UtcNow);
    Exigir(porta.OltId == olt.Id && porta.OnuOnline <= porta.OnuRegistradas,
        "Associação da porta PON ou contagem de ONUs inconsistente.");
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


static void TestarIntegridadeDeVinculosDeCampo()
{
    var repositorio = new RepositorioEmMemoriaDeOrdensDeServico();
    var servico = new ServicoDeOrdensDeServico(repositorio, (_, _) => { });
    var noc = new AtorOperacional(Guid.NewGuid(), "noc-integridade", "NOC");
    var tecnico = new AtorOperacional(Guid.NewGuid(), "campo-integridade", "SuporteDeCampo");
    var ordemA = servico.Abrir("Inspecao do enlace A", "Inspecionar enlace óptico entre POP e CTO no setor norte.", TipoDeAtividadeDeCampo.Inspecao, noc);
    var ordemB = servico.Abrir("Inspecao do enlace B", "Inspecionar enlace óptico entre POP e CTO no setor sul.", TipoDeAtividadeDeCampo.Inspecao, noc);
    servico.Atribuir(ordemA.Id, tecnico.Id, tecnico.Nome, noc);
    servico.Atribuir(ordemB.Id, tecnico.Id, tecnico.Nome, noc);
    servico.AlterarEstado(ordemA.Id, EstadoDaOrdemDeServico.EmExecucao, "Início da inspeção A.", tecnico);
    servico.AlterarEstado(ordemB.Id, EstadoDaOrdemDeServico.EmExecucao, "Início da inspeção B.", tecnico);
    var execucaoA = servico.RegistrarExecucao(ordemA.Id, "Inspeção física", "Sem anomalias", tecnico);
    bool vinculoMedicaoBloqueado = false;
    try { servico.RegistrarMedicao(ordemB.Id, "PotenciaRx", -18.0, "dBm", "Power meter", "CTO-B", tecnico, execucaoId: execucaoA.Id); }
    catch (ArgumentException) { vinculoMedicaoBloqueado = true; }
    Exigir(vinculoMedicaoBloqueado, "Medição aceitou execução pertencente a outra ordem.");
    bool valorInvalidoBloqueado = false;
    try { servico.RegistrarMedicao(ordemA.Id, "PotenciaRx", double.NaN, "dBm", "Power meter", "CTO-A", tecnico); }
    catch (ArgumentOutOfRangeException) { valorInvalidoBloqueado = true; }
    Exigir(valorInvalidoBloqueado, "Medição aceitou valor não finito.");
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

static void TestarFluxoOrdemDeServico()
{
    var repositorio = new RepositorioEmMemoriaDeOrdensDeServico();
    var servico = new ServicoDeOrdensDeServico(repositorio, (_, _) => { });
    var noc = new AtorOperacional(Guid.NewGuid(), "noc.teste", "NOC");
    var tecnico = new AtorOperacional(Guid.NewGuid(), "campo.teste", "SuporteDeCampo");
    var ordem = servico.Abrir("Reparo de enlace", "Inspecionar enlace óptico no trecho POP-01 até CTO-22.", TipoDeAtividadeDeCampo.ReparoDeFibra, noc);
    servico.Atribuir(ordem.Id, tecnico.Id, tecnico.Nome, noc);
    servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.EmDeslocamento, "Equipe iniciou deslocamento.", tecnico);
    servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.EmExecucao, "Equipe chegou ao local.", tecnico);
    servico.RegistrarExecucao(ordem.Id, "Inspeção e limpeza de conector", "Sinal restabelecido", tecnico, "Conector contaminado", "Limpeza e reconexão", latitude: -23.55, longitude: -46.63);
    servico.RegistrarMedicao(ordem.Id, "PotenciaRx", -18.4, "dBm", "Power meter", "CTO-22", tecnico);
    servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.Concluida, "Serviço executado e medido.", tecnico);
    servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.Validada, "NOC conferiu evidências e medição.", noc);
    var resumo = servico.Consultar(ordem.Id, noc);
    Exigir(resumo.Ordem.Estado == EstadoDaOrdemDeServico.Validada, "Ordem não chegou ao estado validado.");
    Exigir(resumo.Historico.Select(x => x.Sequencia).SequenceEqual(Enumerable.Range(1, resumo.Historico.Count).Select(x => (long)x)), "Sequência do histórico não é contínua.");
    Exigir(resumo.Execucoes.Count == 1 && resumo.Medicoes.Count == 1, "Execução ou medição não foi persistida no repositório.");
}

static void TestarExecucaoDeCampo()
{
    var repositorio = new RepositorioEmMemoriaDeOrdensDeServico();
    var servico = new ServicoDeOrdensDeServico(repositorio, (_, _) => { });
    var noc = new AtorOperacional(Guid.NewGuid(), "noc", "NOC");
    var tecnico = new AtorOperacional(Guid.NewGuid(), "tecnico", "SuporteDeCampo");
    var outro = new AtorOperacional(Guid.NewGuid(), "outro", "SuporteDeCampo");
    var ordem = servico.Abrir("Ativação de cliente", "Ativar circuito e validar potência óptica no endereço.", TipoDeAtividadeDeCampo.Ativacao, noc);
    servico.Atribuir(ordem.Id, tecnico.Id, tecnico.Nome, noc);
    servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.EmExecucao, "Início do serviço.", tecnico);
    bool bloqueado = false;
    try { servico.RegistrarExecucao(ordem.Id, "Ativação", "Concluído", outro); }
    catch (UnauthorizedAccessException) { bloqueado = true; }
    Exigir(bloqueado, "Técnico não atribuído conseguiu registrar execução.");
}

static void TestarRegrasOrdemDeServico()
{
    var repositorio = new RepositorioEmMemoriaDeOrdensDeServico();
    var servico = new ServicoDeOrdensDeServico(repositorio, (_, _) => { });
    var tecnico = new AtorOperacional(Guid.NewGuid(), "tecnico", "SuporteDeCampo");
    var ordem = servico.Abrir("Inspeção de OLT", "Inspecionar portas PON e registrar anomalias encontradas.", TipoDeAtividadeDeCampo.Inspecao, tecnico);
    bool transicaoBloqueada = false;
    try { servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.Validada, "Validar", tecnico); }
    catch (InvalidOperationException) { transicaoBloqueada = true; }
    Exigir(transicaoBloqueada, "Transição direta de aberta para validada foi aceita.");
    servico.Atribuir(ordem.Id, tecnico.Id, tecnico.Nome, tecnico);
    servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.EmExecucao, "Início", tecnico);
    servico.RegistrarExecucao(ordem.Id, "Inspeção", "Falha encontrada", tecnico);
    var pendencia = servico.RegistrarPendencia(ordem.Id, "Substituir módulo óptico com falha.", SeveridadeDaPendencia.Alta, "Equipe de manutenção", tecnico);
    bool conclusaoBloqueada = false;
    try { servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.Concluida, "Concluir com pendência", tecnico); }
    catch (InvalidOperationException) { conclusaoBloqueada = true; }
    Exigir(conclusaoBloqueada, "Conclusão com pendência alta aberta foi aceita.");
    servico.ResolverPendencia(ordem.Id, pendencia.Id, "Módulo substituído e potência validada.", tecnico);
    servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.Concluida, "Concluída", tecnico);
    bool autoValidacaoBloqueada = false;
    try { servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.Validada, "Validação", tecnico); }
    catch (UnauthorizedAccessException) { autoValidacaoBloqueada = true; }
    Exigir(autoValidacaoBloqueada, "Técnico validou a própria ordem.");
}

static void TestarPersistenciaDeOrdens()
{
    var pasta = Path.Combine(Path.GetTempPath(), "Netgatewaysaver-Testes", Guid.NewGuid().ToString("N"));
    var caminho = Path.Combine(pasta, "ordens.json");
    try
    {
        var repositorio = new RepositorioJsonDeOrdensDeServico(caminho);
        var servico = new ServicoDeOrdensDeServico(repositorio, (_, _) => { });
        var ator = new AtorOperacional(Guid.NewGuid(), "noc.persistencia", "NOC");
        var ordem = servico.Abrir("Vistoria de rota", "Verificar caminho físico entre POP e ponto de distribuição.", TipoDeAtividadeDeCampo.Vistoria, ator);
        var reaberto = new RepositorioJsonDeOrdensDeServico(caminho);
        var resumo = reaberto.ObterResumo(ordem.Id);
        Exigir(resumo is not null && resumo.Ordem.Numero == ordem.Numero && resumo.Historico.Count == 1, "Ordem não foi recuperada após reabrir o repositório.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}


static void TestarPaginacaoDeOrdens()
{
    var repositorio = new RepositorioEmMemoriaDeOrdensDeServico();
    var servico = new ServicoDeOrdensDeServico(repositorio, (_, _) => { });
    var ator = new AtorOperacional(Guid.NewGuid(), "noc-paginacao", "NOC");
    servico.Abrir("Ordem de teste A", "Descrição operacional válida para paginação.", TipoDeAtividadeDeCampo.Inspecao, ator);
    servico.Abrir("Ordem de teste B", "Descrição operacional válida para paginação.", TipoDeAtividadeDeCampo.Inspecao, ator);
    servico.Abrir("Ordem de teste C", "Descrição operacional válida para paginação.", TipoDeAtividadeDeCampo.Inspecao, ator);

    var primeiraPagina = repositorio.Listar(2, null);
    Exigir(primeiraPagina.Count == 2, "Primeira página deveria conter dois registros.");
    var cursor = CursorDeOrdensDeServico.Criar(primeiraPagina[^1]);
    var segundaPagina = repositorio.Listar(2, cursor);
    Exigir(segundaPagina.Count == 1, "Segunda página deveria conter somente o registro restante.");
    Exigir(!primeiraPagina.Select(x => x.Id).Intersect(segundaPagina.Select(x => x.Id)).Any(), "A paginação repetiu uma ordem.");

    bool cursorInvalidoRejeitado = false;
    try { repositorio.Listar(10, "cursor-adulterado"); }
    catch (ArgumentException) { cursorInvalidoRejeitado = true; }
    Exigir(cursorInvalidoRejeitado, "Cursor adulterado foi aceito silenciosamente.");
}

static void TestarConflitoDeVersaoDeOrdem()
{
    var repositorio = new RepositorioEmMemoriaDeOrdensDeServico();
    var servico = new ServicoDeOrdensDeServico(repositorio, (_, _) => { });
    var ator = new AtorOperacional(Guid.NewGuid(), "noc-versao", "NOC");
    var ordem = servico.Abrir("Ordem concorrente", "Descrição operacional válida para concorrência.", TipoDeAtividadeDeCampo.Inspecao, ator);
    var atual = repositorio.Obter(ordem.Id)!;
    var atualizada = atual with { Versao = atual.Versao + 1, AtualizadaEmUtc = atual.AtualizadaEmUtc.AddSeconds(1) };
    var evento = new EventoDaOrdemDeServico(Guid.NewGuid(), ordem.Id, 0, "Teste", "Atualização de teste", ator.Id, ator.Nome, ator.Perfil, DateTimeOffset.UtcNow, null, null, null);
    repositorio.Atualizar(atualizada, evento);

    bool conflitoDetectado = false;
    try { repositorio.Atualizar(atualizada, evento); }
    catch (InvalidOperationException) { conflitoDetectado = true; }
    Exigir(conflitoDetectado, "Atualização obsoleta não foi rejeitada.");
}

static void TestarArmazenamentoDeEvidencias()
{
    var pasta = Path.Combine(Path.GetTempPath(), "Netgatewaysaver-Evidencias", Guid.NewGuid().ToString("N"));
    try
    {
        var armazenamento = new ArmazenadorLocalDeEvidencias(pasta);
        var bytes = System.Text.Encoding.UTF8.GetBytes("evidencia de teste");
        using var entrada = new MemoryStream(bytes);
        var salvo = armazenamento.ArmazenarAsync("relatorio.txt", "text/plain", entrada).GetAwaiter().GetResult();
        Exigir(salvo.TamanhoBytes == bytes.Length && salvo.Sha256.Length == 64, "Hash ou tamanho de evidência incorreto.");
        using var leitura = armazenamento.AbrirLeituraAsync(salvo.NomeArmazenado).GetAwaiter().GetResult();
        using var memoria = new MemoryStream(); leitura.CopyTo(memoria);
        Exigir(memoria.ToArray().SequenceEqual(bytes), "Conteúdo da evidência não foi preservado.");
        bool assinaturaBloqueada = false;
        using (var falsoPdf = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("não é PDF")))
        {
            try { armazenamento.ArmazenarAsync("falso.pdf", "application/pdf", falsoPdf).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { assinaturaBloqueada = true; }
        }
        Exigir(assinaturaBloqueada, "Arquivo com extensão PDF e conteúdo incompatível foi aceito.");
        bool bloqueado = false;
        try { armazenamento.AbrirLeituraAsync("../" + Path.GetFileName(salvo.NomeArmazenado)).GetAwaiter().GetResult(); }
        catch (UnauthorizedAccessException) { bloqueado = true; }
        Exigir(bloqueado, "Caminho de evidência externo não foi bloqueado.");

        var repositorio = new RepositorioEmMemoriaDeOrdensDeServico();
        var servico = new ServicoDeOrdensDeServico(repositorio, (_, _) => { });
        var noc = new AtorOperacional(Guid.NewGuid(), "noc-evidencia", "NOC");
        var tecnico = new AtorOperacional(Guid.NewGuid(), "campo-evidencia", "SuporteDeCampo");
        var ordem = servico.Abrir("Inspeção de CTO", "Registrar condição física e medição da CTO.", TipoDeAtividadeDeCampo.Inspecao, noc);
        servico.Atribuir(ordem.Id, tecnico.Id, tecnico.Nome, noc);
        servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.EmExecucao, "Início da inspeção.", tecnico);
        using var anexo = new MemoryStream(bytes);
        var registro = servico.RegistrarEvidenciaAsync(ordem.Id, TipoDeEvidenciaDeCampo.Documento,
            "relatorio.txt", "text/plain", anexo, armazenamento, tecnico).GetAwaiter().GetResult();
        using var anexoLido = servico.AbrirEvidenciaAsync(ordem.Id, registro.Id, armazenamento, tecnico).GetAwaiter().GetResult();
        Exigir(anexoLido.Length == bytes.Length, "Serviço não recuperou evidência vinculada à ordem.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}
