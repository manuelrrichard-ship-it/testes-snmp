using Microsoft.Extensions.Hosting;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Campo;
using Netgatewaysaver.Services.Eventos;
using Netgatewaysaver.PostgreSql;
using Npgsql;
using Netgatewaysaver.Security;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

public sealed class CentralNoc : IAsyncDisposable
{
    private readonly Func<IReadOnlyList<DispositivoInventariado>> inventario;
    private readonly MonitorSnmp monitor;
    private readonly UsuarioAutenticado usuario;
    private readonly CadastroNoc cadastro;
    private readonly IRepositorioDeHistoricoDeSensores historico;
    private readonly DadosNoc dados;
    private readonly ColetorDeSensores coletor;
    private readonly ServicoDeExecucaoDeSensores sensores;
    private readonly EventosNoc eventos;
    private readonly RepositorioJsonDeOrdensDeServico arquivoOrdens;
    private readonly ServicoDeOrdensDeServico ordens;
    private AtorOperacional Operador => new(usuario.Id,usuario.NomeDeUsuario,usuario.Cargo.ToString());
    private sealed record PedidoReservaIpam(long Revisao,ReservaIpam Reserva,bool Excluir);
    private sealed record RevisaoIpam(long Revisao);
    private sealed record DescobertaIpam(int? Porta);
    private sealed record MudancaDeIncidente(EstadoDeIncidente Estado,long Versao,string Observacao);
    private sealed record AcaoDeCampo(string Acao,string Texto="",string Resultado="",int Estado=0,
        Guid? Enlace=null,string Unidade="",double? Valor=null,string Instrumento="",string Ponto="");
    private readonly ReceptorDeFluxos fluxos;
    private readonly TabelasDeRede tabelas = new();
    private readonly LimiteDeConsultasDeEngenharia consultasEngenharia = new();
    private readonly RegistroDeLeiturasBackbone registroBackbone=new();
    private readonly EngenhariaDeCamadaDois camadaDois = new();
    private readonly DescobertaAgendada? descobertaAgendada;
    private readonly ConcurrentDictionary<Guid, EstadoDoDispositivo> amostras = new();
    private readonly CancellationTokenSource fim = new();
    private readonly List<Task> processos = [];
    private readonly WebApplication app;
    private readonly object travaEntrada = new();
    private string? bilhete;
    private long criacaoBilhete;
    private string? token;
    private long ultimoAcesso;
    private readonly SemaphoreSlim acesso = new(8, 8);
    private readonly FileStream exclusiva;
    private string? origem;
    private bool encerrada;
    private DateOnly expurgo;
    private DateTimeOffset descobrir;
    private string? erroDescoberta;
    private string? manutencao;
    private CentralNoc(DadosNoc dados, MonitorSnmp monitor)
    {
        usuario = SessaoAplicacao.UsuarioAtual;
        Validar();
        this.dados = dados;
        fluxos = new(dados.Fluxos);
        this.monitor = monitor;
        string pasta = dados.Pasta;
        descobertaAgendada=DescobertaAgendada.Abrir(pasta);
        inventario = () => dados.Equipamentos;
        cadastro = dados.Cadastro;
        historico = dados.Historico;
        arquivoOrdens=new(Path.Combine(pasta,"ordens-noc.json"));
        ordens=new(arquivoOrdens);
        eventos = new(pasta, cadastro, dados.Incidentes);
        coletor = new(cadastro, inventario);
        sensores = new(coletor, historico, monitor.Alarms, 12);
        sensores.EstadoAtualizado += eventos.Receber;
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ApplicationName = typeof(CentralNoc).Assembly.GetName().Name });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Listen(IPAddress.Loopback, 0);
            k.Limits.MaxRequestBodySize = 16384;
            k.Limits.MaxConcurrentConnections = 32;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
        });
        app = builder.Build();
        app.Run(ResponderAsync);
        exclusiva = new FileStream(Path.Combine(pasta, "noc.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    public static async Task<CentralNoc> IniciarAsync(DadosNoc dados, MonitorSnmp monitor,
        bool iniciarMonitor = false)
    {
        var central = new CentralNoc(dados, monitor);
        try
        {
            await central.app.StartAsync().ConfigureAwait(false);
            central.origem = central.app.Urls.Single();
            if (!central.origem.StartsWith("http://127.0.0.1:", StringComparison.Ordinal)) throw new InvalidOperationException();
            monitor.Polled += central.Atualizar;
            var ct = central.fim.Token;
            if (iniciarMonitor) central.processos.Add(Task.Run(() => monitor.ExecutarMonitoramentoAsync(central.inventario, ct)));
            if (dados.CentralExterna) central.processos.Add(Task.Run(central.AcompanharCentralAsync));
            else
            {
                central.processos.Add(Task.Run(() => central.sensores.ExecutarAsync(central.Configuracoes, ct)));
                central.processos.Add(Task.Run(() => central.eventos.ProcessarAsync(ct)));
                if (dados.Sondas != null)
                    central.processos.Add(Task.Run(() => central.eventos.AcompanharPopsAsync(dados.Sondas,ct)));
                central.processos.Add(Task.Run(() => central.eventos.DespacharAsync(ct)));
                central.processos.Add(Task.Run(() => central.fluxos.ExecutarAsync(ct)));
            }
            if(central.descobertaAgendada!=null)
                central.processos.Add(Task.Run(()=>central.descobertaAgendada.ExecutarAsync(ct)));
            central.processos.Add(Task.Run(central.VigiarAsync));
            return central;
        }
        catch { await central.DisposeAsync(); throw; }
    }
    private void Validar()
    {
        var u = SessaoAplicacao.UsuarioAtual;
        if (u.Id != usuario.Id || u.AutenticadoEm != usuario.AutenticadoEm ||
            u.Cargo is not (CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes)) throw new UnauthorizedAccessException();
    }
    internal string Endereco
    {
        get
        {
            Validar();
            fim.Token.ThrowIfCancellationRequested();
            lock (travaEntrada)
            {
                bilhete = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                criacaoBilhete = Stopwatch.GetTimestamp();
                return origem + "/#" + bilhete;
            }
        }
    }
    private string? Autorizar(string recebido, bool entrar)
    {
        if (recebido.Length != 71 || !recebido.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            || !recebido[7..].All(char.IsAsciiHexDigit)) return null;
        static bool Igual(string valor, string esperado) => CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(valor[7..]), Encoding.ASCII.GetBytes(esperado));
        lock (travaEntrada)
        {
            if (entrar)
            {
                if (bilhete == null || Stopwatch.GetElapsedTime(criacaoBilhete) > TimeSpan.FromSeconds(60)
                    || !Igual(recebido, bilhete)) return null;
                bilhete = null;
                token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            }
            else if (token == null || Stopwatch.GetElapsedTime(ultimoAcesso) > TimeSpan.FromMinutes(15)
                || !Igual(recebido, token)) return null;
            ultimoAcesso = Stopwatch.GetTimestamp();
            return token;
        }
    }
    public void Abrir() => Process.Start(new ProcessStartInfo(Endereco) { UseShellExecute = true })?.Dispose();
    private void Atualizar(EstadoDoDispositivo s) => amostras[s.Id] = s;
    private volatile EstadoDaCentral? instantaneo;
    private IReadOnlyList<EstadoAtualDeSensor> Leituras()
    {
        if (!dados.CentralExterna) return sensores.ConsultarEstados();
        var atual=instantaneo;
        return atual is {Recente:true} && atual.Revisao==dados.Versao ? atual.Estados : [];
    }
    private string StatusCentral()
    {
        if (!dados.CentralExterna) return eventos.Estado;
        var atual=instantaneo;
        if (atual is not {Recente:true}) return "Central sem contato";
        if (atual.Revisao!=dados.Versao) return "A central está em outra revisão. Se persistir, reabra o cliente.";
        return "Central "+atual.No+" · "+atual.Informacao;
    }
    private async Task AcompanharCentralAsync()
    {
        while (!fim.IsCancellationRequested)
        {
            try
            {
                instantaneo=await dados.LerCentralAsync(fim.Token);
                if (instantaneo is {Recente:true} r && r.Revisao>dados.Versao)
                    await dados.SincronizarDescobertasAsync(fim.Token);
            }
            catch (Exception ex) when (ex is NpgsqlException or TimeoutException or IOException or JsonException)
            { instantaneo=null; }
            await Task.Delay(4000,fim.Token);
        }
    }
    private ConfiguracaoDeSensor[] Configuracoes()
    {
        var c=cadastro.Atual;
        var regras=cadastro.Resolver(c,Leituras().ToDictionary(x=>x.SensorId));
        return c.Sondas.Select(s=>s.Configurar() with {Ativo=!regras[s.Id].Pausado && !regras[s.Id].Dependente,
            Intervalo=TimeSpan.FromSeconds(regras[s.Id].Intervalo)}).ToArray();
    }
    private async Task VigiarAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(fim.Token))
        {
            try { Validar(); }
            catch { fim.Cancel(); return; }
            if (!dados.CentralExterna && DateTimeOffset.UtcNow>=descobrir)
            {
                descobrir=DateTimeOffset.UtcNow.AddMinutes(15);
                try { await cadastro.DescobrirAsync(null,amostras,fim.Token); erroDescoberta=null; }
                catch (Exception e) when (!fim.IsCancellationRequested && e is not OutOfMemoryException)
                { erroDescoberta="Descoberta pendente · "+e.GetType().Name; }
            }
            var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
            if (dados.CentralExterna || hoje == expurgo) continue;
            expurgo = hoje;
            try
            {
                if (historico is RepositorioPostgreSqlDeHistoricoDeSensores historicoPostgreSql)
                    await historicoPostgreSql.ExpurgarAntesDeAsync(DateTimeOffset.UtcNow.AddDays(-30), fim.Token);
                else if (historico is HistoricoDiario local) local.Expurgar();
                manutencao = null;
            }
            catch (NpgsqlException) { manutencao = "Falha na retenção de histórico no PostgreSQL."; }
            catch (TimeoutException) { manutencao = "O banco demorou para concluir a retenção."; }
            catch (IOException) { manutencao = "Falha na retenção de histórico."; }
            catch (UnauthorizedAccessException) { manutencao = "Acesso negado ao histórico."; }
        }
    }
    private object Estado()
    {
        var c = cadastro.Atual;
        var pontos = c.Pontos.ToDictionary(x => x.Id);
        var leituras = Leituras().ToDictionary(x => x.SensorId);
        var regras=cadastro.Resolver(c,leituras);
        var ativos = inventario().Select(d =>
        {
            var p = pontos.GetValueOrDefault(d.Id);
            var s = d.SnmpEnabled ? amostras.GetValueOrDefault(d.Id) : null;
            bool? responde = s?.Reachable;
            if (s != null && DateTime.Now - s.At > TimeSpan.FromSeconds(Math.Max(90, d.PollSeconds * 3))) responde = null;
            return new
            {
                d.Id,
                nome = p?.Nome ?? d.Name,
                tipo = p?.Tipo ?? d.Type,
                pop = p?.Pop ?? d.Location,
                ip = d.Address,
                snmp = d.SnmpEnabled,
                versao = d.SnmpVersion,
                fabricante = d.Vendor,
                instante = s?.At,
                responde,
                cpu = responde == true ? s?.CpuPercent : null,
                portas = responde == true ? s?.Interfaces.Count : null,
                ativas = responde == true ? s?.Interfaces.Count(i => i.OperUp) : null,
                vizinhos = responde == true ? s?.Neighbors : null,
                p
            };
        }).ToArray();
        return new
        {
            ativos,
            passivos = c.Pontos.Where(x => x.Passivo),
            c.Enlaces,
            canaisOpticos=(c.CanaisOpticos??[]).Select(x=>new{x.Id,x.Alvo,x.Nome,x.Circuito}),
            paineis=c.Paineis??[],
            descobertas=c.Descobertas??[],
            modelosSnmp=c.ModelosSnmp??[],
            grupos=c.Grupos??[],
            contratos=c.Contratos??[],
            sensores = c.Sondas.Select(x =>
            {
                var e = leituras.GetValueOrDefault(x.Id);
                var regra=regras[x.Id];
                bool antigo = regra.Pausado || regra.Dependente || e?.UltimaColetaUtc < DateTimeOffset.UtcNow.AddSeconds(-Math.Max(30, 2 * regra.Intervalo));
                return new
                {
                    s = x,
                    regra,
                    estado = regra.Pausado ? "Pausado" : regra.Dependente ? "Dependente" : antigo ? "SemDados" : e?.Estado.ToString() ?? "Aguardando",
                    valor = antigo ? null : e?.ValorAtual,
                    instante = e?.UltimaColetaUtc,
                    falhas = e?.FalhasConsecutivas,
                    mensagem = antigo ? "Leitura vencida" : e?.Mensagem
                };
            }),
            alarmes = monitor.Alarms.ObterInstantaneo().Select(a => new { nivel = a.Severidade.ToString(), a.Device, a.Title, a.Detail, a.Since, a.State, a.Count }),
            avisos = StatusCentral(),
            armazenamento = dados.Origem,
            revisaoCadastro = dados.Versao,
            manutencao=erroDescoberta??manutencao,
            erro = processos.Any(t => t.IsFaulted) || dados.CentralExterna && instantaneo is not {Recente:true},
            agora = DateTimeOffset.UtcNow,
            tipos = CadastroNoc.Tipos,
            camadas = CadastroNoc.Camadas,
            catalogo = CadastroNoc.Sensores.Select(id =>
            {
                var def = CatalogoDeSensores.Obter(id)!;
                return new { id, def.Nome, unidade = def.Unidade.ToString(), snmp = CadastroNoc.EhSnmp(id) };
            })
        };
    }
    private async Task<object> ConsultarAsync(string rota, Guid id, CancellationToken ct)
    {
        switch (rota)
        {
            case "sessao": return new { ok = true };
            case "descoberta-agendada":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"descoberta agendada");
                return descobertaAgendada?.Consultar()??new InventarioDescoberto(1,[]);
            case "estado": return Estado();
            case "fluxos": SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, "fluxos"); return dados.CentralExterna?await dados.ResumoRemotoAsync(null,ct):fluxos.Resumo();
            case "ordens":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarOrdensDeServico,"ordens");
                if (id!=Guid.Empty) return ordens.Consultar(id,Operador);
                return arquivoOrdens.Listar(200,null);
            case "incidentes":
                var itens = eventos.Incidentes is RepositorioPostgreSqlDeIncidentes pg
                    ? await pg.ListarOperacionaisAsync(0, 100, ct) : await eventos.Incidentes.ListarAsync(ct);
                return itens.Where(i => !i.DadosSimulados).OrderByDescending(i => i.AtualizadoEmUtc)
                .Take(100).Select(i => new { i.Id, i.Titulo, i.Descricao, i.Versao, i.Historico, i.CriadoEmUtc, i.ResolvidoEmUtc, i.AtualizadoEmUtc, estado = i.Estado.ToString(), nivel = i.Severidade.ToString() });
            case "historico":
                if (!cadastro.Atual.Sondas.Any(s => s.Id == id)) throw new InvalidDataException("Sensor inexistente.");
                return (await historico.ConsultarAsync(id, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow, 360, ct))
                    .Select(a => new { t = a.ColetadoEmUtc, v = a.Valor, a.Origem });
            case "interfaces":
                var d = inventario().SingleOrDefault(d => d.Id == id && d.SnmpEnabled);
                if (d == null || !amostras.TryGetValue(id, out var s) || !s.Reachable ||
                    DateTime.Now - s.At > TimeSpan.FromSeconds(Math.Max(90, d.PollSeconds * 3)))
                    throw new InvalidDataException("Sem leitura SNMP atual. Aguarde o próximo ciclo.");
                return new
                {
                    s.At,
                    s.SysName,
                    s.SysDescr,
                    s.Uptime,
                    s.Neighbors,
                    interfaces = s.Interfaces.Select(i => new
                    {
                        i.Index,
                        i.Name,
                        i.Alias,
                        i.StatusText,
                        i.SpeedText,
                        i.InText,
                        i.OutText,
                        i.UtilText,
                        erros = i.ErrosValidos ? (long?)i.ErrorsDelta : null
                    })
                };
            default: throw new InvalidDataException("Recurso desconhecido.");
        }
    }
    internal async Task<DiagnosticoDeTransporte> ImpactoAsync(string rede, Guid origem, Guid destino, Guid? falha, double demanda, CancellationToken ct,Guid? queda=null)
    {
        var (mapa,estados)=await EstadosDeTransporteAsync(ct);
        return AnaliseDeTransporte.Avaliar(mapa,rede,origem,destino,falha,demanda,estados,queda);
    }

    private async Task<(Cadastro Mapa,Dictionary<Guid,EstadoDeEnlace> Estados)> EstadosDeTransporteAsync(CancellationToken ct)
    {
        var mapa = cadastro.Atual;
        var atuais = Leituras().ToDictionary(x => x.SensorId);
        var dispositivos = inventario().ToDictionary(d => d.Id);
        var regras=cadastro.Resolver(mapa,atuais);
        var medidores=mapa.Sondas.Where(x=>!regras[x.Id].Pausado && !regras[x.Id].Dependente)
            .ToDictionary(x=>x.Id,x=>x with {Intervalo=regras[x.Id].Intervalo});
        var trechos = mapa.Enlaces.Where(e => e.Engenharia!=null).ToArray();
        var pops = dados.Sondas != null && trechos.Any(e => e.Engenharia?.Pop != null)
            ? (await dados.Sondas.ConsultarAsync(null, default, default, ct)).ToDictionary(c => c.Pop) : [];
        var agora = DateTimeOffset.UtcNow;
        Dictionary<Guid,EstadoDeEnlace> estados = [];
        foreach (var e in trechos)
        {
            var amostra = amostras.GetValueOrDefault(e.A);
            if (amostra != null && (!dispositivos.TryGetValue(e.A,out var d) || !d.SnmpEnabled ||
                DateTime.Now - amostra.At > TimeSpan.FromSeconds(Math.Max(90,d.PollSeconds * 3)))) amostra = null;
            estados[e.Id] = AnaliseDeTransporte.Classificar(e,medidores,atuais,amostra,
                pops.GetValueOrDefault(e.Engenharia!.Pop ?? ""),agora);
        }
        return (mapa,estados);
    }

    private async Task<object> EditarAsync(HttpRequest req, string rota, Guid id, CancellationToken ct)
    {
        async Task<T> Ler<T>() where T : class => await req.ReadFromJsonAsync<T>(ct) ?? throw new InvalidDataException("Requisição inválida.");
        switch (rota)
        {
            case "dhcp-ipam":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"DHCP / IPAM");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,"DHCP / IPAM");
                var redeDhcp=(cadastro.Atual.RedesIpam??[]).SingleOrDefault(x=>x.Id==id)??throw new InvalidDataException("Rede ausente.");
                var consultaDhcp=await Ler<PedidoDhcpIpam>();
                var servidorDhcp=inventario().SingleOrDefault(x=>x.Id==consultaDhcp.Servidor)??throw new InvalidDataException("Servidor não cadastrado.");
                return await consultasEngenharia.ExecutarAsync(id,"dhcp-ipam",t=>IntegracaoIpam.DhcpAsync(redeDhcp,servidorDhcp,consultaDhcp,t),ct);
            case "dns-ipam":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"DNS / IPAM");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,"DNS / IPAM");
                var redeDns=(cadastro.Atual.RedesIpam??[]).SingleOrDefault(x=>x.Id==id)??throw new InvalidDataException("Rede ausente.");
                var consultaDns=await Ler<PedidoDnsIpam>();
                var servidorDns=inventario().SingleOrDefault(x=>x.Id==consultaDns.Servidor)??throw new InvalidDataException("Servidor não cadastrado.");
                return await consultasEngenharia.ExecutarAsync(id,"dns-ipam",t=>IntegracaoIpam.DnsAsync(redeDns,servidorDns,consultaDns,t),ct);
            case "painel-backbone":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"painel de backbone");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"painel de backbone");
                var pedidoPainel=await Ler<PedidoPainelBackbone>();
                return await consultasEngenharia.ExecutarAsync(Guid.Empty,"painel-backbone",async t=>
                {
                    var (mapaBackbone,estadosBackbone)=await EstadosDeTransporteAsync(t);
                    return PainelDeBackbone.Consultar(mapaBackbone,pedidoPainel,estadosBackbone,inventario(),registroBackbone,DateTimeOffset.UtcNow);
                },ct);
            case "preparar-backbone":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,$"netconf:{id}");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"netconf:{id}");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"netconf:{id}");
                SessaoAplicacao.Exigir(PermissaoAplicacao.AlterarConfiguracaoDeRede,$"netconf:{id}");
                var preparacao=await Ler<PedidoPreparacaoBackbone>();
                if(preparacao.Pedido is null)throw new InvalidDataException("Informe plano.");
                var inventarioPreparacao=inventario();
                var alvoPreparacao=inventarioPreparacao.SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled)??throw new InvalidDataException("Roteador ausente.");
                return await consultasEngenharia.ExecutarAsync(id,"preparar-backbone",async t=>
                {
                    var leitura=await registroBackbone.BgpAsync(alvoPreparacao,new PedidoDePrefixoBackbone(preparacao.Pedido.Prefixo),inventarioPreparacao,t);
                    var (mapaPreparacao,estadosPreparacao)=await EstadosDeTransporteAsync(t);
                    var resultado=ContingenciaDePrefixo.Calcular(mapaPreparacao,leitura,preparacao.Pedido,estadosPreparacao,t);
                    var plano=RegistroDePlanosBackbone.Preparar(alvoPreparacao,resultado,preparacao);
                    return new {plano.Id,plano.Endereco,plano.Prefixo,plano.Peer,plano.NextHop,plano.ExpiraUtc};
                },ct);
            case "optica-preventiva":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"contingência óptica preventiva");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"contingência óptica preventiva");
                var pedidoOptico=await Ler<PedidoOpticoPreventivo>();
                return await consultasEngenharia.ExecutarAsync(id,"optica-preventiva",async t=>
                {
                    var mapaOptico=cadastro.Atual;
                    var canal=(mapaOptico.CanaisOpticos??[]).SingleOrDefault(x=>x.Id==pedidoOptico.Canal&&x.Alvo==id)??throw new InvalidDataException("Canal não cadastrado no ativo.");
                    var medidas=Leituras().DistinctBy(x=>x.SensorId).ToDictionary(x=>x.SensorId);
                    var risco=await ContingenciaOpticaPreventiva.AvaliarAsync(mapaOptico,canal,medidas,cadastro.Resolver(mapaOptico,medidas),historico,DateTimeOffset.UtcNow,t);
                    ResultadoContingenciaDePrefixo? plano=null;
                    string motivo="Sem solicitação de cálculo de contingência.";
                    if(pedidoOptico.Roteador is Guid roteador)
                    {
                        if(pedidoOptico.Rede is null||pedidoOptico.Prefixo is null||pedidoOptico.DemandaMbps is not double demanda)
                            throw new InvalidDataException("Informe rede, prefixo e demanda.");
                        var ativosOpticos=inventario();
                        var d=ativosOpticos.SingleOrDefault(x=>x.Id==roteador&&x.SnmpEnabled)??throw new InvalidDataException("Roteador SNMP ausente.");
                        if(risco.Situacao!="Degradação persistente detectada")motivo="Sem degradação persistente confirmada; cálculo preventivo não acionado.";
                        else if(risco.Recursos.Length==0||!mapaOptico.Enlaces.Any(e=>risco.EnlacesMpls.Contains(e.Id)&&e.Engenharia?.Rede==pedidoOptico.Rede))
                            motivo="Sem vínculo administrativo de circuito e cadeia MPLS na rede selecionada.";
                        else
                        {
                            var leitura=await registroBackbone.BgpAsync(d,new PedidoDePrefixoBackbone(pedidoOptico.Prefixo),ativosOpticos,t);
                            var (atual,estadosOpticos)=await EstadosDeTransporteAsync(t);
                            if(!ReferenceEquals(atual,mapaOptico))throw new InvalidDataException("Cadastro alterado durante a consulta; repita a análise.");
                            foreach(var recurso in risco.Recursos)
                                if(estadosOpticos.TryGetValue(recurso,out var estadoRecurso))estadosOpticos[recurso]=estadoRecurso with{Evidencia="Hipótese preventiva de perda do circuito"};
                            plano=ContingenciaDePrefixo.Calcular(atual,leitura,new(pedidoOptico.Rede,pedidoOptico.Prefixo,demanda,null,null),estadosOpticos,t);
                            motivo="Cálculo consultivo de contingência diante de perda hipotética do circuito em risco.";
                        }
                    }
                    return new {risco,plano,motivo};
                },ct);
            case "simulador-backbone":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"simulador BGP/MPLS");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"simulador BGP/MPLS");
                var pedidoSimulador=await Ler<PedidoDeSimulacaoBackbone>();
                var ativosSimulador=inventario();
                var roteadorSimulador=ativosSimulador.SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled)??throw new InvalidDataException("Roteador SNMP ausente.");
                return await consultasEngenharia.ExecutarAsync(id,"simulador-backbone",async t=>
                {
                    var leitura=await registroBackbone.BgpAsync(roteadorSimulador,new PedidoDePrefixoBackbone(pedidoSimulador.Prefixo),ativosSimulador,t);
                    var (mapaSimulador,estadosSimulador)=await EstadosDeTransporteAsync(t);
                    return SimuladorDeBackbone.Calcular(mapaSimulador,leitura,pedidoSimulador,estadosSimulador,t);
                },ct);
            case "contingencia-backbone":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"contingência do backbone");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"contingência do backbone");
                var pedidoPlano=await Ler<PedidoDeContingenciaBackbone>();
                var inventarioPlano=inventario();
                var origemPlano=inventarioPlano.SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled)??throw new InvalidDataException("Roteador SNMP ausente.");
                return await consultasEngenharia.ExecutarAsync(id,"contingencia-backbone",async t=>
                {
                    var leitura=await registroBackbone.BgpAsync(origemPlano,new PedidoDePrefixoBackbone(pedidoPlano.Prefixo),inventarioPlano,t);
                    var (mapaPlano,estadosPlano)=await EstadosDeTransporteAsync(t);
                    return ContingenciaDePrefixo.Calcular(mapaPlano,leitura,pedidoPlano,estadosPlano,t);
                },ct);
            case "backbone-bgp":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"correlação BGP MPLS");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"correlação BGP MPLS");
                var ativosBackbone=inventario();
                var origemBgp=ativosBackbone.SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled)??throw new InvalidDataException("Ativo SNMP ausente.");
                var prefixoBackbone=await Ler<PedidoDePrefixoBackbone>();
                return await consultasEngenharia.ExecutarAsync(id,"backbone-bgp",t=>registroBackbone.BgpAsync(origemBgp,prefixoBackbone,ativosBackbone,t),ct);
            case "backbone-vrf":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"VRFs MPLS");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"VRFs MPLS");
                var peVrf=inventario().SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled)??throw new InvalidDataException("Ativo SNMP ausente.");
                return await consultasEngenharia.ExecutarAsync(id,"backbone-vrf",t=>InventarioDeVrfsMpls.ConsultarAsync(peVrf,t),ct);
            case "backbone-mpls":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"backbone MPLS");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"backbone MPLS");
                var lsr=inventario().SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled)??throw new InvalidDataException("Ativo SNMP ausente.");
                return await consultasEngenharia.ExecutarAsync(id,"backbone-mpls",t=>registroBackbone.MplsAsync(lsr,t),ct);
            case "vlan-stp":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"VLAN / STP");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"VLAN / STP");
                var dispositivoVlan=inventario().SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled)??throw new InvalidDataException("Ativo SNMP ausente.");
                var pedidoVlan=await Ler<PedidoDeVlan>();
                return await consultasEngenharia.ExecutarAsync(id,"vlan-stp",t=>EngenhariaDeVlan.ConsultarAsync(dispositivoVlan,pedidoVlan,t),ct);
            case "previsao-engenharia":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"engenharia preditiva");
                var pedidoPreditivo=await Ler<PedidoPreditivo>();
                return await consultasEngenharia.ExecutarAsync(Guid.Empty,"previsao-engenharia",t=>EngenhariaPreditiva.ConsultarAsync(pedidoPreditivo,cadastro.Atual,historico,t),ct);
            case "dcim":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"DCIM");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"DCIM");
                return PainelDeRacks.Consultar(cadastro,inventario(),Leituras(),DateTimeOffset.UtcNow);
            case "rack":
                SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento,"DCIM");
                await cadastro.SalvarRackAsync(await Ler<RackNoc>(),ct);
                break;
            case "montagem-rack":
                SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento,"DCIM");
                await cadastro.MontarEquipamentoAsync(id,await Ler<PedidoDeMontagem>(),ct);
                break;
            case "remover-rack":
                SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento,"DCIM");
                await cadastro.ExcluirRackAsync(id,(await Ler<RevisaoRack>()).Revisao,ct);
                break;
            case "poe":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"PoE");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"PoE");
                var equipamentoPoe=inventario().SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled)??throw new InvalidDataException("Ativo SNMP ausente.");
                return await consultasEngenharia.ExecutarAsync(id,"poe",t=>PainelDePoe.ConsultarAsync(equipamentoPoe,t),ct);
            case "redundancia":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"auditoria de redundância");
                var pedidoRedundancia=await Ler<PedidoRedundancia>();
                return await consultasEngenharia.ExecutarAsync(Guid.Empty,"redundancia",async t=>
                {
                    var (mapaRedundancia,estadosRedundancia)=await EstadosDeTransporteAsync(t);
                    return AuditoriaDeRedundancia.Calcular(mapaRedundancia,pedidoRedundancia,estadosRedundancia,t);
                },ct);
            case "topologia-integrada":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"topologia integrada");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"topologia integrada");
                return TopologiaIntegrada.Consultar(cadastro.Atual,inventario(),amostras,id,DateTime.Now);
            case "ipam":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,"IPAM");
                return InventarioIpam.Consultar(cadastro.Atual,inventario());
            case "rede-ipam":
                SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento,"IPAM");
                await cadastro.SalvarRedeIpamAsync(await Ler<RedeIpam>(),ct);
                break;
            case "reserva-ipam":
                SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento,"IPAM");
                var reservaIpam=await Ler<PedidoReservaIpam>();
                await cadastro.ReservarIpamAsync(id,reservaIpam.Revisao,reservaIpam.Reserva,reservaIpam.Excluir,ct);
                break;
            case "remover-rede-ipam":
                SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento,"IPAM");
                await cadastro.ExcluirRedeIpamAsync(id,(await Ler<RevisaoIpam>()).Revisao,ct);
                break;
            case "descobrir-ipam":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"IPAM");
                var redeIpam=(cadastro.Atual.RedesIpam??[]).SingleOrDefault(x=>x.Id==id)??throw new InvalidDataException("Rede ausente.");
                return await DescobertaDeRede.ConsultarAsync(new PedidoDeDescoberta(redeIpam.Cidr,(await Ler<DescobertaIpam>()).Porta),ct);
            case "optica":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"painel óptico");
                if (!inventario().Any(x=>x.Id==id)) throw new InvalidDataException("Ativo ausente.");
                return PainelOptico.Consultar(cadastro,id,Leituras(),DateTimeOffset.UtcNow);
            case "canal-optico":
                SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento,"cadastro óptico");
                await cadastro.SalvarCanalOpticoAsync(await Ler<CanalOpticoNoc>(),ct);
                break;
            case "remover-canal-optico":
                SessaoAplicacao.Exigir(PermissaoAplicacao.CadastrarEquipamento,"cadastro óptico");
                await cadastro.ExcluirCanalOpticoAsync(id,ct);
                break;
            case "camada-dois":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"engenharia L2");
                var equipamentoL2=inventario().SingleOrDefault(x=>x.Id==id&&x.SnmpEnabled) ?? throw new InvalidDataException("Ativo SNMP ausente.");
                var estadoL2=amostras.GetValueOrDefault(id);
                if (estadoL2 is not { Reachable:true } || DateTime.Now-estadoL2.At>TimeSpan.FromSeconds(Math.Max(90,equipamentoL2.PollSeconds*3))) estadoL2=null;
                return await consultasEngenharia.ExecutarAsync(id,"camada-dois",t=>camadaDois.ConsultarAsync(equipamentoL2,estadoL2,t),ct);
            case "chassi":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario, "inventário físico");
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, "inventário físico");
                var equipamentoChassi = inventario().SingleOrDefault(x => x.Id == id && x.SnmpEnabled)
                    ?? throw new InvalidDataException("Escolha equipamento SNMP cadastrado.");
                var estadoChassi = amostras.GetValueOrDefault(id);
                if (estadoChassi is not { Reachable: true } || DateTime.Now - estadoChassi.At > TimeSpan.FromSeconds(Math.Max(90, equipamentoChassi.PollSeconds * 3)))
                    estadoChassi = null;
                return await consultasEngenharia.ExecutarAsync(id,"chassi", t => InventarioDeChassi.ConsultarAsync(equipamentoChassi, estadoChassi, t), ct);
            case "tabelas":
                var d = inventario().SingleOrDefault(x => x.Id == id) ?? throw new InvalidDataException("Ativo ausente.");
                return await tabelas.ConsultarAsync(d, ct);
            case "descobrir-rede":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"descoberta de rede");
                if(SessaoAplicacao.UsuarioAtual.Cargo is not (CargoUsuario.AdministradorDeRedes or CargoUsuario.Noc))
                    throw new UnauthorizedAccessException();
                return await DescobertaDeRede.ConsultarAsync(await Ler<PedidoDeDescoberta>(),ct);
            case "validar-plano":
                var tamanho = req.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if (tamanho is { IsReadOnly:false }) tamanho.MaxRequestBodySize = 1048576;
                var plano = await req.ReadFromJsonAsync<Netgatewaysaver.Sonda.PlanoDeColeta>(Netgatewaysaver.Sonda.PlanoDeColeta.Json,ct)
                    ?? throw new InvalidDataException("Plano vazio.");
                return new { total = plano.Expandir(false).Sensores.Length };
            case "incidente":
                var mudanca=await Ler<MudancaDeIncidente>();
                if (string.IsNullOrWhiteSpace(mudanca.Observacao) || mudanca.Observacao.Length>2048 ||
                    (await eventos.Incidentes.ObterPorIdAsync(id,ct)) is not {DadosSimulados:false})
                    throw new InvalidDataException("Confira o incidente e informe uma observação.");
                try
                {
                    await new ServicoDeIncidentes(eventos.Incidentes).AlterarEstadoAsync(id,mudanca.Estado,
                        usuario.NomeDeUsuario,mudanca.Observacao,mudanca.Versao,ct);
                }
                catch (InvalidOperationException) { throw new InvalidDataException("Transição indisponível. Atualize os incidentes."); }
                break;
            case "ordem":
                var acao=await Ler<AcaoDeCampo>();
                if (acao.Enlace!=null && !cadastro.Atual.Enlaces.Any(x=>x.Id==acao.Enlace))
                    throw new InvalidDataException("Enlace ausente.");
                try
                {
                    switch (acao.Acao)
                    {
                        case "abrir": return ordens.Abrir(acao.Texto,acao.Resultado,TipoDeAtividadeDeCampo.Inspecao,Operador,enlaceId:acao.Enlace?.ToString());
                        case "assumir": return ordens.Atribuir(id,usuario.Id,usuario.NomeDeUsuario,Operador);
                        case "estado": return ordens.AlterarEstado(id,(EstadoDaOrdemDeServico)acao.Estado,acao.Texto,Operador);
                        case "execucao": return ordens.RegistrarExecucao(id,acao.Texto,acao.Resultado,Operador);
                        case "medicao" when acao.Valor.HasValue:
                            return ordens.RegistrarMedicao(id,acao.Texto,acao.Valor.Value,acao.Unidade,acao.Instrumento,acao.Ponto,Operador);
                        default: throw new InvalidDataException("Ação de campo inválida.");
                    }
                }
                catch (ArgumentException) { throw new InvalidDataException("Confira os campos e os tamanhos mínimos."); }
                catch (InvalidOperationException ex) { throw new InvalidDataException(ex.Message); }
            case "painel": await cadastro.PainelAsync(await Ler<PainelDeSensores>(),id,ct); break;
            case "remover-painel": await cadastro.PainelAsync(null,id,ct); break;
            case "mib-indices":
                return await IndicesDeMib.ConsultarAsync(await Ler<PedidoIndices>(),inventario(),ct);
            case "biblioteca":
                var teto=req.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if (teto is {IsReadOnly:false}) teto.MaxRequestBodySize=131072;
                await cadastro.ImportarSnmpAsync(await Ler<ImportacaoSnmp>(),ct);
                break;
            case "relatorio-pdf":
            {
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"PDF de monitoramento");
                var pedido=await Ler<PedidoPdfRelatorio>();
                RelatorioPdfConfiguravel.Validar(pedido.Layout);
                if((pedido.Pop==null)==(pedido.Noc==null))throw new InvalidDataException("Selecione somente uma origem.");
                RelatorioConfiguravel relatorio;
                if(pedido.Pop!=null)
                {
                    if(dados.Sondas==null)throw new InvalidDataException("Relatório de POP requer PostgreSQL.");
                    relatorio=await RelatoriosConfiguraveis.GerarPopAsync(pedido.Pop,dados.Sondas,ct);
                }
                else relatorio=await RelatoriosConfiguraveis.GerarAsync(pedido.Noc!,cadastro.Atual,historico,ct);
                return RelatorioPdfConfiguravel.Gerar(relatorio,pedido.Layout);
            }
            case "relatorio-pop":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"relatórios de POP");
                if(dados.Sondas==null)throw new InvalidDataException("Relatório de POP requer PostgreSQL.");
                return await RelatoriosConfiguraveis.GerarPopAsync(await Ler<PedidoDeRelatorioPop>(),dados.Sondas,ct);
            case "relatorio-configuravel":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,"relatórios");
                return await RelatoriosConfiguraveis.GerarAsync(await Ler<PedidoDeRelatorio>(),cadastro.Atual,historico,ct);
            case "perfil-fabricante":
                var alvoPerfil=inventario().SingleOrDefault(x=>x.Id==id && x.SnmpEnabled)??throw new InvalidDataException("Ativo SNMP indisponível.");
                return await PerfisDeFabricante.ConsultarAsync(alvoPerfil,ct,cadastro.Atual.ModelosSnmp);
            case "modelo-snmp":
                var tamanhoModelo=req.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if(tamanhoModelo is {IsReadOnly:false})tamanhoModelo.MaxRequestBodySize=131072;
                var modeloSnmp=await req.ReadFromJsonAsync<ModeloSnmp>(Netgatewaysaver.Sonda.PlanoDeColeta.Json,ct)
                    ??throw new InvalidDataException("Modelo vazio.");
                await cadastro.SalvarModeloSnmpAsync(modeloSnmp,ct);break;
            case "remover-modelo-snmp":
                await cadastro.ExcluirModeloSnmpAsync(id,ct);break;
            case "descoberta":
                return new {total=await cadastro.DescobrirAsync(await Ler<LoteDeDescoberta>(),amostras,ct)};
            case "grupo": await cadastro.GrupoAsync(await Ler<GrupoDeMonitoramento>(),ct); break;
            case "modelo": await cadastro.ModeloAsync(await Ler<AplicacaoDeModelo>(),ct); break;
            case "contratos":
                var limite=req.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if (limite is {IsReadOnly:false}) limite.MaxRequestBodySize=2097152;
                await cadastro.ContratosAsync(await Ler<ContratoDeCliente[]>(),ct);
                break;
            case "politica":
                if (dados.Sondas==null) throw new InvalidDataException("Ative o PostgreSQL.");
                await dados.Sondas.SalvarPoliticaAsync(await Ler<PoliticaDePop>(),ct);
                break;
            case "engenharia": await cadastro.EngenhariaAsync(id,await Ler<EngenhariaDeEnlace>(),ct); break;
            case "desvincular": await cadastro.EngenhariaAsync(id,null,ct); break;
            case "ponto": await cadastro.SalvarAsync(await Ler<Ponto>(), ct); break;
            case "enlace": await cadastro.SalvarAsync(await Ler<Enlace>(), ct); break;
            case "limites": await cadastro.AjustarAsync(await Ler<Sonda>(), ct); break;
            case "sensor": await cadastro.SalvarAsync(await Ler<Sonda>(), ct); break;
            case "excluir":
                var sensor = cadastro.Atual.Sondas.FirstOrDefault(s => s.Id == id);
                await cadastro.ExcluirAsync(id, ct);
                if (sensor != null) sensores.Remover(id, sensor.Alvo);
                break;
            default: throw new InvalidDataException("Operação inválida.");
        }
        return new { ok = true };
    }
    private async Task ResponderAsync(HttpContext c)
    {
        var req = c.Request;
        var res = c.Response;
        res.Headers.CacheControl = "no-store";
        res.Headers.XContentTypeOptions = "nosniff";
        res.Headers["X-Frame-Options"] = "DENY";
        res.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        res.Headers["Referrer-Policy"] = "strict-origin";
        res.Headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https://tile.openstreetmap.org; connect-src 'self'";
        if (req.Host.Value != "127.0.0.1:" + c.Connection.LocalPort || fim.IsCancellationRequested) { res.StatusCode = 403; return; }
        string path = req.Path.Value ?? "";
        if (req.Method == "GET" && path is "/" or "/app.js" or "/fluxos.js" or "/operacao.js" or "/plano.js" or "/gestao.js" or "/biblioteca.js" or "/paineis.js" or "/linkvia-layout.js" or "/engenharia.js" or "/estilo.css" or "/leaflet.js" or "/leaflet.css" or "/Leaflet-LICENSE.txt")
        {
            path = path == "/" ? "/index.html" : path;
            using var recurso = typeof(CentralNoc).Assembly.GetManifestResourceStream("Web" + path);
            if (recurso == null) { res.StatusCode = 404; return; }
            res.ContentType = (Path.GetExtension(path) switch { ".css" => "text/css", ".js" => "text/javascript", ".html" => "text/html", _ => "text/plain" }) + "; charset=utf-8";
            await recurso.CopyToAsync(res.Body, c.RequestAborted);
            return;
        }
        bool entrar = path == "/api/entrar";
        if (!path.StartsWith("/api/", StringComparison.Ordinal) || req.Method is not ("GET" or "POST")
            || entrar && req.Method != "POST" || req.Method == "POST" && (req.Headers.Origin.ToString() != origem || !req.HasJsonContentType())
            || req.Headers.Authorization.Count != 1)
        { res.StatusCode = 403; return; }
        if (!await acesso.WaitAsync(0)) { res.StatusCode = 429; return; }
        try
        {
            Validar();
            using var ligado = CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted, fim.Token);
            ligado.CancelAfter(TimeSpan.FromMinutes(2));
            var ct = ligado.Token;
            string? sessao = Autorizar(req.Headers.Authorization.ToString(), entrar);
            if (sessao == null) { res.StatusCode = 403; return; }
            if (entrar) { await res.WriteAsJsonAsync(new { token = sessao }, ct); return; }
            if (path.StartsWith("/api/v1/", StringComparison.Ordinal))
            {
                await ConsultasNocV1.ResponderAsync(c, dados, fluxos, this, ct);
                return;
            }
            if (!Guid.TryParse(req.Query["id"], out var id) && (req.Query.ContainsKey("id") || path is "/api/excluir" or "/api/tabelas" or "/api/interfaces" or "/api/historico"))
                throw new InvalidDataException("Identificador inválido.");
            object resultado = req.Method == "GET" ? await ConsultarAsync(path[5..], id, ct) : await EditarAsync(req, path[5..], id, ct);
            if(resultado is byte[] pdf && path=="/api/relatorio-pdf")
            {
                res.ContentType="application/pdf";
                res.Headers.ContentDisposition="attachment; filename=relatorio-monitoramento.pdf";
                await res.Body.WriteAsync(pdf,ct);return;
            }
            await res.WriteAsJsonAsync(resultado, ct);
        }
        catch (Exception e) when (!res.HasStarted)
        {
            res.StatusCode = e switch
            {
                ConflitoDeCadastroException => 409,
                UnauthorizedAccessException => 403,
                InvalidDataException or JsonException or BadHttpRequestException => 400,
                OperationCanceledException => 408,
                _ => 503
            };
            if (!c.RequestAborted.IsCancellationRequested) await res.WriteAsJsonAsync(new
            {
                erro = e switch
                {
                    ConflitoDeCadastroException => "Cadastro alterado. Atualize a consulta.",
                    InvalidDataException => "Dados inválidos ou incompatíveis com o cadastro.",
                    OperationCanceledException => "Tempo de consulta esgotado.",
                    ExcecaoSnmp => "SNMP sem dados. Confira acesso e MIBs.",
                    _ => "Operação indisponível. Confira a sessão e as configurações."
                }
            });
        }
        finally { acesso.Release(); }
    }
    public async ValueTask DisposeAsync()
    {
        if (encerrada) return;
        encerrada = true;
        lock (travaEntrada) { token = null; bilhete = null; }
        monitor.Polled -= Atualizar;
        fim.Cancel();
        try
        {
            try { await app.StopAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            await Task.WhenAll(processos).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        finally
        {
            await app.DisposeAsync().ConfigureAwait(false);
            eventos.Dispose();
            coletor.Dispose();
            exclusiva.Dispose();
            acesso.Dispose();
            fim.Dispose();
        }
    }
}
