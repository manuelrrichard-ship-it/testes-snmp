using AlgoritmoDeAutenticacaoSnmpV3 = Netgatewaysaver.Services.Eventos.AlgoritmoDeAutenticacaoSnmpV3;
using Netgatewaysaver.Services.Painel;
using Netgatewaysaver.Services.Sensores;
using Netgatewaysaver.Services.Integracoes.Fabricantes;
using Netgatewaysaver.Services.Descoberta;
using Netgatewaysaver.Security;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Campo;
using Netgatewaysaver.Models;
using System.Buffers.Binary;
using System.Text;
using System.Diagnostics;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Netgatewaysaver.Services.Eventos;
using Netgatewaysaver.Services.Notificacoes;
using Netgatewaysaver.Services.Snmp;

if (args is ["--postgres"])
{
    TestesPostgreSql.ExecutarAsync().GetAwaiter().GetResult();
    return 0;
}

var testes = new (string Nome, Action Executar)[]
{
    ("Engenharia · hierarquia ENTITY-MIB e interface", TestesEngenharia.Chassi),
    ("Engenharia · grade DWDM", TestesEngenharia.GradeOptica),
    ("Engenharia · IPv4 e IPv6", TestesEngenharia.Ipam),
    ("Diagnóstico · penalidades de rádio e gateway", TestarDiagnosticoDeRede),
    ("Segurança · chaves por hash, escopo, expiração e rejeição de legado", TestesSondas.ChavesDeApi),
    ("Sondas · incidente por POP e recuperação pela reserva após reinício", () => TestesNoc.ContatoPop().GetAwaiter().GetResult()),
    ("Cloud · Azure/GCP: recursos, filtros e estado", TestesSondas.NuvemEspecializada),
    ("Alertas · calendário, rodízio e destino restrito de OAuth2", TestesSondas.CalendarioDeAlertas),
    ("Histórico diário · datas, limites e formato UTC", TestesSondas.HistoricoDiario),
    ("Sondas · edição remota: operações, dependências e conflito de revisão", TestesSondas.EdicaoDePlano),
    ("Sondas · AWS: dimensões, alarme e estado operacional", () => TestesSondas.AwsAsync().GetAwaiter().GetResult()),
    ("Sondas · IP SLA Cisco: índices, idade, precisão, média e MOS", TestesSondas.IpSlaCisco),
    ("Sondas · fórmulas, dependências, estado e dados ausentes", () => TestesSondas.FormulasAsync().GetAwaiter().GetResult()),
    ("Sondas · Dell/HPE: índices compostos e estados", () => TestesSondas.ServidoresAsync().GetAwaiter().GetResult()),
    ("Sondas · Scripts: canais, estados e rejeições", () => TestesSondas.ScriptsAsync().GetAwaiter().GetResult()),
    ("Sondas · QNAP: SMART, estados e validação", () => TestesSondas.QnapAsync().GetAwaiter().GetResult()),
    ("Sondas · Synology: índices zero, ocupação e estados", () => TestesSondas.SynologyAsync().GetAwaiter().GetResult()),
    ("Sondas · planos inválidos e ciclos de dependência", TestesSondas.Plano),
    ("Sondas · causa raiz e interrupção de coletas dependentes", () => TestesSondas.DependenciasAsync().GetAwaiter().GetResult()),
    ("Sondas · SIP OPTIONS exige resposta correspondente", () => TestesSondas.SipAsync().GetAwaiter().GetResult()),
    ("Sondas · SLA, lacunas e previsão de limite", TestesSondas.Serie),
    ("ISP · reserva, atualização, grupo de risco, clientes e alternativa", TestesSondas.Impacto),
    ("NOC · BGP melhor rota, OSPF e correlação por interface via agente local", () => TestesNoc.Rotas().GetAwaiter().GetResult()),
    ("NOC · modelos SNMP: correspondência, canais e persistência", () => TestesNoc.CatalogoModelosSnmpAsync().GetAwaiter().GetResult()),
    ("NOC · coordenadas, ocupação e referências dos enlaces", TestesNoc.Cadastro),
    ("NOC · coleta TCP, HTTP e DNS em loopback", () => TestesNoc.Servicos().GetAwaiter().GetResult()),
    ("NOC · SNMP GET local e potência com escala", () => TestesNoc.Snmp().GetAwaiter().GetResult()),
    ("NOC · histórico, alarme, falha e recuperação sem leituras simuladas", () => TestesNoc.Ciclo().GetAwaiter().GetResult()),
    ("NOC · formatos de fluxo, origem e expiração de templates", TestesNoc.Fluxos),
    ("Fluxos · IPFIX isolado por domínio e pacote inválido sem efeitos", TestesFluxos.Modelos),
    ("Fluxos · sFlow com VLAN, IPv6, extensão e fragmento", TestesFluxos.CabecalhoSflow),
    ("Fluxos · receptor UDP bloqueia origem fora da lista antes do processamento", () => TestesFluxos.OrigensAsync().GetAwaiter().GetResult()),
    ("Fluxos · limite de 10 mil registros não reduz o total histórico", TestesFluxos.Limite),
    ("Fluxos · falha de gravação, chegada concorrente e reenvio", () => TestesFluxos.RecuperarAsync().GetAwaiter().GetResult()),
    ("Fluxos · arquivo, UTC, reinício, amostragem e expurgo", () => TestesFluxos.ArquivoAsync().GetAwaiter().GetResult()),
    ("NOC · persistência e recuperação de incidente por sensor", () => TestesNoc.Incidentes().GetAwaiter().GetResult()),
    ("NOC · interface sem baseline e falha sem valores antigos",TestesNoc.Interface),
    ("NOC · índices MPLS independentes da ordem",TestesNoc.Mpls),
    ("Syslog RFC 5424 interpreta cabeçalho e structured data", TestarSyslogRfc5424),
    ("Syslog RFC 3164 interpreta cabeçalho legado", TestarSyslogRfc3164),
    ("Syslog rejeita PRI, timestamp e tamanho inválidos", TestarSyslogInvalido),
    ("Regras Syslog filtram severidade, facilidade e host", TestarRegrasSyslog),
    ("Repositório JSON persiste e consulta eventos Syslog", TestarRepositorioSyslog),
    ("Motor de incidentes correlaciona eventos e mantém severidade", TestarCorrelacaoDeIncidentes),
    ("Incidentes ópticos preservam identidade entre leituras", TestarChaveEstavelDeIncidenteOptico),
    ("Ciclo de vida de incidentes valida transições e versões", TestarCicloDeVidaDeIncidentes),
    ("Notificações SNMP validam OIDs e normalizam varbinds", TestarNotificacaoSnmpValida),
    ("Notificações SNMP rejeitam origem, versão e varbinds inválidos", TestarNotificacaoSnmpInvalida),
    ("SNMP warmStart não é classificado como falha crítica", TestarWarmStartNaoCritico),
    ("Receptor SNMP valida limites de datagrama", TestarConfiguracaoReceptorSnmp),
    ("Interpretador SNMPv2c decodifica Trap e extrai OID padrão", TestarInterpretadorSnmpV2c),
    ("Interpretador SNMPv1 decodifica Trap legado", TestarInterpretadorSnmpV1),
    ("Interpretador SNMP rejeita comunidade e BER inválidos", TestarInterpretadorSnmpRejeitaEntradaInvalida),
    ("SNMPv2c Inform é interpretado e gera Response ACK correspondente", TestarInterpretadorSnmpAceitaInformEConfirma),
    ("Descoberta simulada preserva identidade e origem dos dados", TestarDescobertaSimulada),
    ("Descoberta limita quantidade de alvos e rejeita duplicidade", TestarDescobertaInvalida),
    ("Descoberta SNMPv3 real rejeita alvos simulados", TestarAdaptadorDeDescobertaSnmpV3),
    ("Webhook exige HTTPS e host explicitamente autorizado", TestarDestinoWebhook),
    ("Receptor Syslog TCP TLS valida parâmetros e exige certificado", TestarConfiguracaoSyslogTcpTls),
    ("Fila JSON de notificações deduplica, reserva e confirma entregas", TestarFilaPersistenteDeNotificacoes),
    ("Fila JSON de notificações aplica tentativas e estado de falha permanente", TestarTentativasDaFilaDeNotificacoes),
    ("Assinatura HMAC detecta adulteração e expiração", TestarAssinaturaHmac),
    ("Roteador envia somente para equipes e severidades correspondentes", TestarRoteamentoDeNotificacoes),
    ("Fila arquiva notificações terminais sem perder itens ativos", TestarArquivamentoFila),
    ("Fila libera reserva interrompida sem consumir tentativa", TestarLiberacaoReserva),
    ("Fila consulta não regrava o arquivo sem mutação", TestarConsultaFilaSemGravacao),
    ("Token de reserva impede confirmação de despachante obsoleto", TestarTokenDeReservaObsoleto),
    ("Engine ID SNMPv3 respeita PEN e formatos registrados", TestarFormatoEngineIdSnmpV3),
    ("Motor SNMPv3 impede duas instâncias autoritativas simultâneas", TestarInstanciaUnicaDoMotorSnmpV3),
    ("Catálogo identifica raízes enterprise conhecidas sem inventar fabricante", TestarCatalogoFabricantes),
    ("Canal SMTP exige STARTTLS e endereços válidos", TestarValidacaoSmtp),
    ("Motor SNMPv3 mantém Engine ID e incrementa boots após reinicialização", TestarEstadoPersistenteDoMotorSnmpV3),
    ("Perfil SNMPv3 exige Engine ID e não expõe segredos em ToString", TestarPerfilDeRecepcaoSnmpV3),
    ("Interpretador multiversão encaminha SNMPv1 e SNMPv3 ao decodificador correto", TestarRoteamentoDeVersoesSnmp),
    ("Calculador de taxa trata wrap Counter32 sem taxa negativa", TestarTaxaCounter32),
    ("Calculador ignora amostras repetidas e atrasadas sem regredir o baseline", TestarAmostrasAtrasadasNaoRegredemBaseline),
    ("Calculador de taxa detecta reset Counter64 e limita amostras implausíveis", TestarTaxaCounter64EReset),
    ("Calculador respeita ifCounterDiscontinuityTime ao detectar reset do agente", TestarDescontinuidadeContadoresMib),
    ("Resumo operacional NOC exclui incidentes encerrados e agrega severidade", TestarResumoOperacionalNoc),
    ("Receptor SNMPv3 authPriv decodifica Trap com usuário e Engine ID autorizados", TestarTrapSnmpV3AuthPriv),
    ("Receptor SNMPv3 valida autenticação SHA-384 e SHA-512", TestarTrapSnmpV3Sha384Sha512),
    ("Receptor SNMPv3 Inform authPriv gera Response-PDU autenticada com mesmo Request-ID", TestarInformSnmpV3AckAuthPriv),
    ("Outbox JSON serializa gravações concorrentes entre instâncias", TestarFilaConcorrenteEntreInstancias),
    ("Motor de incidentes correlaciona eventos concorrentes sem criar incidentes duplicados", TestarIncidentesConcorrentes),
    ("Catálogo possui capacidades identificadas", TestarIdentificadores),
    ("Catálogo de sensores PRTG possui identificadores únicos e famílias", TestarCatalogoDeSensores),
    ("Avaliador de limites classifica aviso e criticidade", TestarLimitesDeSensores),
    ("Histórico JSON de sensores persiste, consulta e deduplica amostras", TestarHistoricoJsonDeSensores),
    ("Catálogo não contém descrições vazias", TestarDescricoes),
    ("Analisador óptico respeita limites configurados", TestarLimitesOpticos),
    ("Analisador DWDM calcula ocupação e conversão de frequência", TestarDwdm),
    ("Integridade de vínculos de campo", TestarIntegridadeDeVinculosDeCampo),
    ("Ingestão óptica rejeita unidade incompatível e timestamps inválidos", TestarIngestaoOptica),
    ("Ingestão óptica elimina duplicidade e detecta telemetria desatualizada", TestarAtualidadeOptica),
    ("Topologia óptica valida hierarquia OTSn a ODUk e enlaces", TestarTopologiaOpticaValida),
    ("Topologia óptica rejeita ciclos, camadas incompatíveis e métricas inválidas", TestarTopologiaOpticaInvalida),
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
    ("Adaptador simulado entrega contratos normalizados multifabricante", TestarAdaptadorSimulado),
    ("Executor multifabricante aplica limite de timeout", TestarExecutorMultifabricante),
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
        Console.WriteLine($"[FALHA] {teste.Nome}: {ex}");
    }
}

Console.WriteLine($"Resultado: {testes.Length - falhas}/{testes.Length} verificações aprovadas.");
return falhas == 0 ? 0 : 1;



static void TestarDescobertaSimulada()
{
    var adaptador = new AdaptadorDeDescobertaSimulada();
    var orquestrador = new OrquestradorDeDescoberta(adaptador, 2, 500);
    var resultado = orquestrador.DescobrirAsync([new AlvoDeDescoberta(System.Net.IPAddress.Parse("192.0.2.10"), "genérico", true)]).GetAwaiter().GetResult();
    Exigir(resultado.Count == 1 && resultado[0].Alcançavel && resultado[0].Simulado
        && resultado[0].Capacidades.Contains("snmp-contract"), "Descoberta simulada perdeu metadados.");
}

static void TestarDescobertaInvalida()
{
    var orquestrador = new OrquestradorDeDescoberta(new AdaptadorDeDescobertaSimulada());
    var alvo = new AlvoDeDescoberta(System.Net.IPAddress.Loopback, "teste");
    bool duplicado = false;
    try { orquestrador.DescobrirAsync([alvo, alvo]).GetAwaiter().GetResult(); }
    catch (ArgumentException) { duplicado = true; }
    Exigir(duplicado, "Descoberta aceitou endereços duplicados.");
}

static void TestarAdaptadorDeDescobertaSnmpV3()
{
    var adaptador = new AdaptadorDeDescobertaSnmpV3(new ClienteSnmpV3(),
        _ => throw new InvalidOperationException("Não deve consultar o cofre para alvo simulado."));
    bool rejeitou = false;
    try
    {
        adaptador.ConsultarAsync(new AlvoDeDescoberta(System.Net.IPAddress.Parse("192.0.2.10"), "perfil-lab", true)).GetAwaiter().GetResult();
    }
    catch (InvalidOperationException) { rejeitou = true; }
    Exigir(rejeitou, "Adaptador real aceitou alvo marcado como simulado.");
}

static void TestarDestinoWebhook()
{
    var destino = new DestinoWebhook("noc", new Uri("https://hooks.exemplo.invalid/eventos"),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "hooks.exemplo.invalid" },
        new HashSet<SeveridadeDeNotificacao> { SeveridadeDeNotificacao.Critica });
    destino.Validar();
    bool http = false;
    try { (destino with { Endereco = new Uri("http://hooks.exemplo.invalid/eventos") }).Validar(); }
    catch (ArgumentException) { http = true; }
    Exigir(http, "Webhook aceitou HTTP sem TLS.");
}

static void TestarConfiguracaoSyslogTcpTls()
{
    var config = new ConfiguracaoReceptorSyslogTcpTls(System.Net.IPAddress.Loopback, 6514);
    config.Validar();
    bool rejeitado = false;
    try { new ConfiguracaoReceptorSyslogTcpTls(System.Net.IPAddress.Loopback, 0).Validar(); }
    catch (ArgumentOutOfRangeException) { rejeitado = true; }
    Exigir(rejeitado, "Receptor TCP/TLS aceitou porta inválida.");
    rejeitado = false;
    try { new ConfiguracaoReceptorSyslogTcpTls(System.Net.IPAddress.Loopback, 6514, MaximoDeConexoesPorOrigem: 0).Validar(); }
    catch (ArgumentOutOfRangeException) { rejeitado = true; }
    Exigir(rejeitado, "Receptor TCP/TLS aceitou limite de conexões por origem inválido.");
    rejeitado = false;
    try { new ConfiguracaoReceptorSyslogTcpTls(System.Net.IPAddress.Loopback, 6514,
        ExigirTls: false, ExigirCertificadoCliente: true).Validar(); }
    catch (ArgumentOutOfRangeException) { rejeitado = true; }
    Exigir(rejeitado, "Receptor TCP/TLS aceitou mTLS sem TLS.");
    rejeitado = false;
    try { new ConfiguracaoReceptorSyslogTcpTls(System.Net.IPAddress.Loopback, 6514,
        ModoDeEnquadramento: (ModoDeEnquadramentoSyslogTcp)999).Validar(); }
    catch (ArgumentOutOfRangeException) { rejeitado = true; }
    Exigir(rejeitado, "Receptor TCP/TLS aceitou modo de enquadramento desconhecido.");
}

static void TestarFilaPersistenteDeNotificacoes()
{
    string arquivo = Path.Combine(Path.GetTempPath(), "ngs-fila-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        var fila = new FilaPersistenteDeNotificacoes(arquivo);
        var notificacao = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "teste",
            SeveridadeDeNotificacao.Critica, "Alarme", "Mensagem", new Dictionary<string, string>());
        fila.EnfileirarAsync(notificacao).GetAwaiter().GetResult();
        fila.EnfileirarAsync(notificacao).GetAwaiter().GetResult();
        var lote = fila.ObterPendentesAsync().GetAwaiter().GetResult();
        Exigir(lote.Count == 1 && lote[0].Estado == EstadoDeEntrega.EmProcessamento, "Fila não deduplicou ou não reservou a entrega.");
        Exigir(fila.ObterPendentesAsync().GetAwaiter().GetResult().Count == 0, "Item reservado foi entregue simultaneamente duas vezes.");
        fila.RegistrarSucessoAsync(notificacao.Id, lote[0].TokenDeReserva!.Value).GetAwaiter().GetResult();
        var final = fila.ConsultarAsync().GetAwaiter().GetResult();
        Exigir(final.Count == 1 && final[0].Estado == EstadoDeEntrega.Entregue, "Confirmação não foi persistida.");
    }
    finally { if (File.Exists(arquivo)) File.Delete(arquivo); if (File.Exists(arquivo + ".lock")) File.Delete(arquivo + ".lock"); }
}

static void TestarTentativasDaFilaDeNotificacoes()
{
    string arquivo = Path.Combine(Path.GetTempPath(), "ngs-fila-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        var fila = new FilaPersistenteDeNotificacoes(arquivo);
        var notificacao = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "teste",
            SeveridadeDeNotificacao.Aviso, "Alarme", "Mensagem", new Dictionary<string, string>());
        fila.EnfileirarAsync(notificacao).GetAwaiter().GetResult();
        var lote = fila.ObterPendentesAsync().GetAwaiter().GetResult();
        fila.RegistrarFalhaAsync(notificacao.Id, lote[0].TokenDeReserva!.Value, "falha", maximoTentativas: 1).GetAwaiter().GetResult();
        var item = fila.ConsultarAsync().GetAwaiter().GetResult().Single();
        Exigir(item.Estado == EstadoDeEntrega.FalhaPermanente && item.Tentativas == 1, "Limite de tentativas não moveu item para falha permanente.");
    }
    finally { if (File.Exists(arquivo)) File.Delete(arquivo); if (File.Exists(arquivo + ".lock")) File.Delete(arquivo + ".lock"); }
}

static void TestarAssinaturaHmac()
{
    byte[] chave = Enumerable.Range(0, 32).Select(x => (byte)x).ToArray();
    var assinador = new AssinadorHmacDeWebhook("chave-primaria", chave);
    var notificacao = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "teste",
        SeveridadeDeNotificacao.Critica, "Falha", "Mensagem", new Dictionary<string, string>());
    var assinatura = assinador.Assinar(notificacao);
    Exigir(assinador.Validar(assinatura.Corpo, assinatura.TimestampUnix, assinatura.IdentificadorDoEvento,
        assinatura.Assinatura, TimeSpan.FromMinutes(5)), "Assinatura HMAC válida foi rejeitada.");
    byte[] adulterado = assinatura.Corpo.ToArray();
    adulterado[^1] ^= 1;
    Exigir(!assinador.Validar(adulterado, assinatura.TimestampUnix, assinatura.IdentificadorDoEvento,
        assinatura.Assinatura, TimeSpan.FromMinutes(5)), "Payload adulterado passou na validação HMAC.");
    Exigir(!assinador.Validar(assinatura.Corpo, assinatura.TimestampUnix - 3600, assinatura.IdentificadorDoEvento,
        assinatura.Assinatura, TimeSpan.FromMinutes(5)), "Assinatura expirada foi aceita.");
}

static void TestarRoteamentoDeNotificacoes()
{
    var canalCritico = new CanalDeTeste();
    var canalAviso = new CanalDeTeste();
    var roteador = new RoteadorDeNotificacoes([
        new RotaDeNotificacao("noc-critico", new HashSet<SeveridadeDeNotificacao> { SeveridadeDeNotificacao.Critica },
            new HashSet<string> { "bgp" }, canalCritico, Equipes: new HashSet<string> { "NOC" }),
        new RotaDeNotificacao("suporte-aviso", new HashSet<SeveridadeDeNotificacao> { SeveridadeDeNotificacao.Aviso },
            new HashSet<string>(), canalAviso, Equipes: new HashSet<string> { "SUPORTE" })
    ]);
    var notificacao = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "bgp",
        SeveridadeDeNotificacao.Critica, "Sessão", "Down", new Dictionary<string, string>(), EquipeDestino: "NOC");
    roteador.EnviarAsync(notificacao).GetAwaiter().GetResult();
    Exigir(canalCritico.Quantidade == 1 && canalAviso.Quantidade == 0, "Roteador enviou para destino não correspondente.");
    bool rejeitouEquipe = false;
    try { roteador.EnviarAsync(notificacao with { EquipeDestino = "SUPORTE" }).GetAwaiter().GetResult(); }
    catch (InvalidOperationException) { rejeitouEquipe = true; }
    Exigir(rejeitouEquipe, "Roteador ignorou a equipe de destino configurada.");
}

static void TestarArquivamentoFila()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-arquivo-" + Guid.NewGuid().ToString("N"));
    string arquivo = Path.Combine(pasta, "fila.json");
    try
    {
        var fila = new FilaPersistenteDeNotificacoes(arquivo);
        var terminal = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "teste",
            SeveridadeDeNotificacao.Informativa, "Concluído", "Mensagem", new Dictionary<string, string>());
        var ativo = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "teste",
            SeveridadeDeNotificacao.Critica, "Ativo", "Mensagem", new Dictionary<string, string>());
        fila.EnfileirarAsync(terminal).GetAwaiter().GetResult();
        fila.EnfileirarAsync(ativo).GetAwaiter().GetResult();
        var reservas = fila.ObterPendentesAsync().GetAwaiter().GetResult();
        var reservaTerminal = reservas.Single(x => x.Id == terminal.Id);
        fila.RegistrarSucessoAsync(terminal.Id, reservaTerminal.TokenDeReserva!.Value).GetAwaiter().GetResult();
        int quantidade = fila.ArquivarEExpurgarAsync(Path.Combine(pasta, "arquivo"), TimeSpan.FromDays(1),
            agora: DateTimeOffset.UtcNow.AddDays(2)).GetAwaiter().GetResult();
        var restantes = fila.ConsultarAsync().GetAwaiter().GetResult();
        Exigir(quantidade == 1 && restantes.Count == 1 && restantes[0].Id == ativo.Id,
            "Arquivamento removeu item ativo ou não expurgou item terminal.");
        string caminhoArquivo = Directory.GetFiles(Path.Combine(pasta, "arquivo"), "*.json").Single();
        var filaRecuperada = new FilaPersistenteDeNotificacoes(Path.Combine(pasta, "recuperada.json"));
        int restaurados = filaRecuperada.RestaurarArquivoAsync(caminhoArquivo, reprocessar: true).GetAwaiter().GetResult();
        var recuperados = filaRecuperada.ConsultarAsync().GetAwaiter().GetResult();
        Exigir(restaurados == 1 && recuperados.Count == 1 && recuperados[0].Estado == EstadoDeEntrega.Pendente
            && recuperados[0].Tentativas == 0, "Recuperação do arquivo não restaurou o item como pendente.");
        Exigir(filaRecuperada.RestaurarArquivoAsync(caminhoArquivo, reprocessar: true).GetAwaiter().GetResult() == 0,
            "Recuperação repetida duplicou itens já restaurados.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarIncidentesConcorrentes()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-incidentes-concorrentes-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(pasta);
    try
    {
        var repositorio = new RepositorioJsonDeIncidentes(Path.Combine(pasta, "incidentes.json"));
        var servico = new ServicoDeIncidentes(repositorio);
        var tarefas = Enumerable.Range(0, 12).Select(i =>
        {
            var evento = new EventoSyslog(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMilliseconds(i), null,
                "192.0.2.30", "roteador-borda", "bgpd", "1234", "BGP-5-ADJCHANGE", 4,
                SeveridadeSyslog.Critico, "Sessao BGP com vizinho 192.0.2.1 caiu",
                new Dictionary<string, string>(), "RFC5424");
            return servico.RegistrarEventoAsync(evento, EstadoDeSensor.Critico);
        }).ToArray();
        Task.WhenAll(tarefas).GetAwaiter().GetResult();
        var incidentes = repositorio.ListarAsync().GetAwaiter().GetResult();
        Exigir(incidentes.Count == 1 && incidentes[0].QuantidadeDeEventos == 12
            && incidentes[0].EventosRelacionados.Count == 12,
            "Eventos concorrentes criaram incidentes duplicados ou perderam correlação.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarFilaConcorrenteEntreInstancias()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-fila-concorrente-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(pasta);
    try
    {
        string caminho = Path.Combine(pasta, "fila.json");
        var filaA = new FilaPersistenteDeNotificacoes(caminho);
        var filaB = new FilaPersistenteDeNotificacoes(caminho);
        var tarefas = Enumerable.Range(0, 24).Select(i =>
        {
            var notificacao = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow,
                "teste-concorrente", SeveridadeDeNotificacao.Aviso, $"Evento {i}", "Teste de concorrência",
                new Dictionary<string, string>(), EquipeDestino: "NOC");
            return (i % 2 == 0 ? filaA : filaB).EnfileirarAsync(notificacao);
        }).ToArray();
        Task.WhenAll(tarefas).GetAwaiter().GetResult();
        Exigir(filaA.ConsultarAsync().GetAwaiter().GetResult().Count == 24,
            "Gravações concorrentes perderam ou corromperam itens da outbox JSON.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarInformSnmpV3AckAuthPriv()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-snmpv3-inform-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(pasta);
    try
    {
        using var motor = MotorDeSegurancaSnmpV3.InicializarAsync(Path.Combine(pasta, "motor.json"), 696).GetAwaiter().GetResult();
        const string usuario = "noc-inform-test";
        const string senhaAuth = "auth-secret-inform";
        const string senhaPriv = "priv-secret-inform";
        var engineId = new OctetString(motor.EngineId);
        var autenticacao = new SHA256AuthenticationProvider(new OctetString(senhaAuth, Encoding.ASCII));
        var privacidade = new AESPrivacyProvider(new OctetString(senhaPriv, Encoding.ASCII), autenticacao);
        byte[] contextEngineIdBytes = Convert.FromHexString("800002B803020000000002");
        string contextEngineIdHex = Convert.ToHexString(contextEngineIdBytes);
        var parametros = new SecurityParameters(engineId, new Integer32(motor.EngineBoots),
            new Integer32(motor.EngineTime), new OctetString(usuario, Encoding.ASCII), autenticacao.CleanDigest, privacidade.Salt);
        var cabecalho = new Header(new Integer32(2201), new Integer32(Messenger.MaxMessageSize),
            Levels.Authentication | Levels.Privacy | Levels.Reportable);
        var pduReport = new ReportPdu(2202, ErrorCode.NoError, 0, []);
        var escopoReport = new Scope(new OctetString(contextEngineIdBytes), OctetString.Empty, pduReport);
        var report = new ReportMessage(VersionCode.V3, cabecalho, parametros, escopoReport, privacidade, null);
        var variaveis = new List<Variable>
        {
            new(new ObjectIdentifier("1.3.6.1.2.1.1.3.0"), new TimeTicks(456)),
            new(new ObjectIdentifier("1.3.6.1.6.3.1.1.4.1.0"), new ObjectIdentifier("1.3.6.1.6.3.1.1.5.4")),
            new(new ObjectIdentifier("1.3.6.1.2.1.1.5.0"), new OctetString("olt-01", Encoding.ASCII))
        };
        var inform = new InformRequestMessage(VersionCode.V3, 2201, 2202,
            new OctetString(usuario, Encoding.ASCII), OctetString.Empty,
            new ObjectIdentifier("1.3.6.1.4.1.2011"), 456, variaveis, privacidade,
            Messenger.MaxMessageSize, report);
        byte[] datagrama = inform.ToBytes();
        var origem = System.Net.IPAddress.Parse("192.0.2.20");
        var perfil = new PerfilDeRecepcaoSnmpV3(origem, usuario, senhaAuth, senhaPriv, motor.EngineIdHex,
            AlgoritmoDeAutenticacaoSnmpV3.Sha256, AceitarTrap: false, AceitarInform: true,
            ContextoPermitido: "", ContextEngineIdEsperadoHex: contextEngineIdHex);
        var interpretador = new InterpretadorDatagramaSnmpV3(motor, [perfil]);
        var notificacao = interpretador.InterpretarAsync(datagrama,
            new System.Net.IPEndPoint(origem, 162)).GetAwaiter().GetResult();
        if (notificacao is null) throw new InvalidOperationException("Inform SNMPv3 não produziu notificação.");
        byte[] ack = interpretador.CriarConfirmacao(datagrama)!;
        var registroRemetente = new UserRegistry();
        registroRemetente.Add(new OctetString(usuario, Encoding.ASCII), privacidade);
        var resposta = MessageFactory.ParseMessages(ack, registroRemetente).Single();
        var pduResposta = (ResponsePdu)resposta.Scope.Pdu;
        Exigir(resposta.Header.MessageId == 2201 && !resposta.Parameters.IsInvalid
            && pduResposta.RequestId.ToInt32() == 2202 && pduResposta.ErrorStatus.ToInt32() == (int)ErrorCode.NoError
            && pduResposta.ErrorIndex.ToInt32() == 0 && pduResposta.Variables.Count == variaveis.Count
            && pduResposta.Variables[1].Id.ToString() == "1.3.6.1.6.3.1.1.4.1.0"
            && pduResposta.Variables[2].Data is OctetString nome && nome.ToString(Encoding.ASCII) == "olt-01"
            && resposta.Parameters.EngineId?.GetRaw().SequenceEqual(motor.EngineId) == true
            && notificacao.RequestId == 2202 && notificacao.EngineIdHex == motor.EngineIdHex
            && notificacao.ContextEngineIdHex == contextEngineIdHex,
            "ACK SNMPv3 Inform não preservou Request-ID, varbinds ou parâmetros USM.");
        var informRetentativa = new InformRequestMessage(VersionCode.V3, 2203, 2202,
            new OctetString(usuario, Encoding.ASCII), OctetString.Empty,
            new ObjectIdentifier("1.3.6.1.4.1.2011"), 456, variaveis, privacidade,
            Messenger.MaxMessageSize, report);
        byte[] datagramaRetentativa = informRetentativa.ToBytes();
        var notificacaoRetentativa = interpretador.InterpretarAsync(datagramaRetentativa,
            new System.Net.IPEndPoint(origem, 162)).GetAwaiter().GetResult();
        if (notificacaoRetentativa is null) throw new InvalidOperationException("Retentativa Inform SNMPv3 não produziu notificação.");
        Exigir(!datagrama.AsSpan().SequenceEqual(datagramaRetentativa) && notificacaoRetentativa.Id == notificacao.Id,
            "Retentativa Inform com nova mensagem SNMPv3 gerou identidade de evento diferente.");
        var repositorioIncidentes = new RepositorioJsonDeIncidentes(Path.Combine(pasta, "incidentes.json"));
        var processador = new ProcessadorDeNotificacoesSnmp(new ServicoDeIncidentes(repositorioIncidentes));
        processador.ProcessarAsync(notificacao).GetAwaiter().GetResult();
        processador.ProcessarAsync(notificacaoRetentativa).GetAwaiter().GetResult();
        var incidentes = repositorioIncidentes.ListarAsync().GetAwaiter().GetResult();
        Exigir(incidentes.Count == 1 && incidentes[0].QuantidadeDeEventos == 1
            && incidentes[0].EventosRelacionados.Count == 1,
            "Retentativa SNMPv3 Inform duplicou incidente ou ocorrência relacionada.");
        var servicoIncidentes = new ServicoDeIncidentes(repositorioIncidentes);
        var incidente = incidentes[0];
        incidente = servicoIncidentes.AlterarEstadoAsync(incidente.Id, EstadoDeIncidente.Reconhecido, "noc").GetAwaiter().GetResult();
        incidente = servicoIncidentes.AlterarEstadoAsync(incidente.Id, EstadoDeIncidente.EmAtendimento, "noc").GetAwaiter().GetResult();
        incidente = servicoIncidentes.AlterarEstadoAsync(incidente.Id, EstadoDeIncidente.Resolvido, "noc").GetAwaiter().GetResult();
        processador.ProcessarAsync(notificacaoRetentativa).GetAwaiter().GetResult();
        var aposReenvioTardio = repositorioIncidentes.ListarAsync().GetAwaiter().GetResult();
        Exigir(aposReenvioTardio.Count == 1 && aposReenvioTardio[0].Estado == EstadoDeIncidente.Resolvido,
            "Reenvio tardio de Inform reabriu incidente já encerrado.");
        byte[] ackRetentativa = interpretador.CriarConfirmacao(datagramaRetentativa)!;
        var respostaRetentativa = MessageFactory.ParseMessages(ackRetentativa, registroRemetente).Single();
        Exigir(respostaRetentativa.Header.MessageId == 2203
            && ((ResponsePdu)respostaRetentativa.Scope.Pdu).RequestId.ToInt32() == 2202,
            "Retentativa Inform não recebeu ACK com message ID atual e Request-ID original.");
        bool rejeitouContextoEngine = false;
        try
        {
            var perfilRestrito = perfil with { ContextEngineIdEsperadoHex = "8000000903020000000003" };
            new InterpretadorDatagramaSnmpV3(motor, [perfilRestrito]).InterpretarAsync(datagrama,
                new System.Net.IPEndPoint(origem, 162)).GetAwaiter().GetResult();
        }
        catch (UnauthorizedAccessException) { rejeitouContextoEngine = true; }
        Exigir(rejeitouContextoEngine, "Receptor SNMPv3 aceitou Context Engine ID diferente do perfil.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarTrapSnmpV3Sha384Sha512()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-snmpv3-sha2-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(pasta);
    try
    {
        using var motor = MotorDeSegurancaSnmpV3.InicializarAsync(Path.Combine(pasta, "motor.json"), 696).GetAwaiter().GetResult();
        var origem = System.Net.IPAddress.Parse("192.0.2.30");
        byte[] engineIdBytes = Convert.FromHexString("800002B803020000000008");
        string engineIdHex = Convert.ToHexString(engineIdBytes);
        foreach (var algoritmo in new[] { AlgoritmoDeAutenticacaoSnmpV3.Sha384, AlgoritmoDeAutenticacaoSnmpV3.Sha512 })
        {
            string usuario = "noc-" + algoritmo.ToString().ToLowerInvariant();
            string senhaAuth = "auth-secret-" + algoritmo;
            string senhaPriv = "priv-secret-" + algoritmo;
            IAuthenticationProvider autenticacao = algoritmo switch
            {
                AlgoritmoDeAutenticacaoSnmpV3.Sha384 => new SHA384AuthenticationProvider(new OctetString(senhaAuth, Encoding.ASCII)),
                AlgoritmoDeAutenticacaoSnmpV3.Sha512 => new SHA512AuthenticationProvider(new OctetString(senhaAuth, Encoding.ASCII)),
                _ => throw new ArgumentOutOfRangeException(nameof(algoritmo))
            };
            var privacidade = new AESPrivacyProvider(new OctetString(senhaPriv, Encoding.ASCII), autenticacao);
            var perfil = new PerfilDeRecepcaoSnmpV3(origem, usuario, senhaAuth, senhaPriv, engineIdHex,
                algoritmo, AceitarTrap: true, AceitarInform: false,
                EngineBootsSincronizado: 1, EngineTimeSincronizado: 10,
                SincronizadoEmUtc: DateTimeOffset.UtcNow, ContextoPermitido: "",
                MarcaMonotonicaSincronizacao: Stopwatch.GetTimestamp());
            var interpretador = new InterpretadorDatagramaSnmpV3(motor, [perfil]);
            var variaveis = new List<Variable>
            {
                new(new ObjectIdentifier("1.3.6.1.2.1.1.3.0"), new TimeTicks(123)),
                new(new ObjectIdentifier("1.3.6.1.6.3.1.1.4.1.0"), new ObjectIdentifier("1.3.6.1.6.3.1.1.5.3")),
                new(new ObjectIdentifier("1.3.6.1.2.1.1.5.0"), new OctetString("roteador-sha2", Encoding.ASCII))
            };
            var mensagem = new TrapV2Message(VersionCode.V3, 5101, 5102,
                new OctetString(usuario, Encoding.ASCII), new ObjectIdentifier("1.3.6.1.4.1.9"), 123,
                variaveis, privacidade, Messenger.MaxMessageSize, new OctetString(engineIdBytes), 1, 10,
                new OctetString(engineIdBytes), OctetString.Empty);
            var resultado = interpretador.InterpretarAsync(mensagem.ToBytes(),
                new System.Net.IPEndPoint(origem, 162)).GetAwaiter().GetResult();
            Exigir(resultado is not null && resultado.Versao == VersaoNotificacaoSnmp.V3
                && resultado.NomeDoEquipamento == "roteador-sha2",
                $"SNMPv3 {algoritmo} não autenticou/decifrou Trap authPriv.");
        }
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarTrapSnmpV3AuthPriv()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-snmpv3-trap-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(pasta);
    try
    {
        using var motor = MotorDeSegurancaSnmpV3.InicializarAsync(Path.Combine(pasta, "motor.json"), 696).GetAwaiter().GetResult();
        const string usuario = "noc-trap-test";
        const string senhaAuth = "auth-secret-256";
        const string senhaPriv = "priv-secret-256";
        byte[] engineIdBytes = Convert.FromHexString("800002B803020000000001");
        string engineIdHex = Convert.ToHexString(engineIdBytes);
        var origem = System.Net.IPAddress.Parse("192.0.2.10");
        var perfil = new PerfilDeRecepcaoSnmpV3(origem, usuario, senhaAuth, senhaPriv, engineIdHex,
            AlgoritmoDeAutenticacaoSnmpV3.Sha256, AceitarTrap: true, AceitarInform: false,
            EngineBootsSincronizado: 1, EngineTimeSincronizado: 10,
            SincronizadoEmUtc: DateTimeOffset.UtcNow, ContextoPermitido: "",
            MarcaMonotonicaSincronizacao: Stopwatch.GetTimestamp());
        var interpretador = new InterpretadorDatagramaSnmpV3(motor, [perfil]);
        var autenticacao = new SHA256AuthenticationProvider(new OctetString(senhaAuth, Encoding.ASCII));
        var privacidade = new AESPrivacyProvider(new OctetString(senhaPriv, Encoding.ASCII), autenticacao);
        var variaveis = new List<Variable>
        {
            new(new ObjectIdentifier("1.3.6.1.2.1.1.3.0"), new TimeTicks(123)),
            new(new ObjectIdentifier("1.3.6.1.6.3.1.1.4.1.0"), new ObjectIdentifier("1.3.6.1.6.3.1.1.5.3")),
            new(new ObjectIdentifier("1.3.6.1.2.1.1.5.0"), new OctetString("roteador-01", Encoding.ASCII))
        };
        var mensagem = new TrapV2Message(VersionCode.V3, 1201, 1202,
            new OctetString(usuario, Encoding.ASCII), new ObjectIdentifier("1.3.6.1.4.1.9"), 123,
            variaveis, privacidade, Messenger.MaxMessageSize, new OctetString(engineIdBytes), 1, 10,
            new OctetString(engineIdBytes), OctetString.Empty);
        byte[] datagrama = mensagem.ToBytes();
        var notificacao = interpretador.InterpretarAsync(datagrama,
            new System.Net.IPEndPoint(origem, 162)).GetAwaiter().GetResult();
        Exigir(notificacao is not null && notificacao.Versao == VersaoNotificacaoSnmp.V3
            && notificacao.NomeDoEquipamento == "roteador-01" && !notificacao.Confirmada,
            "Trap SNMPv3 authPriv não foi decodificado corretamente.");
        bool rejeitouOrigem = false;
        try
        {
            interpretador.InterpretarAsync(datagrama,
                new System.Net.IPEndPoint(System.Net.IPAddress.Parse("192.0.2.11"), 162)).GetAwaiter().GetResult();
        }
        catch (UnauthorizedAccessException) { rejeitouOrigem = true; }
        Exigir(rejeitouOrigem, "Receptor SNMPv3 aceitou Trap de IP fora do perfil.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}


static void TestarDescontinuidadeContadoresMib()
{
    var calculador = new CalculadorDeTaxaDeInterface();
    var instante = DateTimeOffset.UtcNow;
    var primeira = CriarInterfaceDeTeste("19", 1_000_000_000, 1000, true, instante) with
    { DescontinuidadeContadoresTicks = 100 };
    var segunda = primeira with
    {
        OctetosRecebidos = 2000,
        ColetadoEmUtc = instante.AddSeconds(30),
        DescontinuidadeContadoresTicks = 200
    };
    _ = calculador.Atualizar("roteador-discontinuity", primeira);
    var amostras = calculador.Atualizar("roteador-discontinuity", segunda);
    Exigir(amostras.Count == 0, "Delta foi calculado apesar da alteração de ifCounterDiscontinuityTime.");
    Exigir(calculador.DrenarAvisos().Any(x => x.Contains("ifCounterDiscontinuityTime", StringComparison.Ordinal)),
        "Mudança de ifCounterDiscontinuityTime não gerou diagnóstico.");
}

static void TestarResumoOperacionalNoc()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-resumo-noc-" + Guid.NewGuid().ToString("N"));
    string caminho = Path.Combine(pasta, "incidentes.json");
    try
    {
        var repositorio = new RepositorioJsonDeIncidentes(caminho);
        var leitor = new RepositorioJsonDeIncidentes(caminho);
        DateTimeOffset agora = DateTimeOffset.UtcNow;
        var critico = new IncidenteDeRede(Guid.NewGuid(), "corr-1", "Link principal", "Queda de enlace",
            EstadoDeSensor.Critico, EstadoDeIncidente.Aberto, agora, agora, null, 1, false, 1, [], []);
        var atendimento = new IncidenteDeRede(Guid.NewGuid(), "corr-2", "Interface degradada", "Erros crescentes",
            EstadoDeSensor.Aviso, EstadoDeIncidente.EmAtendimento, agora, agora, null, 2, true, 1, [], []);
        var resolvido = new IncidenteDeRede(Guid.NewGuid(), "corr-3", "Alarme encerrado", "Normalizado",
            EstadoDeSensor.Critico, EstadoDeIncidente.Resolvido, agora, agora, agora, 1, false, 1, [], []);
        repositorio.SalvarAsync(critico, null).GetAwaiter().GetResult();
        Exigir(leitor.ListarAsync().GetAwaiter().GetResult().Count == 1, "Primeira leitura do cache NOC falhou.");
        repositorio.SalvarAsync(atendimento, null).GetAwaiter().GetResult();
        Exigir(leitor.ListarAsync().GetAwaiter().GetResult().Count == 2, "Cache NOC não invalidou após escrita externa.");
        repositorio.SalvarAsync(resolvido, null).GetAwaiter().GetResult();
        var resumo = new ServicoDeResumoNoc(leitor).ObterAsync().GetAwaiter().GetResult();
        Exigir(resumo.IncidentesAbertos == 2 && resumo.IncidentesCriticos == 1
            && resumo.IncidentesEmAtendimento == 1 && resumo.IncidentesSimulados == 1,
            "Resumo NOC agregou estados ou severidades incorretamente.");
        Exigir(resumo.PorSeveridade[EstadoDeSensor.Critico] == 1
            && resumo.PorSeveridade[EstadoDeSensor.Aviso] == 1,
            "Resumo NOC não agrupou severidades corretamente.");
        var resumoEmCache = new ServicoDeResumoNoc(leitor);
        var primeiraConsulta = resumoEmCache.ObterAsync().GetAwaiter().GetResult();
        var segundaConsulta = resumoEmCache.ObterAsync().GetAwaiter().GetResult();
        Exigir(ReferenceEquals(primeiraConsulta, segundaConsulta), "Resumo NOC recalculou sem alteração do repositório.");
        var novo = new IncidenteDeRede(Guid.NewGuid(), "corr-4", "Novo alarme", "Novo evento",
            EstadoDeSensor.Aviso, EstadoDeIncidente.Aberto, agora, agora, null, 1, false, 1, [], []);
        repositorio.SalvarAsync(novo, null).GetAwaiter().GetResult();
        Exigir(resumoEmCache.ObterAsync().GetAwaiter().GetResult().IncidentesAbertos == 3,
            "Resumo NOC não invalidou o cache após alteração do repositório.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarTaxaCounter32()
{
    var calculador = new CalculadorDeTaxaDeInterface();
    DateTimeOffset instante = DateTimeOffset.UtcNow;
    var anterior = CriarInterfaceDeTeste("7", 100_000_000, 0xFFFFFFF0UL, false, instante);
    var atual = CriarInterfaceDeTeste("7", 100_000_000, 0x10UL, false, instante.AddSeconds(5));
    Exigir(calculador.Atualizar("roteador-a", anterior).Count == 0, "Primeira amostra deveria apenas estabelecer baseline.");
    var amostras = calculador.Atualizar("roteador-a", atual);
    Exigir(amostras.Count == 1 && Math.Abs(amostras[0].Valor - 51.2) < 0.001,
        "Wrap Counter32 não foi calculado corretamente.");
    Exigir(amostras[0].QualidadeValida, "Taxa válida foi marcada como inválida.");
}


static void TestarAmostrasAtrasadasNaoRegredemBaseline()
{
    var calculador = new CalculadorDeTaxaDeInterface();
    DateTimeOffset instante = DateTimeOffset.UtcNow;
    _ = calculador.Atualizar("roteador-atraso", CriarInterfaceDeTeste("12", 1_000_000, 100UL, true, instante));

    var repetida = calculador.Atualizar("roteador-atraso",
        CriarInterfaceDeTeste("12", 1_000_000, 150UL, true, instante));
    var atrasada = calculador.Atualizar("roteador-atraso",
        CriarInterfaceDeTeste("12", 1_000_000, 900UL, true, instante.AddSeconds(-5)));
    Exigir(repetida.Count == 0 && atrasada.Count == 0,
        "Amostra repetida ou atrasada produziu taxa.");

    var posterior = calculador.Atualizar("roteador-atraso",
        CriarInterfaceDeTeste("12", 1_000_000, 200UL, true, instante.AddSeconds(10)));
    Exigir(posterior.Count == 1 && Math.Abs(posterior[0].Valor - 80d) < 0.001,
        "Amostra atrasada substituiu o baseline e contaminou o delta seguinte.");
    Exigir(calculador.DrenarAvisos().Any(x => x.Contains("atrasada", StringComparison.OrdinalIgnoreCase)),
        "Amostra atrasada não gerou aviso operacional.");
}

static void TestarTaxaCounter64EReset()
{
    var calculador = new CalculadorDeTaxaDeInterface();
    DateTimeOffset instante = DateTimeOffset.UtcNow;
    var anterior = CriarInterfaceDeTeste("9", 1_000_000, 100UL, true, instante);
    var atual = CriarInterfaceDeTeste("9", 1_000_000, 1_000_100UL, true, instante.AddSeconds(1));
    _ = calculador.Atualizar("roteador-b", anterior);
    var amostra = calculador.Atualizar("roteador-b", atual).Single();
    Exigir(!amostra.QualidadeValida && amostra.Valor > 1_000_000,
        "Taxa acima da capacidade nominal não foi sinalizada.");

    var resetador = new CalculadorDeTaxaDeInterface();
    _ = resetador.Atualizar("roteador-c", CriarInterfaceDeTeste("10", 1_000_000_000, 5000UL, true, instante));
    var reset = resetador.Atualizar("roteador-c", CriarInterfaceDeTeste("10", 1_000_000_000, 10UL, true, instante.AddSeconds(5)));
    Exigir(reset.Count == 0, "Reset de Counter64 foi interpretado como wrap ou taxa negativa.");
    Exigir(resetador.DrenarAvisos().Any(x => x.Contains("reset", StringComparison.OrdinalIgnoreCase)),
        "Reset de Counter64 não gerou aviso operacional.");

    var counter32Ambiguo = new CalculadorDeTaxaDeInterface();
    _ = counter32Ambiguo.Atualizar("roteador-d", CriarInterfaceDeTeste("11", 1_000_000_000, 100UL, false, instante));
    var intervaloLongo = counter32Ambiguo.Atualizar("roteador-d",
        CriarInterfaceDeTeste("11", 1_000_000_000, 200UL, false, instante.AddSeconds(40)));
    Exigir(intervaloLongo.Count == 0, "Counter32 com intervalo maior que o período de wrap produziu taxa não confiável.");
    Exigir(counter32Ambiguo.DrenarAvisos().Count > 0, "Intervalo Counter32 ambíguo não gerou aviso.");
}

static InterfaceNormalizada CriarInterfaceDeTeste(string indice, long velocidade, ulong contador,
    bool contador64, DateTimeOffset instante) => new(indice, "Ethernet" + indice, "Interface de teste",
    EstadoOperacionalDeInterface.Up, velocidade, contador, null, 0, 0, instante, "Teste",
    Contador64Entrada: contador64, Contador64Saida: contador64);

static void TestarEstadoPersistenteDoMotorSnmpV3()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-engine-v3-" + Guid.NewGuid().ToString("N"));
    string caminho = Path.Combine(pasta, "engine.json");
    try
    {
        using var primeiro = MotorDeSegurancaSnmpV3.InicializarAsync(caminho, 696).GetAwaiter().GetResult();
        primeiro.Dispose();
        using var segundo = MotorDeSegurancaSnmpV3.InicializarAsync(caminho, 696).GetAwaiter().GetResult();
        Exigir(primeiro.EngineIdHex == segundo.EngineIdHex, "Engine ID mudou após reinicialização.");
        Exigir(primeiro.EngineBoots == 1 && segundo.EngineBoots == 2, "Engine boots não foi incrementado de forma persistente.");
        Exigir(segundo.EngineIdHex.StartsWith("800002B805", StringComparison.Ordinal), "Engine ID local não contém o PEN e o formato de octetos esperados.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarPerfilDeRecepcaoSnmpV3()
{
    string arquivo = Path.Combine(Path.GetTempPath(), "ngs-engine-profile-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        using var motor = MotorDeSegurancaSnmpV3.InicializarAsync(arquivo, 696).GetAwaiter().GetResult();
        var perfil = new PerfilDeRecepcaoSnmpV3(System.Net.IPAddress.Parse("192.0.2.10"), "noc-snmpv3",
            "segredo-auth-256", "segredo-priv-256", motor.EngineIdHex,
            AlgoritmoDeAutenticacaoSnmpV3.Sha256, AceitarTrap: false, AceitarInform: true);
        perfil.Validar(motor);
        var perfilContextoPadrao = perfil with { ContextEngineIdEsperadoHex = "8000000006" };
        perfilContextoPadrao.Validar(motor);
        _ = new InterpretadorDatagramaSnmpV3(motor, [perfil]);
        Exigir(!perfil.ToString().Contains("segredo-auth-256", StringComparison.Ordinal)
            && !perfil.ToString().Contains("segredo-priv-256", StringComparison.Ordinal),
            "ToString do perfil SNMPv3 expôs credenciais.");
        bool rejeitou = false;
        try { (perfil with { EngineIdEsperadoHex = "0500" }).Validar(motor); }
        catch (ArgumentException) { rejeitou = true; }
        Exigir(rejeitou, "Perfil SNMPv3 aceitou Engine ID inválido.");
        rejeitou = false;
        try { (perfil with { Usuario = "usuário-não-ascii" }).Validar(motor); }
        catch (ArgumentException) { rejeitou = true; }
        Exigir(rejeitou, "Perfil SNMPv3 aceitou usuário fora do conjunto ASCII interoperável.");
    }
    finally
    {
        if (File.Exists(arquivo)) File.Delete(arquivo);
        if (File.Exists(arquivo + ".lock")) File.Delete(arquivo + ".lock");
    }
}

static void TestarRoteamentoDeVersoesSnmp()
{
    var v1v2 = new InterpretadorSnmpDeTeste();
    var v3 = new InterpretadorSnmpDeTeste();
    var composto = new InterpretadorDatagramaSnmpMultiversao(v1v2, v3);
    byte[] datagramaV1 = [0x30, 0x03, 0x02, 0x01, 0x00];
    byte[] datagramaV3 = [0x30, 0x03, 0x02, 0x01, 0x03];
    var origem = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1162);
    _ = composto.InterpretarAsync(datagramaV1, origem).AsTask().GetAwaiter().GetResult();
    _ = composto.InterpretarAsync(datagramaV3, origem).AsTask().GetAwaiter().GetResult();
    composto.DescartarConfirmacao(new byte[] { 0x30 });
    Exigir(v1v2.Quantidade == 1 && v3.Quantidade == 1, "Interpretador multiversão selecionou o parser incorreto ou falhou ao limpar um datagrama inválido.");
}

static void TestarLiberacaoReserva()
{
    string arquivo = Path.Combine(Path.GetTempPath(), "ngs-reserva-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        var fila = new FilaPersistenteDeNotificacoes(arquivo);
        var notificacao = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "teste",
            SeveridadeDeNotificacao.Aviso, "Reserva", "Mensagem", new Dictionary<string, string>());
        fila.EnfileirarAsync(notificacao).GetAwaiter().GetResult();
        var reserva = fila.ObterPendentesAsync().GetAwaiter().GetResult().Single();
        fila.LiberarReservaAsync(notificacao.Id, reserva.TokenDeReserva!.Value).GetAwaiter().GetResult();
        var item = fila.ConsultarAsync().GetAwaiter().GetResult().Single();
        Exigir(item.Estado == EstadoDeEntrega.Pendente && item.Tentativas == 0,
            "Liberação de reserva consumiu tentativa ou não retornou para pendente.");
    }
    finally { if (File.Exists(arquivo)) File.Delete(arquivo); if (File.Exists(arquivo + ".lock")) File.Delete(arquivo + ".lock"); }
}


static void TestarConsultaFilaSemGravacao()
{
    string arquivo = Path.Combine(Path.GetTempPath(), "ngs-fila-leitura-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        var fila = new FilaPersistenteDeNotificacoes(arquivo);
        var notificacao = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "teste",
            SeveridadeDeNotificacao.Aviso, "Leitura", "Sem escrita", new Dictionary<string, string>());
        fila.EnfileirarAsync(notificacao).GetAwaiter().GetResult();
        byte[] antes = File.ReadAllBytes(arquivo);
        _ = fila.ConsultarAsync().GetAwaiter().GetResult();
        byte[] depois = File.ReadAllBytes(arquivo);
        Exigir(antes.AsSpan().SequenceEqual(depois), "Consulta somente leitura regravou o arquivo JSON.");
    }
    finally { if (File.Exists(arquivo)) File.Delete(arquivo); if (File.Exists(arquivo + ".lock")) File.Delete(arquivo + ".lock"); }
}

static void TestarTokenDeReservaObsoleto()
{
    string arquivo = Path.Combine(Path.GetTempPath(), "ngs-fila-token-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        var fila = new FilaPersistenteDeNotificacoes(arquivo);
        var notificacao = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, "teste",
            SeveridadeDeNotificacao.Critica, "Reserva", "Token", new Dictionary<string, string>());
        fila.EnfileirarAsync(notificacao).GetAwaiter().GetResult();
        var primeira = fila.ObterPendentesAsync().GetAwaiter().GetResult().Single();
        fila.LiberarReservaAsync(notificacao.Id, primeira.TokenDeReserva!.Value).GetAwaiter().GetResult();
        var segunda = fila.ObterPendentesAsync().GetAwaiter().GetResult().Single();
        Exigir(primeira.TokenDeReserva != segunda.TokenDeReserva, "Nova reserva reutilizou o token anterior.");
        bool rejeitou = false;
        try { fila.RegistrarSucessoAsync(notificacao.Id, primeira.TokenDeReserva.Value).GetAwaiter().GetResult(); }
        catch (InvalidOperationException) { rejeitou = true; }
        Exigir(rejeitou, "Despachante obsoleto conseguiu confirmar uma reserva nova.");
        fila.RegistrarSucessoAsync(notificacao.Id, segunda.TokenDeReserva!.Value).GetAwaiter().GetResult();
    }
    finally { if (File.Exists(arquivo)) File.Delete(arquivo); if (File.Exists(arquivo + ".lock")) File.Delete(arquivo + ".lock"); }
}

static void TestarInstanciaUnicaDoMotorSnmpV3()
{
    string pasta = Path.Combine(Path.GetTempPath(), "ngs-engine-exclusive-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(pasta);
    string caminho = Path.Combine(pasta, "motor.json");
    try
    {
        using var primeiro = MotorDeSegurancaSnmpV3.InicializarAsync(caminho, 696).GetAwaiter().GetResult();
        bool bloqueouSegundaInstancia = false;
        try { _ = MotorDeSegurancaSnmpV3.InicializarAsync(caminho, 696).GetAwaiter().GetResult(); }
        catch (IOException) { bloqueouSegundaInstancia = true; }
        Exigir(bloqueouSegundaInstancia, "Motor SNMPv3 permitiu dois processos autoritativos com o mesmo Engine ID.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarFormatoEngineIdSnmpV3()
{
    Exigir(MotorDeSegurancaSnmpV3.TentarDecodificarEngineId("800002B8050001020304050607", out _),
        "Engine ID formato 5 com PEN e 8 octetos não foi aceito.");
    Exigir(!MotorDeSegurancaSnmpV3.TentarDecodificarEngineId("8000000006", out _),
        "Identificador local reservado do RFC 5343 foi aceito como Engine ID de motor.");
    Exigir(!MotorDeSegurancaSnmpV3.TentarDecodificarEngineId("05000102030405060708", out _),
        "Engine ID sem PEN no prefixo não foi rejeitado.");
}

static void TestarCatalogoFabricantes()
{
    Exigir(CatalogoDeFabricantesSnmp.Identificar("1.3.6.1.4.1.2011.5")?.Nome == "Huawei",
        "Raiz enterprise Huawei não foi reconhecida.");
    var datacom = CatalogoDeFabricantesSnmp.Identificar("1.3.6.1.4.1.3709.2.1");
    Exigir(datacom is not null && datacom.Nome == "Datacom" && datacom.PerfisMibCandidatos.Contains("DATACOM-SMI"),
        "Raiz enterprise ou perfis MIB legados Datacom não foram reconhecidos.");
    Exigir(CatalogoDeFabricantesSnmp.Identificar("1.3.6.1.4.1.999999") is null,
        "Catálogo inventou fabricante para OID desconhecido.");
    var modelo = CatalogoDeFabricantesSnmp.PerfisDocumentadosPorModelo.Single(x => x.Fabricante == "Datacom" && x.Modelo == "DM706C");
    Exigir(modelo.ModulosMib.Contains("DATACOM-AGENT-MIB") && modelo.ModulosMib.Contains("DATCOM-MUX-TRAPS-MIB")
        && !modelo.ModulosMib.Contains("DATACOM-MUX-MIB"),
        "Perfil de módulos MIB documentados do DM706C está incorreto ou extrapolou suporte do modelo.");
}

static void TestarValidacaoSmtp()
{
    var config = new ConfiguracaoSmtpSeguro("smtp.exemplo.invalid", 587, "noc@exemplo.invalid",
        ["operacao@exemplo.invalid"], "usuario", "segredo-forte", true);
    config.Validar();
    bool rejeitado = false;
    try { (config with { UsarStartTls = false }).Validar(); }
    catch (ArgumentException) { rejeitado = true; }
    Exigir(rejeitado, "Canal SMTP aceitou transporte sem STARTTLS.");
}

static void TestarSyslogRfc5424()
{
    const string texto = "<34>1 2026-12-24T20:15:30.123Z roteador-01 bgp 4321 ADJCHANGE [meta sequenceId=\"42\" peer=\"192.0.2.1\"] BGP neighbor established";
    var evento = InterpretadorSyslog.Interpretar(Encoding.UTF8.GetBytes(texto), "192.0.2.10", DateTimeOffset.UtcNow);
    Exigir(evento.Formato == "RFC5424" && evento.Facilidade == 4 && evento.Severidade == SeveridadeSyslog.Critico,
        "PRI RFC 5424 interpretado incorretamente.");
    Exigir(evento.Hostname == "roteador-01" && evento.Aplicacao == "bgp" && evento.IdentificadorDoProcesso == "4321",
        "Campos de identificação RFC 5424 divergentes.");
    Exigir(evento.DadosEstruturados.TryGetValue("meta.peer", out var peer) && peer == "192.0.2.1",
        "Structured data não foi interpretado.");
    Exigir(evento.Mensagem == "BGP neighbor established", "Mensagem RFC 5424 divergente.");
}

static void TestarSyslogRfc3164()
{
    const string texto = "<13>Dec 24 20:15:30 switch-01 IFNET/4/IF_STATE: Interface up";
    var evento = InterpretadorSyslog.Interpretar(Encoding.UTF8.GetBytes(texto), "198.51.100.2", DateTimeOffset.UtcNow);
    Exigir(evento.Formato == "RFC3164" && evento.Facilidade == 1 && evento.Severidade == SeveridadeSyslog.Notificacao,
        "PRI RFC 3164 interpretado incorretamente.");
    Exigir(evento.GeradoEmUtc is null, "Parser inventou timezone/ano para timestamp RFC 3164 legado.");
    Exigir(evento.Hostname == "switch-01" && evento.Mensagem.Contains("Interface up", StringComparison.Ordinal),
        "Cabeçalho ou mensagem RFC 3164 divergente.");
}

static void TestarSyslogInvalido()
{
    foreach (string texto in new[] { "<192>mensagem", "<x>mensagem", "<13>1 timestamp-invalido host app 1 msg - texto", "<13>1 2026-12-24T20:15:30 host app 1 msg - texto", "<13>1 ts host app 1 msg [sd sem-fechamento texto" })
    {
        bool rejeitado = false;
        try { _ = InterpretadorSyslog.Interpretar(Encoding.UTF8.GetBytes(texto), "127.0.0.1", DateTimeOffset.UtcNow); }
        catch (FormatException) { rejeitado = true; }
        Exigir(rejeitado, $"Mensagem Syslog inválida aceita: {texto}");
    }
    bool tamanhoRejeitado = false;
    try { _ = InterpretadorSyslog.Interpretar(new byte[InterpretadorSyslog.TamanhoMaximoMensagem + 1], "127.0.0.1", DateTimeOffset.UtcNow); }
    catch (ArgumentOutOfRangeException) { tamanhoRejeitado = true; }
    Exigir(tamanhoRejeitado, "Datagrama acima do limite foi aceito.");
}

static void TestarRegrasSyslog()
{
    var evento = InterpretadorSyslog.Interpretar(Encoding.UTF8.GetBytes("<11>1 2026-12-24T20:15:30Z roteador-01 bgp 1 ADJCHANGE - BGP peer down"),
        "192.0.2.1", DateTimeOffset.UtcNow);
    var regra = new RegraDeEvento(Guid.NewGuid(), "BGP crítico", true, SeveridadeSyslog.Erro,
        Facilidade: 1, TextoContido: "peer down", Hostname: "roteador-01", EstadoGerado: EstadoDeSensor.Critico);
    var resultado = new AvaliadorDeRegrasDeEvento().Avaliar(evento, [regra]);
    Exigir(resultado.Correspondente && resultado.Estado == EstadoDeSensor.Critico,
        "Regra Syslog válida não foi acionada.");
    var regraIncompativel = regra with { Hostname = "outro-host" };
    Exigir(!new AvaliadorDeRegrasDeEvento().Avaliar(evento, [regraIncompativel]).Correspondente,
        "Regra foi acionada para hostname divergente.");
}

static void TestarRepositorioSyslog()
{
    string pasta = Path.Combine(Path.GetTempPath(), "Netgatewaysaver-syslog", Guid.NewGuid().ToString("N"));
    string caminho = Path.Combine(pasta, "eventos.json");
    try
    {
        var evento = InterpretadorSyslog.Interpretar(Encoding.UTF8.GetBytes("<13>1 2026-12-24T20:15:30Z host app 1 TEST - teste"),
            "203.0.113.10", DateTimeOffset.UtcNow, simulado: true);
        var repositorio = new RepositorioJsonDeEventosSyslog(caminho);
        repositorio.RegistrarAsync(evento).GetAwaiter().GetResult();
        repositorio.RegistrarAsync(evento).GetAwaiter().GetResult();
        var consultados = repositorio.ConsultarAsync(DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddMinutes(5)).GetAwaiter().GetResult();
        Exigir(consultados.Count == 1 && consultados[0].DadosSimulados,
            "Persistência ou deduplicação Syslog falhou.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}


static void TestarCatalogoDeSensores()
{
    var sensores = CatalogoDeSensores.Consultar();
    Exigir(sensores.Count >= 30, "Catálogo de sensores está incompleto.");
    Exigir(sensores.Select(x => x.Identificador).Distinct(StringComparer.Ordinal).Count() == sensores.Count,
        "Existem identificadores duplicados.");
    Exigir(CatalogoDeSensores.Obter("snmp.interface.traffic") is not null, "Sensor de tráfego não encontrado.");
    Exigir(sensores.Any(x => x.Identificador == "ipfix.traffic"), "Sensor IPFIX ausente.");
}

static void TestarLimitesDeSensores()
{
    var limites = new LimiteDeSensor[]
    {
        new("aviso", TipoDeLimiteDeSensor.MaiorQue, 70, Estado: EstadoDeSensor.Aviso),
        new("critico", TipoDeLimiteDeSensor.MaiorQue, 90, Estado: EstadoDeSensor.Critico)
    };
    Exigir(AvaliadorDeLimitesDeSensor.Avaliar(75, limites).Estado == EstadoDeSensor.Aviso, "Aviso não identificado.");
    Exigir(AvaliadorDeLimitesDeSensor.Avaliar(95, limites).Estado == EstadoDeSensor.Critico, "Crítico não identificado.");
    Exigir(AvaliadorDeLimitesDeSensor.Avaliar(50, limites).Estado == EstadoDeSensor.Saudavel, "Valor saudável classificado incorretamente.");
}

static void TestarHistoricoJsonDeSensores()
{
    string pasta = Path.Combine(Path.GetTempPath(), "Netgatewaysaver-testes", Guid.NewGuid().ToString("N"));
    string caminho = Path.Combine(pasta, "historico.json");
    try
    {
        var repositorio = new RepositorioJsonDeHistoricoDeSensores(caminho);
        var instante = DateTimeOffset.UtcNow;
        var amostra = new AmostraDeSensor(Guid.NewGuid(), "lab-router-01", "snmp.cpu", 42,
            UnidadeDeMedida.Percentual, instante, "simulador", true);
        repositorio.RegistrarAsync(amostra).GetAwaiter().GetResult();
        repositorio.RegistrarAsync(amostra).GetAwaiter().GetResult();
        var resultado = repositorio.ConsultarAsync(amostra.SensorId, instante.AddMinutes(-1), instante.AddMinutes(1), 10)
            .GetAwaiter().GetResult();
        Exigir(resultado.Count == 1, "Amostra duplicada foi persistida.");
        Exigir(resultado[0].DadosSimulados, "Origem simulada não foi preservada.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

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

static void TestarAdaptadorSimulado()
{
    var adaptador = new AdaptadorSimuladoMultifabricante();
    var conexao = new ContextoDeConexaoDeEquipamento("127.0.0.1", 161,
        ProtocoloDeGerenciamento.Desconhecido, "laboratorio", TimeSpan.FromSeconds(2));
    var descoberta = adaptador.DescobrirIdentidadeAsync(conexao).GetAwaiter().GetResult();
    var contexto = new ContextoDeColeta("lab-01", DateTimeOffset.UtcNow, TimeSpan.FromMinutes(2));
    var interfaces = adaptador.ColetarInterfacesAsync(conexao, contexto).GetAwaiter().GetResult();
    var rotas = adaptador.ColetarRotasAsync(conexao, contexto).GetAwaiter().GetResult();
    var canais = adaptador.ColetarCanaisOpticosAsync(conexao, contexto).GetAwaiter().GetResult();
    var alarmes = adaptador.ColetarAlarmesAsync(conexao, contexto).GetAwaiter().GetResult();

    Exigir(adaptador.Reconhece(descoberta.Identidade), "O adaptador não reconheceu a identidade simulada.");
    Exigir(interfaces.Itens.Count >= 2 && interfaces.Itens.All(x => x.Origem == adaptador.Identificador), "Interfaces não foram normalizadas.");
    Exigir(rotas.Itens.Any(x => x.Prefixo.Contains(':')), "A rota IPv6 simulada não foi entregue.");
    Exigir(canais.Itens.Count > 0 && canais.Avisos.Any(x => x.Contains("SIMULAÇÃO")), "A telemetria óptica não identifica sua origem sintética.");
    Exigir(alarmes.Itens.Count > 0, "Alarmes simulados não foram entregues.");
}

static void TestarExecutorMultifabricante()
{
    var adaptador = new AdaptadorSimuladoMultifabricante();
    var registro = new RegistroDeAdaptadoresDeEquipamento([adaptador]);
    var executor = new ExecutorDeColetasMultifabricante(registro, 2);
    var identidade = new IdentidadeDeEquipamento("Simulador", "Laboratorio", "Roteador-Simulado", "sim-1.0", null, "lab-01");
    var conexao = new ContextoDeConexaoDeEquipamento("127.0.0.1", 161,
        ProtocoloDeGerenciamento.Desconhecido, "laboratorio", TimeSpan.FromSeconds(2));
    string resultado = executor.ExecutarAsync(identidade, conexao,
        (selecionado, token) => Task.FromResult(selecionado.Identificador), CancellationToken.None)
        .GetAwaiter().GetResult();
    Exigir(resultado == adaptador.Identificador, "O executor não selecionou o adaptador correspondente.");

    var timeoutInvalido = conexao with { Timeout = TimeSpan.Zero };
    bool rejeitado = false;
    try
    {
        executor.ExecutarAsync(identidade, timeoutInvalido,
            (selecionado, token) => Task.FromResult(selecionado.Identificador)).GetAwaiter().GetResult();
    }
    catch (ArgumentOutOfRangeException) { rejeitado = true; }
    Exigir(rejeitado, "O executor aceitou timeout inválido.");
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

static void TestarDiagnosticoDeRede()
{
    var semWifi = MotorDeDiagnosticos.Analisar(null, [], EstatisticasDeLatencia.Empty, EstatisticasDeLatencia.Empty, false);
    Exigir(semWifi.Score == 90 && semWifi.Findings.Any(x => x.Title == "Gateway não encontrado"),
        "A análise de latência deve registrar a falta de gateway.");
    var rede = new RedeWifi { Bssid = "02:00:00:00:00:01", Ssid = "Teste de diagnóstico",
        Rssi = -85, Band = FaixaWifi.Ghz5, Channel = 36, Security = "Aberta" };
    var comWifi = MotorDeDiagnosticos.Analisar(rede, [rede], EstatisticasDeLatencia.Empty, EstatisticasDeLatencia.Empty, false);
    Exigir(comWifi.Score == 45
        && comWifi.Findings.Any(x => x.Title == "Sinal muito fraco")
        && comWifi.Findings.Any(x => x.Title == "Rede sem senha")
        && comWifi.Findings.Any(x => x.Title == "Gateway não encontrado"),
        "As duas análises devem registrar as penalidades usando o mesmo delegado.");
    var latencia = new EstatisticasDeLatencia(31, 10, 100, 53, 0, 5);
    var diagnostico = MotorDeDiagnosticos.Analisar(null, [], latencia, EstatisticasDeLatencia.Empty, true);
    Exigir(diagnostico.Findings.Any(x => x.Title == "Oscila\u00e7\u00e3o muito alta")
        && diagnostico.Findings.Any(x => x.Title == "Lat\u00eancia elevada at\u00e9 o roteador"
            && x.Detail.StartsWith("M\u00e9dia", StringComparison.Ordinal)),
        "Os títulos e detalhes do diagnóstico devem preservar os caracteres Unicode.");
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
    BinaryPrimitives.WriteUInt16BigEndian(noLimite.AsSpan(2, 2), ushort.MaxValue);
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
        Netgatewaysaver.Models.TipoDeMetricaOptica.PotenciaRxDbm, -26, "dBm",
        DateTime.UtcNow, "teste");
    var limite = new Netgatewaysaver.Models.LimiteDeMetricaOptica(
        Netgatewaysaver.Models.TipoDeMetricaOptica.PotenciaRxDbm, -28, -25, -5, 0, "dBm");
    Exigir(analisador.Avaliar(leitura, limite).Severidade == Netgatewaysaver.Models.Severidade.Warning,
        "Potência abaixo do limite de atenção não foi classificada como aviso.");
    Exigir(analisador.Avaliar(leitura with { Valor = -24 }, limite).Severidade == Severidade.Ok, "Potência dentro da faixa saudável gerou alarme.");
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
    try { servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.Validada, "Validar agora", tecnico); }
    catch (InvalidOperationException) { transicaoBloqueada = true; }
    Exigir(transicaoBloqueada, "Transição direta de aberta para validada foi aceita.");
    servico.Atribuir(ordem.Id, tecnico.Id, tecnico.Nome, tecnico);
    servico.AlterarEstado(ordem.Id, EstadoDaOrdemDeServico.EmExecucao, "Início do trabalho", tecnico);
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


static void TestarCorrelacaoDeIncidentes()
{
    string pasta = Path.Combine(Path.GetTempPath(), "Netgatewaysaver-incidentes", Guid.NewGuid().ToString("N"));
    try
    {
        var repositorio = new RepositorioJsonDeIncidentes(Path.Combine(pasta, "incidentes.json"));
        var servico = new ServicoDeIncidentes(repositorio);
        DateTimeOffset agora = DateTimeOffset.UtcNow;
        var primeiro = InterpretadorSyslog.Interpretar(Encoding.UTF8.GetBytes("<11>1 2026-12-24T20:15:30Z edge-01 bgp 10 PEERDOWN - peer down"), "192.0.2.10", agora, simulado: true);
        var segundo = primeiro with { Id = Guid.NewGuid(), RecebidoEmUtc = agora.AddSeconds(2), Mensagem = "peer   down" };
        var a = servico.RegistrarEventoAsync(primeiro, EstadoDeSensor.Aviso).GetAwaiter().GetResult();
        var b = servico.RegistrarEventoAsync(segundo, EstadoDeSensor.Critico).GetAwaiter().GetResult();
        Exigir(a.Id == b.Id && b.QuantidadeDeEventos == 2, "Eventos equivalentes não foram correlacionados.");
        Exigir(b.Severidade == EstadoDeSensor.Critico && b.EventosRelacionados.Count == 2, "Severidade ou vínculo dos eventos não foi atualizado.");
        var repetido = servico.RegistrarEventoAsync(segundo, EstadoDeSensor.Critico).GetAwaiter().GetResult();
        Exigir(repetido.QuantidadeDeEventos == 2 && repetido.EventosRelacionados.Count == 2,
            "Evento com o mesmo identificador foi contabilizado novamente.");
        Exigir(b.DadosSimulados, "Origem simulada não foi preservada no incidente.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}

static void TestarCicloDeVidaDeIncidentes()
{
    string pasta = Path.Combine(Path.GetTempPath(), "Netgatewaysaver-incidentes", Guid.NewGuid().ToString("N"));
    try
    {
        var repositorio = new RepositorioJsonDeIncidentes(Path.Combine(pasta, "incidentes.json"));
        var servico = new ServicoDeIncidentes(repositorio);
        var evento = InterpretadorSyslog.Interpretar(Encoding.UTF8.GetBytes("<11>1 2026-12-24T20:15:30Z edge-02 bgp 10 PEERDOWN - peer down"), "192.0.2.11", DateTimeOffset.UtcNow);
        var incidente = servico.RegistrarEventoAsync(evento, EstadoDeSensor.Critico).GetAwaiter().GetResult();
        incidente = servico.AlterarEstadoAsync(incidente.Id, EstadoDeIncidente.Reconhecido, "operador-noc", versaoEsperada: incidente.Versao).GetAwaiter().GetResult();
        incidente = servico.AlterarEstadoAsync(incidente.Id, EstadoDeIncidente.EmAtendimento, "operador-noc", "Analisando peer.").GetAwaiter().GetResult();
        incidente = servico.AlterarEstadoAsync(incidente.Id, EstadoDeIncidente.Resolvido, "operador-noc").GetAwaiter().GetResult();
        Exigir(incidente.Estado == EstadoDeIncidente.Resolvido && incidente.ResolvidoEmUtc is not null, "Resolução não registrada.");
        bool transicaoInvalida = false;
        try { _ = servico.AlterarEstadoAsync(incidente.Id, EstadoDeIncidente.EmAtendimento, "operador-noc").GetAwaiter().GetResult(); }
        catch (InvalidOperationException) { transicaoInvalida = true; }
        Exigir(transicaoInvalida, "Transição inválida foi aceita.");
        Exigir(incidente.Historico.Count == 4, "Histórico de mudanças incompleto.");
    }
    finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
}


static void TestarNotificacaoSnmpValida()
{
    var notificacao = new NotificacaoSnmp(Guid.NewGuid(), DateTimeOffset.UtcNow, "192.0.2.25",
        VersaoNotificacaoSnmp.V2c, "1.3.6.1.6.3.1.1.5.3", "switch-lab",
        [new VariavelDeNotificacaoSnmp("1.3.6.1.2.1.2.2.1.1.7", "Integer32", "7")],
        false, true);
    var validacao = NormalizadorDeNotificacoesSnmp.Validar(notificacao);
    var evento = NormalizadorDeNotificacoesSnmp.ConverterParaEvento(notificacao);
    Exigir(validacao.Aceita && validacao.EstadoSugerido == EstadoDeSensor.Critico, "Trap linkDown não foi classificado como crítico.");
    Exigir(evento.Formato == "SNMP-Notification" && evento.DadosSimulados, "Origem ou formato da notificação não foi preservado.");
    Exigir(evento.DadosEstruturados["snmp.varbind.0.oid"] == "1.3.6.1.2.1.2.2.1.1.7", "Varbind não foi normalizado.");
}

static void TestarNotificacaoSnmpInvalida()
{
    var baseValida = new NotificacaoSnmp(Guid.NewGuid(), DateTimeOffset.UtcNow, "192.0.2.25",
        VersaoNotificacaoSnmp.V2c, "1.3.6.1.6.3.1.1.5.3", null, [], false);
    Exigir(!NormalizadorDeNotificacoesSnmp.Validar(baseValida with { EnderecoDeOrigem = "origem-invalida" }).Aceita, "Origem inválida foi aceita.");
    Exigir(!NormalizadorDeNotificacoesSnmp.Validar(baseValida with { OidDaNotificacao = "1.3..6" }).Aceita, "OID inválido foi aceito.");
    Exigir(!NormalizadorDeNotificacoesSnmp.Validar(baseValida with { Versao = VersaoNotificacaoSnmp.Desconhecida }).Aceita, "Versão desconhecida foi aceita.");
    Exigir(!NormalizadorDeNotificacoesSnmp.Validar(baseValida with { Variaveis = [new VariavelDeNotificacaoSnmp("1.3.6", "OctetString", new string('x', 4097))] }).Aceita, "Varbind acima do limite foi aceito.");
}

static void TestarWarmStartNaoCritico()
{
    var notificacao = new NotificacaoSnmp(Guid.NewGuid(), DateTimeOffset.UtcNow, "192.0.2.25",
        VersaoNotificacaoSnmp.V2c, "1.3.6.1.6.3.1.1.5.2", "roteador-lab", [], false);
    var validacao = NormalizadorDeNotificacoesSnmp.Validar(notificacao);
    Exigir(validacao.Aceita && validacao.EstadoSugerido == EstadoDeSensor.Aviso, "warmStart deve ser informativo/aviso, não falha crítica.");
}


static void TestarInterpretadorSnmpV2c()
{
    byte[] pacote = Convert.FromHexString("304002010104067075626c6963a7330201010201000201003028300d06082b060102010103004301003017060a2b06010603010104010006092b0601060301010503");
    var interpretador = new InterpretadorDatagramaSnmpV1V2c(new HashSet<string>(StringComparer.Ordinal) { "public" });
    var notificacao = interpretador.InterpretarAsync(pacote,
        new System.Net.IPEndPoint(System.Net.IPAddress.Parse("192.0.2.10"), 49152)).GetAwaiter().GetResult();
    Exigir(notificacao is not null && notificacao.Versao == VersaoNotificacaoSnmp.V2c, "Trap v2c não foi identificado.");
    Exigir(notificacao!.OidDaNotificacao == "1.3.6.1.6.3.1.1.5.3", "OID snmpTrapOID.0 divergente.");
    var repetida = interpretador.InterpretarAsync(pacote,
        new System.Net.IPEndPoint(System.Net.IPAddress.Parse("192.0.2.10"), 49152)).GetAwaiter().GetResult();
    Exigir(repetida?.Id == notificacao.Id, "O mesmo datagrama SNMP não recebeu identidade idempotente.");
    Exigir(notificacao.Variaveis.Count == 2 && !notificacao.Confirmada, "Varbinds ou semântica não confirmada do Trap incorretos.");
}

static void TestarInterpretadorSnmpV1()
{
    byte[] pacote = Convert.FromHexString("302602010004067075626c6963a41906062b06010401094004c00002010201020201004301003000");
    var interpretador = new InterpretadorDatagramaSnmpV1V2c(new HashSet<string>(StringComparer.Ordinal) { "public" });
    var notificacao = interpretador.InterpretarAsync(pacote,
        new System.Net.IPEndPoint(System.Net.IPAddress.Parse("192.0.2.11"), 49152)).GetAwaiter().GetResult();
    Exigir(notificacao is not null && notificacao.Versao == VersaoNotificacaoSnmp.V1, "Trap v1 não foi identificado.");
    Exigir(notificacao!.OidDaNotificacao == "1.3.6.1.6.3.1.1.5.3", "Trap genérico linkDown v1 mapeado incorretamente.");
}

static void TestarInterpretadorSnmpRejeitaEntradaInvalida()
{
    byte[] pacote = Convert.FromHexString("304002010104067075626c6963a7330201010201000201003028300d06082b060102010103004301003017060a2b06010603010104010006092b0601060301010503");
    var interpretador = new InterpretadorDatagramaSnmpV1V2c(new HashSet<string>(StringComparer.Ordinal) { "privada" });
    bool comunidadeRejeitada = false;
    try { _ = interpretador.InterpretarAsync(pacote, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1)).GetAwaiter().GetResult(); }
    catch (UnauthorizedAccessException) { comunidadeRejeitada = true; }
    Exigir(comunidadeRejeitada, "Comunidade não autorizada foi aceita.");
    bool truncadoRejeitado = false;
    try { _ = interpretador.InterpretarAsync(pacote[..^1], new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1)).GetAwaiter().GetResult(); }
    catch (InvalidDataException) { truncadoRejeitado = true; }
    Exigir(truncadoRejeitado, "Datagrama BER truncado foi aceito.");
}


static void TestarInterpretadorSnmpAceitaInformEConfirma()
{
    byte[] pacote = Convert.FromHexString("304002010104067075626c6963a7330201010201000201003028300d06082b060102010103004301003017060a2b06010603010104010006092b0601060301010503");
    pacote[13] = 0xA6;
    var interpretador = new InterpretadorDatagramaSnmpV1V2c(new HashSet<string>(StringComparer.Ordinal) { "public" });
    var origem = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1162);
    var notificacao = interpretador.InterpretarAsync(pacote, origem).GetAwaiter().GetResult();
    Exigir(notificacao is not null && notificacao.Confirmada
        && notificacao.OidDaNotificacao == "1.3.6.1.6.3.1.1.5.3", "Inform não foi interpretado como notificação confirmada.");
    byte[]? ack = interpretador.CriarConfirmacao(pacote);
    Exigir(ack is not null && ack.Length > 0 && ack[0] == 0x30, "ACK SNMPv2c não foi gerado.");
    Exigir(ack.Contains((byte)0xA2), "ACK não contém Response-PDU.");
    pacote[13] = 0xA7;
    Exigir(interpretador.CriarConfirmacao(pacote) is null, "Trap v2c recebeu ACK indevido.");
}

static void TestarConfiguracaoReceptorSnmp()
{
    var origens = new HashSet<System.Net.IPAddress> { System.Net.IPAddress.Loopback };
    var configuracao = new ConfiguracaoDoReceptorSnmpUdp(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1162), OrigensPermitidas: origens);
    configuracao.Validar();
    bool rejeitou = false;
    try { new ConfiguracaoDoReceptorSnmpUdp(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1162)).Validar(); }
    catch (ArgumentException) { rejeitou = true; }
    Exigir(rejeitou, "Receptor SNMP aceitou configuração sem allowlist de origens.");
    rejeitou = false;
    try
    {
        new ConfiguracaoDoReceptorSnmpUdp(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1162), 100, origens).Validar();
    }
    catch (ArgumentOutOfRangeException) { rejeitou = true; }
    Exigir(rejeitou, "Limite de datagrama inferior ao mínimo foi aceito.");
    rejeitou = false;
    try
    {
        new ConfiguracaoDoReceptorSnmpUdp(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1162), OrigensPermitidas: origens, CapacidadeDaFila: 0).Validar();
    }
    catch (ArgumentOutOfRangeException) { rejeitou = true; }
    Exigir(rejeitou, "Fila sem capacidade foi aceita.");
    rejeitou = false;
    try
    {
        new ConfiguracaoDoReceptorSnmpUdp(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1162),
            OrigensPermitidas: origens, LimiteDePacotesPorSegundoPorOrigem: 0).Validar();
    }
    catch (ArgumentOutOfRangeException) { rejeitou = true; }
    Exigir(rejeitou, "Limitador de taxa sem limite foi aceito.");
}


static void TestarTopologiaOpticaValida()
{
    Guid equipamento = Guid.NewGuid();
    var ots = new EntidadeDeTransporteOptico(Guid.NewGuid(), equipamento, "OTS-01", CamadaDeTransporteOptico.OTSn);
    var oms = new EntidadeDeTransporteOptico(Guid.NewGuid(), equipamento, "OMS-01", CamadaDeTransporteOptico.OMSn, ots.Id);
    var och = new EntidadeDeTransporteOptico(Guid.NewGuid(), equipamento, "OCH-193.1", CamadaDeTransporteOptico.OCh, oms.Id,
        IdentificadorDoCanal: "C31", FrequenciaCentralTerahertz: 193.1, LarguraDoCanalGigahertz: 50, CapacidadeBitsPorSegundo: 100_000_000_000);
    var otu = new EntidadeDeTransporteOptico(Guid.NewGuid(), equipamento, "OTU4-01", CamadaDeTransporteOptico.OTUk, och.Id, InterfaceLocal: "0/1/0");
    var odu = new EntidadeDeTransporteOptico(Guid.NewGuid(), equipamento, "ODU4-01", CamadaDeTransporteOptico.ODUk, otu.Id, InterfaceLocal: "0/1/0");
    var enlace = new EnlaceDeTransporteOptico(Guid.NewGuid(), odu.Id, och.Id, "ENLACE-LAB", 12.5, 3.2, true);
    var resultado = new ValidadorDeTopologiaOptica().Validar([ots, oms, och, otu, odu], [enlace]);
    Exigir(resultado.Valida, string.Join(" | ", resultado.Erros));
}

static void TestarTopologiaOpticaInvalida()
{
    Guid equipamento = Guid.NewGuid();
    var primeiro = new EntidadeDeTransporteOptico(Guid.NewGuid(), equipamento, "OTS-A", CamadaDeTransporteOptico.OTSn);
    var segundo = new EntidadeDeTransporteOptico(Guid.NewGuid(), equipamento, "ODU-B", CamadaDeTransporteOptico.ODUk, primeiro.Id,
        FrequenciaCentralTerahertz: double.NaN);
    var ciclo = primeiro with { EntidadeSuperiorId = segundo.Id };
    var resultado = new ValidadorDeTopologiaOptica().Validar([ciclo, segundo]);
    Exigir(!resultado.Valida, "Topologia com hierarquia incompatível e frequência inválida foi aceita.");
    Exigir(resultado.Erros.Any(x => x.Contains("Hierarquia incompatível", StringComparison.Ordinal)), "Camadas incompatíveis não foram identificadas.");
    Exigir(resultado.Erros.Any(x => x.Contains("Ciclo detectado", StringComparison.Ordinal)), "Ciclo hierárquico não foi identificado.");
    Exigir(resultado.Erros.Any(x => x.Contains("Frequência central inválida", StringComparison.Ordinal)), "Frequência não finita foi aceita.");
}

static void TestarChaveEstavelDeIncidenteOptico()
{
    Guid elemento = Guid.NewGuid();
    DateTimeOffset agora = DateTimeOffset.UtcNow;
    EventoSyslog Criar(string mensagem, string metrica, Guid id) => new(
        id, agora, agora, "olt-pop-01", null, "netgatewaysaver-optico", null,
        $"optico-{elemento:N}-{metrica}", 16, SeveridadeSyslog.Aviso,
        mensagem, new Dictionary<string, string>
        {
            ["elementoOpticoId"] = elemento.ToString("D"),
            ["metrica"] = metrica
        }, "interno-optico");
    var primeiro = Criar("RX=-21.5 dBm", "PotenciaRx", Guid.NewGuid());
    var segundo = Criar("RX=-24.8 dBm", "PotenciaRx", Guid.NewGuid());
    var outraMetrica = Criar("TX=-1.0 dBm", "PotenciaTx", Guid.NewGuid());
    Exigir(ServicoDeIncidentes.CriarChave(primeiro) == ServicoDeIncidentes.CriarChave(segundo),
        "Valores ópticos variáveis não devem fragmentar um incidente.");
    Exigir(ServicoDeIncidentes.CriarChave(primeiro) != ServicoDeIncidentes.CriarChave(outraMetrica),
        "Métricas distintas não podem compartilhar a mesma identidade de incidente.");
}

sealed class CanalDeTeste : ICanalDeNotificacao
{
    public int Quantidade { get; private set; }
    public Task EnviarAsync(NotificacaoOperacional notificacao, CancellationToken cancellationToken = default)
    {
        Quantidade++;
        return Task.CompletedTask;
    }
}


sealed class InterpretadorSnmpDeTeste : IInterpretadorDatagramaSnmp
{
    public int Quantidade { get; private set; }
    public ValueTask<NotificacaoSnmp?> InterpretarAsync(ReadOnlyMemory<byte> datagrama,
        System.Net.IPEndPoint origem, CancellationToken cancellationToken = default)
    {
        Quantidade++;
        return ValueTask.FromResult<NotificacaoSnmp?>(new NotificacaoSnmp(Guid.NewGuid(), DateTimeOffset.UtcNow,
            origem.Address.ToString(), VersaoNotificacaoSnmp.Desconhecida, "1.3.6.1.6.3.1.1.5.1", null, [], false));
    }
}
