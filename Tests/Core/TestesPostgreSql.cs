using System.Net;
using System.Net.Sockets;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Security;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Eventos;
using Npgsql;

internal static class TestesPostgreSql
{
    private static void Exigir(bool sucesso, string teste)
    {
        if (!sucesso) throw new InvalidOperationException(teste);
        Console.WriteLine("[OK] " + teste);
    }

    private static async Task RejeitarAsync<T>(Func<Task> acao, string teste) where T : Exception
    {
        try { await acao(); }
        catch (T) { Exigir(true, teste); return; }
        throw new InvalidOperationException(teste);
    }

    public static async Task ExecutarAsync()
    {
        string conexao = Environment.GetEnvironmentVariable("NGS_TEST_POSTGRES")
            ?? throw new InvalidOperationException("Configure um banco ngs_test_ exclusivo e vazio.");
        var cfg = new NpgsqlConnectionStringBuilder(conexao);
        if (cfg.Host != "127.0.0.1" || cfg.Database?.StartsWith("ngs_test_", StringComparison.Ordinal) != true ||
            cfg.Username != "ngs_app") throw new InvalidOperationException("Use um banco de teste local com ngs_app.");
        await using var fonte = NpgsqlDataSource.Create(conexao);
        await using var teste = fonte.CreateCommand("""
            SELECT current_database() LIKE 'ngs_test_%' AND current_user = 'ngs_app'
                AND NOT has_schema_privilege('ngs','CREATE')
                AND NOT has_table_privilege('ngs.cadastro_noc','DELETE')
                AND NOT EXISTS (SELECT FROM ngs.cadastro_noc)
                AND NOT EXISTS (SELECT FROM ngs.incidentes_aplicacao)
                AND NOT EXISTS (SELECT FROM ngs.leituras_sensores)
                AND NOT EXISTS (SELECT FROM ngs.fluxos_minuto)
            """);
        Exigir(await teste.ExecuteScalarAsync() is true, "Banco de testes vazio e conta restrita");
        Environment.SetEnvironmentVariable("NGS_SMTP_HOST", null);
        Environment.SetEnvironmentVariable("NGS_FLOW_BIND", null);
        ProtecaoSegredosAplicacao.Configurar(new CofreTemporario());
        var pasta = Directory.CreateTempSubdirectory("ngs-integracao-").FullName;
        try
        {
            using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            await CadastroAsync(pasta, conexao, fonte, prazo.Token);
        }
        finally
        {
            SessaoAplicacao.Encerrar();
            Directory.Delete(pasta, true);
        }
    }

    private static async Task CadastroAsync(string pasta, string conexao, NpgsqlDataSource fonte, CancellationToken ct)
    {
        string arquivo = Path.Combine(pasta, "inventory.json");
        string noc = Path.Combine(pasta, "noc.json");
        Task<DadosNoc> Abrir(string modo) => DadosNoc.AbrirAsync(pasta, arquivo, conexao, modo, ct);
        var d = new DispositivoInventariado
        {
            Name = "Teste de integração", Address = "127.0.0.1", Type = "OLT", SnmpVersion = 3,
            Community = Guid.NewGuid().ToString("N"), SnmpV3UserName = "usuario-privado",
            SnmpV3AuthenticationPassword = Guid.NewGuid().ToString("N"), SnmpV3PrivacyPassword = Guid.NewGuid().ToString("N")
        };
        string origem = ArmazenamentoDoInventario.SerializarProtegido([d]);
        await File.WriteAllTextAsync(arquivo, origem, ct);
        var mapa = new CadastroNoc(pasta, () => [d]);
        await mapa.SalvarAsync(new Ponto(Guid.Empty, "CTO teste", "CTO", "A", -20, -40, 8, 1), ct);
        var cto = mapa.Atual.Pontos.Single();
        await mapa.SalvarAsync(new Enlace(Guid.Empty, d.Id, "1", cto.Id, "2", "GPON", "C1"), ct);
        await mapa.SalvarAsync(new Sonda(Guid.Empty, d.Id, "optical.rx", "Canal", 60, null, "1.3.6.1.4.1.999.1.0",
            1, null, null, null, null, null, cto.Id), ct);
        var sensor = mapa.Atual.Sondas.Single();
        var original = await File.ReadAllTextAsync(noc, ct);
        await RejeitarAsync<InvalidDataException>(() => Abrir("postgresql"), "Arquivos locais exigem opção de importação");
        await File.WriteAllTextAsync(arquivo, "[]", ct);
        await RejeitarAsync<InvalidDataException>(() => Abrir("importar"), "Referência órfã rejeitada sem gravar");
        await File.WriteAllTextAsync(arquivo, origem, ct);
        await using var dados = await Abrir("importar");
        await RejeitarAsync<InvalidDataException>(() => Abrir("importar"), "Reimportação não sobrescreve cadastro");
        var repo = new RepositorioPostgreSqlDeCadastro(fonte);
        var registro = await repo.LerAsync(ct) ?? throw new InvalidOperationException();
        Exigir(registro.Versao == 1 && new[] { d.Community, d.SnmpV3AuthenticationPassword, d.SnmpV3PrivacyPassword }
            .All(s => !registro.InventarioProtegido.Contains(s, StringComparison.Ordinal)), "Segredos SNMP protegidos no banco");
        await using var antiga = await Abrir("postgresql");
        Exigir(antiga.Equipamentos.Single().SnmpV3AuthenticationPassword == d.SnmpV3AuthenticationPassword &&
            antiga.Cadastro.Atual.Enlaces.Single().B == cto.Id && antiga.Cadastro.Atual.Sondas.Single() == sensor,
            "Reabertura preserva IDs, conexão, sensor e acesso via cofre");
        await RejeitarAsync<InvalidDataException>(() => dados.SalvarInventarioAsync(dados.Equipamentos, [], ct),
            "Equipamento com dependências não pode ser removido");
        await dados.SalvarInventarioAsync(dados.Equipamentos, [d.ComNumeroDeSerie("S-1")], ct);
        await RejeitarAsync<ConflitoDeCadastroException>(() => antiga.Cadastro.SalvarAsync(cto with { Nome = "Obsoleto" }, ct),
            "Conflito entre inventário e mapa detectado");
        Exigir(antiga.Cadastro.Atual.Pontos.Single() == cto, "Falha de gravação não altera estado visível");
        await Task.WhenAll(dados.Cadastro.AjustarAsync(sensor with { Minimo = -25 }, ct),
            dados.Cadastro.SalvarAsync(cto with { Ocupadas = 2 }, ct));
        await using var reaberto = await Abrir("postgresql");
        Exigir(reaberto.Versao == 4 && reaberto.Equipamentos.Single().SerialNumber == "S-1"
            && reaberto.Cadastro.Atual.Pontos.Single().Ocupadas == 2 && reaberto.Cadastro.Atual.Sondas.Single().Minimo == -25,
            "Edições simultâneas da mesma sessão persistem");
        Exigir(await File.ReadAllTextAsync(arquivo, ct) == origem && await File.ReadAllTextAsync(noc, ct) == original,
            "Arquivos de origem inalterados");
        await OperacaoAsync(reaberto, sensor, ct);
        await reaberto.Cadastro.ExcluirAsync(sensor.Id, ct);
        await HttpAsync(reaberto, pasta, d, ct);
        await using var final = await Abrir("postgresql");
        await VerificarFluxosAsync(final.Fluxos, ct);
        Exigir(final.Cadastro.Atual.Pontos.Single().Ocupadas == 3 && final.Cadastro.Atual.Sondas.Single().Tipo == "tcp.port",
            "Reabertura após edição no NOC mantém ponto e sensor");
    }

    private static async Task OperacaoAsync(DadosNoc dados, Sonda sensor, CancellationToken ct)
    {
        var agora = DateTimeOffset.UtcNow;
        var amostra = new AmostraDeSensor(sensor.Id, sensor.Alvo.ToString(), sensor.Tipo, -21,
            UnidadeDeMedida.DecibeisMiliwatt, agora.AddSeconds(-3), "teste");
        foreach (var a in new[] { amostra, amostra, amostra with { ColetadoEmUtc = agora.AddSeconds(-2), Valor = -20 },
            amostra with { ColetadoEmUtc = agora.AddSeconds(-1), Valor = -19 } })
            await dados.Historico.RegistrarAsync(a, ct);
        await RejeitarAsync<ArgumentException>(() => dados.Historico.RegistrarAsync(amostra with { DadosSimulados = true }, ct),
            "Histórico rejeita simulação");
        var todas = await dados.Historico.ConsultarAsync(sensor.Id, agora.AddMinutes(-1), agora, 30, ct);
        var ultimas = await dados.Historico.ConsultarAsync(sensor.Id, agora.AddMinutes(-1), agora, 2, ct);
        Exigir(todas.Count == 3 && ultimas.Select(i => i.Valor).SequenceEqual([-20d, -19d]), "Histórico deduplica e ordena as últimas amostras");
        var motor = new ServicoDeIncidentes(dados.Incidentes);
        var evento = new EventoSyslog(Guid.NewGuid(), agora, null, "127.0.0.1", null, "teste", null, "id",
            1, SeveridadeSyslog.Aviso, "teste", new Dictionary<string, string>(), "sensor");
        var itens = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => motor.RegistrarEventoAsync(evento, EstadoDeSensor.Aviso, cancellationToken: ct)));
        var incidente = await dados.Incidentes.ObterPorEventoAsync(evento.Id, ct);
        Exigir(incidente?.QuantidadeDeEventos == 1 && itens.All(i => i.Id == incidente.Id), "Mesmo evento concorrente gera só um incidente");
    }

    private static async Task VerificarFluxosAsync(IHistoricoDeFluxos repositorio, CancellationToken ct)
    {
        var corte = MinutoDeFluxos.Inicio(DateTimeOffset.UtcNow).AddMinutes(-5);
        var dados = await repositorio.LerAsync(corte, Guid.Empty, ct);
        Exigir(dados.Count == 1 && dados[0].Bytes == 99 && dados[0].Tcp == 99 && dados[0].Registros == 1,
            "Encerramento grava o último minuto e a reabertura recupera o total UDP");
        var sessao = Guid.NewGuid();
        var item = dados[0] with { Bytes = ulong.MaxValue, Tcp = 0, Udp = ulong.MaxValue, Amostrados = 1 };
        var atualizado = item.Somar(item);
        await repositorio.GravarAsync(sessao, [item, item with { Minuto = corte.AddDays(-1) }], ct);
        await repositorio.GravarAsync(sessao, [atualizado], ct);
        await repositorio.GravarAsync(sessao, [atualizado], ct);
        await repositorio.GravarAsync(sessao, [item], ct);
        Exigir((await repositorio.LerAsync(corte, Guid.Empty, ct)).Single() == dados[0].Somar(atualizado)
            && (await repositorio.LerAsync(corte, sessao, ct)).Single() == dados[0],
            "Fluxos no PostgreSQL preservam 64 bits, somam sessões e ignoram lotes antigos e repetidos");
        await repositorio.ExpurgarAsync(corte, ct);
        Exigir((await repositorio.LerAsync(corte.AddDays(-2), Guid.Empty, ct)).Count == 1, "Expurgo de fluxos conserva o período atual");
    }

    private static async Task TestarUdpAsync(HttpClient http, IPEndPoint destino, CancellationToken ct)
    {
        const string rota = "/api/v1/fluxos";
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(5));
        while (!(await http.GetFromJsonAsync<JsonElement>(rota, prazo.Token)).GetProperty("ativo").GetBoolean())
            await Task.Delay(25, prazo.Token);
        using var remetente = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        await remetente.SendAsync(new byte[4], destino, prazo.Token);
        await remetente.SendAsync(TestesFluxos.NetFlow5(), destino, prazo.Token);
        JsonElement resumo;
        do
        {
            await Task.Delay(25, prazo.Token);
            resumo = await http.GetFromJsonAsync<JsonElement>(rota + "?exportador=127.0.0.1", prazo.Token);
        } while (resumo.GetProperty("registros").GetInt32() != 1 || resumo.GetProperty("invalidos").GetInt64() != 1);
        Exigir(resumo.GetProperty("top")[0].GetProperty("bytes").GetDecimal() == 99 &&
            (await http.GetFromJsonAsync<JsonElement>(rota + "?exportador=192.0.2.1", ct)).GetProperty("registros").GetInt32() == 0,
            "UDP local recebe NetFlow, rejeita pacote inválido e filtra exportador");
        foreach (int minutos in new[] { 60, 360, 1440 })
        {
            string corpo = await http.GetStringAsync(rota + "/historico?minutos=" + minutos, ct);
            var janela = JsonSerializer.Deserialize<JsonElement>(corpo);
            Exigir(janela.GetProperty("minutos").GetInt32() == minutos && janela.GetProperty("bytes").GetDecimal() == 99
                && janela.GetProperty("comDados").GetInt32() == 1 && !corpo.Contains("127.0.0.1") && !corpo.Contains("10.0.0.0"),
                $"API de fluxos com {minutos} minutos sem endereços de conversa");
        }
        foreach (var consulta in new[] { "/historico?minutos=61", "/historico?minutos=60&minutos=360", "?exportador=invalido" })
        {
            using var resposta = await http.GetAsync(rota + consulta, ct);
            Exigir(resposta.StatusCode == HttpStatusCode.BadRequest, "API de fluxos rejeita " + consulta);
        }
    }

    private static async Task HttpAsync(DadosNoc dados, string pasta, DispositivoInventariado d, CancellationToken ct)
    {
        var autenticador = new AutenticadorLocal(pasta);
        string senha = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        autenticador.CriarAdministradorInicial("teste-local", senha);
        var usuario = autenticador.Autenticar("teste-local", senha);
        SessaoAplicacao.Iniciar(autenticador, new ControleDeAcesso(new GerenciadorDeAprovacoes(autenticador, pasta), autenticador), usuario);
        IPEndPoint destino;
        using (var reserva = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))) destino = (IPEndPoint)reserva.Client.LocalEndPoint!;
        Environment.SetEnvironmentVariable("NGS_FLOW_BIND", destino.ToString());
        Environment.SetEnvironmentVariable("NGS_FLOW_SOURCES", IPAddress.Loopback.ToString());
        await using var central = await CentralNoc.IniciarAsync(dados, new MonitorSnmp());
        var url = new Uri(central.Endereco);
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(url, "/")
        };
        const string rota = "/api/v1/equipamentos";
        using var semToken = await http.GetAsync(rota, ct);
        Exigir(semToken.StatusCode == HttpStatusCode.Forbidden, "API recusa consulta sem sessão");
        using var semAcesso = await http.GetAsync("/api/v1/fluxos/historico", ct);
        Exigir(semAcesso.StatusCode == HttpStatusCode.Forbidden, "Histórico de fluxos exige sessão ativa");
        http.DefaultRequestHeaders.Add("Origin", url.GetLeftPart(UriPartial.Authority));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", url.Fragment[1..]);
        using var entrada = await http.PostAsJsonAsync("/api/entrar", new { }, ct);
        entrada.EnsureSuccessStatusCode();
        var credencial = await entrada.Content.ReadFromJsonAsync<JsonElement>(ct);
        using var replay = await http.PostAsJsonAsync("/api/entrar", new { }, ct);
        Exigir(replay.StatusCode == HttpStatusCode.Forbidden, "Bilhete de abertura de uso único");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", credencial.GetProperty("token").GetString());
        Exigir(credencial.GetProperty("token").GetString() != url.Fragment[1..], "Bilhete e token de sessão distintos");
        var segundo = new Uri(central.Endereco);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", segundo.Fragment[1..]);
        using var novaEntrada = await http.PostAsJsonAsync("/api/entrar", new { }, ct);
        novaEntrada.EnsureSuccessStatusCode();
        var novaSessao = await novaEntrada.Content.ReadFromJsonAsync<JsonElement>(ct);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", credencial.GetProperty("token").GetString());
        using var revogada = await http.GetAsync(rota, ct);
        Exigir(revogada.StatusCode == HttpStatusCode.Forbidden, "Nova entrada revoga sessão anterior");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", novaSessao.GetProperty("token").GetString());
        await TestarUdpAsync(http, destino, ct);
        await using (var banco = new NpgsqlConnection(Environment.GetEnvironmentVariable("NGS_TEST_POSTGRES")))
        {
            await banco.OpenAsync(ct);
            Exigir(await RepositorioDeSondas.AssumirAsync(banco,"local",ct), "Sonda local assume a liderança");
            await using var reserva = new NpgsqlConnection(Environment.GetEnvironmentVariable("NGS_TEST_POSTGRES"));
            await reserva.OpenAsync(ct);
            Exigir(!await RepositorioDeSondas.AssumirAsync(reserva,"local",ct), "Sonda reserva aguarda");
            LeituraDePop[] lote = [new("tx","interface.tx",60,"Mbps","OK")];
            await RejeitarAsync<PostgresException>(() => RepositorioDeSondas.PublicarAsync(banco,"externo","no",60,lote,ct), "RLS impede gravação em outro POP");
            await RepositorioDeSondas.PublicarAsync(banco,"local","no",60,lote,ct);
        }
        var pops = await http.GetFromJsonAsync<JsonElement>("/api/v1/sondas",ct);
        Exigir(pops.GetProperty("itens")[0].GetProperty("atual").GetBoolean(), "API · ciclo atual do POP");
        var sla = await http.GetFromJsonAsync<JsonElement>("/api/v1/sondas/sla?pop=local&horas=1",ct);
        Exigir(sla.GetProperty("itens")[0].GetProperty("disponibilidade").GetDouble() == 100, "API · SLA calculado");
        var enlace = dados.Cadastro.Atual.Enlaces.Single();
        using var cadastro = await http.PostAsJsonAsync("/api/engenharia?id="+enlace.Id,
            new EngenhariaDeEnlace("ISP",1,100,5,Pop:"local",Medicao:"tx"),ct);
        cadastro.EnsureSuccessStatusCode();
        var pedido = $"/api/v1/impacto?rede=ISP&origem={enlace.A}&destino={enlace.B}&demanda=30";
        var caminho = await http.GetFromJsonAsync<JsonElement>(pedido,ct);
        Exigir(caminho.GetProperty("recomendado").GetProperty("livreMbps").GetDouble() == 35, "API · usa capacidade medida no POP");
        var corte = await http.GetFromJsonAsync<JsonElement>(pedido+"&falha="+enlace.Id,ct);
        Exigir(corte.GetProperty("impactados")[0].GetGuid() == enlace.B, "API · corte simulado e impacto");

        string json = await http.GetStringAsync(rota + "?limite=1", ct);
        Exigir(JsonSerializer.Deserialize<JsonElement>(json).GetProperty("itens")[0].GetProperty("id").GetGuid() == d.Id
            && new[] { d.Community, d.SnmpV3AuthenticationPassword, d.SnmpV3PrivacyPassword, d.SnmpV3UserName, "Protected" }
                .All(segredo => !json.Contains(segredo, StringComparison.Ordinal)), "API fornece inventário sem credenciais");
        using var invalido = await http.GetAsync(rota + "?limite=501", ct);
        using var escrita = await http.PostAsJsonAsync(rota, new { }, ct);
        Exigir(invalido.StatusCode == HttpStatusCode.BadRequest && escrita.StatusCode == HttpStatusCode.MethodNotAllowed,
            "API v1 restringe o tamanho da consulta e recusa escrita");
        foreach (string recurso in new[] { "topologia/pontos", "topologia/conexoes", "incidentes", "sensores" })
        {
            var pagina = await http.GetFromJsonAsync<JsonElement>("/api/v1/" + recurso, ct);
            Exigir(pagina.GetProperty("itens").GetArrayLength() == (recurso == "sensores" ? 0 : 1), "API v1 " + recurso);
        }
        using var receptor = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        receptor.Start();
        var sonda = new Sonda(Guid.Empty, d.Id, "tcp.port", "TCP local", 60,
            ((IPEndPoint)receptor.LocalEndpoint).Port, "", 1, null, null, null, null, null);
        using var novoSensor = await http.PostAsJsonAsync("/api/sensor", sonda, ct);
        novoSensor.EnsureSuccessStatusCode();
        var sensor = dados.Cadastro.Atual.Sondas.Single();
        using var chamada = await receptor.AcceptTcpClientAsync(ct);
        string leituras = $"/api/v1/sensores/{sensor.Id:D}/leituras?limite=1";
        JsonElement amostras;
        do
        {
            await Task.Delay(50, ct);
            amostras = (await http.GetFromJsonAsync<JsonElement>(leituras, ct)).GetProperty("itens");
        } while (amostras.GetArrayLength() == 0);
        Exigir(amostras[0].GetProperty("valor").GetDouble() >= 0 &&
            amostras[0].GetProperty("origem").GetString() == "tcp.port", "Coleta TCP real em loopback chega ao PostgreSQL e à API");
        var ponto = dados.Cadastro.Atual.Pontos.Single() with { Ocupadas = 3 };
        using var edicao = await http.PostAsJsonAsync("/api/ponto", ponto, ct);
        Exigir(edicao.IsSuccessStatusCode && dados.Cadastro.Atual.Pontos.Single().Ocupadas == 3, "Mapa edita pelo serviço autenticado do NOC");
        SessaoAplicacao.Encerrar();
        using var encerrada = await http.GetAsync(rota, ct);
        Exigir(encerrada.StatusCode == HttpStatusCode.Forbidden, "Fim da sessão bloqueia o token");
    }
}
