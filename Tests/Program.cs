using System.Security.Cryptography;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Security;
using Netgatewaysaver.Services;
ProtecaoSegredosAplicacao.Configurar(new CofreTemporario());

var testes = new (string Nome, Action Executar)[]
{
    ("Óptica: correlação de circuito confirmado", TestarCorrelacaoOptica),
    ("Óptica: ausência de vínculo não inventa impacto", TestarOpticaSemVinculo),
    ("BER: leitura de TLV válido", TestarTlvValido),
    ("BER: rejeição de mensagens truncadas", TestarTruncamento),
    ("BER: fuzz determinístico de cabeçalhos e OIDs", TestarFuzzBer),
    ("RBAC: NOC e administrador possuem teto máximo", TestarCargosMaximos),
    ("RBAC: suporte não eleva gestão de usuários", TestarSemEscalada),
    ("Aprovação: escopo exato e uso único", TestarAprovacaoUsoUnico),
    ("Aprovação: solicitante não pode aprovar", TestarSemAutoAprovacao),
    ("Plataforma: catálogo de capacidades consistente", TestarCatalogoDeCapacidades),
    ("Captura: agregação limita crescimento por IP", TestarLimiteDeIpsNaCaptura)
};

int falhas = 0;
foreach (var teste in testes)
{
    try { teste.Executar(); Console.WriteLine($"[OK] {teste.Nome}"); }
    catch (Exception ex) { falhas++; Console.WriteLine($"[FALHA] {teste.Nome}: {ex.Message}"); }
}
Console.WriteLine($"Resultado: {testes.Length - falhas}/{testes.Length} verificações aprovadas.");
return falhas == 0 ? 0 : 1;

static void TestarCorrelacaoOptica()
{
    var elemento = Guid.NewGuid();
    var a = Guid.NewGuid();
    var b = Guid.NewGuid();
    var enlace = Guid.NewGuid();
    var portas = new[] {
        new Netgatewaysaver.Models.PortaFisicaInventariada(a, Guid.NewGuid(), "A", "", "", Netgatewaysaver.Models.MeioFisicoDePorta.FibraMonomodo, ElementoOpticoId: elemento),
        new Netgatewaysaver.Models.PortaFisicaInventariada(b, Guid.NewGuid(), "B", "", "", Netgatewaysaver.Models.MeioFisicoDePorta.FibraMonomodo)
    };
    var conexoes = new[] { new Netgatewaysaver.Models.ConexaoFisicaInventariada(Guid.NewGuid(), a, b,
        Netgatewaysaver.Models.TipoDeConexaoFisica.Fibra, Netgatewaysaver.Models.SentidoDaConexaoFisica.Bidirecional,
        Netgatewaysaver.Models.OrigemDeEvidenciaTopologica.InventarioManual, 1, DateTime.UtcNow, true,
        IdentificadorDoCircuito: "CIR-01") };
    var enlaces = new[] { new Netgatewaysaver.Models.EnlaceInventariado(enlace, a, b,
        Netgatewaysaver.Models.CamadaDeRede.L2, "Ethernet", null, null, null, "CIR-01",
        Netgatewaysaver.Models.OrigemDeEvidenciaTopologica.InventarioManual, 1, DateTime.UtcNow, true) };
    var leitura = new Netgatewaysaver.Models.LeituraOptica(elemento, Netgatewaysaver.Models.TipoDeMetricaOptica.PotenciaRxDbm,
        -20, "dBm", DateTime.UtcNow, "SNMP");
    var resultado = new CorrelacionadorDeImpactoOptico().Correlacionar(leitura, portas, conexoes, enlaces);
    Exigir(resultado.Circuitos.Contains("CIR-01") && resultado.EnlacesLogicos.Contains(enlace) &&
        resultado.PortasRemotas.Contains(b) && resultado.Qualidade == Netgatewaysaver.Models.QualidadeDaCorrelacaoOptica.Confirmada &&
        resultado.RequerConfirmacaoOperacional, "A correlação óptica não preservou o circuito e a confirmação operacional.");
}

static void TestarOpticaSemVinculo()
{
    var leitura = new Netgatewaysaver.Models.LeituraOptica(Guid.NewGuid(), Netgatewaysaver.Models.TipoDeMetricaOptica.PotenciaRxDbm,
        -20, "dBm", DateTime.UtcNow, "SNMP");
    var resultado = new CorrelacionadorDeImpactoOptico().Correlacionar(leitura,
        Array.Empty<Netgatewaysaver.Models.PortaFisicaInventariada>(),
        Array.Empty<Netgatewaysaver.Models.ConexaoFisicaInventariada>(),
        Array.Empty<Netgatewaysaver.Models.EnlaceInventariado>());
    Exigir(resultado.Qualidade == Netgatewaysaver.Models.QualidadeDaCorrelacaoOptica.SemVinculo &&
        resultado.Circuitos.Count == 0 && resultado.EnlacesLogicos.Count == 0,
        "Uma leitura sem vínculo não pode produzir circuitos fictícios.");
}

static void TestarTlvValido()
{
    byte[] mensagem = Ber.CriarTlv(0x04, [0x41, 0x42, 0x43]);
    int posicao = 0;
    var cabecalho = Ber.LerCabecalho(mensagem, ref posicao);
    Exigir(cabecalho.Tag == 0x04 && cabecalho.Length == 3, "Cabeçalho TLV divergente.");
    Exigir(mensagem.AsSpan(cabecalho.Start, cabecalho.Length).SequenceEqual(new byte[] { 0x41, 0x42, 0x43 }), "Conteúdo TLV divergente.");
}

static void TestarTruncamento()
{
    foreach (byte[] pacote in new[] { Array.Empty<byte>(), new byte[] { 0x30 }, new byte[] { 0x30, 0x05, 0x01 } })
    {
        int p = 0;
        bool rejeitado = false;
        try { _ = Ber.LerCabecalho(pacote, ref p); }
        catch (ExcecaoSnmp) { rejeitado = true; }
        Exigir(rejeitado, "O parser aceitou um pacote truncado.");
    }
}

static void TestarFuzzBer()
{
    var aleatorio = new Random(0x4E4753);
    for (int i = 0; i < 50000; i++)
    {
        byte[] dados = new byte[aleatorio.Next(0, 96)];
        aleatorio.NextBytes(dados);
        int p = 0;
        try { _ = Ber.LerCabecalho(dados, ref p); }
        catch (ExcecaoSnmp) { }

        if (dados.Length > 0)
        {
            try { _ = Ber.DecodificarOid(dados, 0, dados.Length); }
            catch (ExcecaoSnmp) { }
            try { _ = Ber.DecodificarInteiroComSinal(dados, 0, dados.Length); }
            catch (ExcecaoSnmp) { }
            try { _ = Ber.DecodificarInteiroSemSinal(dados, 0, dados.Length); }
            catch (ExcecaoSnmp) { }
        }
    }
}

static void TestarCargosMaximos()
{
    foreach (var cargo in new[] { CargoUsuario.Noc, CargoUsuario.AdministradorDeRedes })
        foreach (var permissao in Enum.GetValues<PermissaoAplicacao>())
            Exigir(ControleDeAcesso.CargoPodeTerPermissao(cargo, permissao), $"{cargo} não possui {permissao}.");
}

static void TestarSemEscalada()
{
    Exigir(!ControleDeAcesso.CargoPodeTerPermissao(CargoUsuario.SuporteTecnico, PermissaoAplicacao.GerenciarUsuarios), "Suporte recebeu gestão de usuários.");
    Exigir(!ControleDeAcesso.CargoPodeTerPermissao(CargoUsuario.SuporteDeCampo, PermissaoAplicacao.AprovarSolicitacoes), "Suporte de campo recebeu aprovação.");
}

static void TestarAprovacaoUsoUnico()
{
    var gerenciador = new GerenciadorDeAprovacoes(null, Directory.CreateTempSubdirectory("ngs-testes-").FullName);
    var controle = new ControleDeAcesso(gerenciador);
    var agora = DateTimeOffset.UtcNow;
    var suporte = new UsuarioAutenticado(Guid.NewGuid(), "suporte-teste", CargoUsuario.SuporteTecnico, agora, agora.AddMinutes(30));
    var noc = new UsuarioAutenticado(Guid.NewGuid(), "noc-teste", CargoUsuario.Noc, agora, agora.AddMinutes(30));
    string escopo = "teste-automatizado:" + Guid.NewGuid().ToString("N");
    var solicitacao = gerenciador.Solicitar(suporte, PermissaoAplicacao.ExportarDados, "Validação automatizada de exportação.", escopo);
    gerenciador.Aprovar(solicitacao.Id, noc, "Aprovado para o teste automatizado.");
    Exigir(controle.PodeExecutarComAprovacao(suporte, PermissaoAplicacao.ExportarDados, escopo), "A aprovação válida não foi consumida.");
    Exigir(!controle.PodeExecutarComAprovacao(suporte, PermissaoAplicacao.ExportarDados, escopo), "A aprovação pôde ser reutilizada.");
    Exigir(!controle.PodeExecutarComAprovacao(suporte, PermissaoAplicacao.ExportarDados, escopo + "-outro"), "A aprovação foi aceita para outro escopo.");
}

static void TestarCatalogoDeCapacidades()
{
    var capacidades = CatalogoDeCapacidadesDaPlataforma.Consultar();
    Exigir(capacidades.Count >= 8, "O catálogo não contém todas as capacidades esperadas.");
    Exigir(capacidades.Select(c => c.Identificador).Distinct(StringComparer.Ordinal).Count() == capacidades.Count,
        "O catálogo contém identificadores duplicados.");
    Exigir(capacidades.All(c => !string.IsNullOrWhiteSpace(c.Descricao)), "Há capacidade sem descrição.");
}

static void TestarLimiteDeIpsNaCaptura()
{
    var agregador = new AgregadorDeTrafego();
    for (uint i = 1; i <= AgregadorDeTrafego.LimiteDeIpsAcompanhados * 3; i++)
        agregador.Adicionar(i, i + 1, 6, 50000, 443, 128);

    Exigir(agregador.ObterInstantaneo(1).Count <= AgregadorDeTrafego.LimiteDeIpsAcompanhados,
        "A tabela de IPs excedeu o limite configurado.");
    Exigir(Interlocked.Read(ref agregador.TotalPackets) == AgregadorDeTrafego.LimiteDeIpsAcompanhados * 3L,
        "O contador global deixou de contabilizar quadros após atingir o limite por IP.");
}

static void TestarSemAutoAprovacao()
{
    var gerenciador = new GerenciadorDeAprovacoes(null, Directory.CreateTempSubdirectory("ngs-testes-").FullName);
    var agora = DateTimeOffset.UtcNow;
    var suporte = new UsuarioAutenticado(Guid.NewGuid(), "suporte-auto", CargoUsuario.SuporteTecnico, agora, agora.AddMinutes(30));
    var pedido = gerenciador.Solicitar(suporte, PermissaoAplicacao.ExportarDados, "Teste de bloqueio de autoaprovação.", "teste-auto:" + Guid.NewGuid().ToString("N"));
    bool rejeitado = false;
    try { gerenciador.Aprovar(pedido.Id, suporte, "Tentativa de autoaprovação."); }
    catch (UnauthorizedAccessException) { rejeitado = true; }
    Exigir(rejeitado, "O sistema permitiu autoaprovação por usuário de suporte.");
}

static void Exigir(bool condicao, string mensagem)
{
    if (!condicao) throw new InvalidOperationException(mensagem);
}
