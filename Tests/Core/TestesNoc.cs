using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Sensores;

internal static class TestesNoc
{
    private static void Verificar(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Resultado inesperado no NOC.");
    }
    private static void Invalido(Action acao)
    {
        try { acao(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Entrada inválida aceita.");
    }
    private sealed class Ambiente : IDisposable
    {
        public string Pasta { get; } = Directory.CreateTempSubdirectory("ngs-noc-").FullName;
        public DispositivoInventariado D { get; } = new() { Name = "OLT", Address = "127.0.0.1", SnmpVersion = 1, Community = "laboratorio" };
        public CadastroNoc C { get; }
        public Ambiente() => C = new(Pasta, () => [D]);
        public Sonda Adicionar(string tipo, int? porta = null)
        {
            var s = new Sonda(Guid.Empty, D.Id, tipo, "1/1", 5, porta, "1.3.6.1.4.1.999.1.0", 0.01, 65535, -25, null, -28, null);
            C.Salvar(s);
            return C.Atual.Sondas.Last();
        }
        public void Dispose() => Directory.Delete(Pasta, true);
    }
    public static async Task CatalogoModelosSnmpAsync()
    {
        using var a=new Ambiente();
        var canal=new CanalModeloSnmp("Interfaces","1.3.6.1.2.1.2.2.1.8","estado",Indexado:true,MaxInstancias:4,Minimo:1,Maximo:1);
        var familia=new ModeloSnmp(Guid.NewGuid(),"Família","1.3.6.1.4.1.9",true,true,[canal]);
        var subfamilia=new ModeloSnmp(Guid.NewGuid(),"Subfamília","1.3.6.1.4.1.9.1",true,true,[canal]);
        var exato=new ModeloSnmp(Guid.NewGuid(),"Exato","1.3.6.1.4.1.9.1.1",false,false,[canal]);
        ModeloSnmp[] modelos=[familia,subfamilia,exato];
        ModelosSnmp.Validar(modelos);
        Verificar(ModelosSnmp.Selecionar(modelos,"1.3.6.1.4.1.9.1.1",false)==exato);
        Verificar(ModelosSnmp.Selecionar(modelos,"1.3.6.1.4.1.9.1.1",true)==null);
        Verificar(ModelosSnmp.Selecionar(modelos,"1.3.6.1.4.1.9.1.2",true)==subfamilia);
        Verificar(ModelosSnmp.Selecionar(modelos,"1.3.6.1.4.1.90.1",false)==null);
        var v=new VariavelSnmp(canal.Oid+".10",new ValorSnmp(TipoSnmp.Integer,Signed:1));
        var confirmado=ModelosSnmp.Confirmar(canal,v);
        Verificar(confirmado?.Oid==v.Oid&&confirmado?.Nome=="Interfaces 10"&&confirmado.Minimo==1);
        Verificar(ModelosSnmp.Confirmar(canal,v with {Oid=canal.Oid+"0.10"})==null);
        Verificar(ModelosSnmp.Confirmar(canal,v with {Value=new ValorSnmp(TipoSnmp.NoSuchInstance)})==null);
        Verificar(ModelosSnmp.Confirmar(canal with {Indexado=false},v)==null);
        Invalido(()=>ModelosSnmp.Validar([familia,familia with {Id=Guid.NewGuid()}]));
        Invalido(()=>ModelosSnmp.Validar([familia with {Canais=[canal with {Fator=0}]}]));
        await a.C.SalvarModeloSnmpAsync(exato with {Id=Guid.Empty},default);
        var salvo=a.C.Atual.ModelosSnmp!.Single();
        Verificar(salvo.Id!=Guid.Empty&&!salvo.Automatico);
        await a.C.SalvarModeloSnmpAsync(salvo with {Automatico=true},default);
        var recarregado=new CadastroNoc(a.Pasta,()=>[a.D]);
        Verificar(recarregado.Atual.ModelosSnmp!.Single().Automatico);
        await a.C.ExcluirModeloSnmpAsync(salvo.Id,default);
        Verificar(a.C.Atual.ModelosSnmp!.Length==0);
    }
    public static void Cadastro()
    {
        using var a = new Ambiente();
        var p = new Ponto(Guid.Empty, "CTO", "CTO", "POP", 0, -40, 8, 5);
        Invalido(() => a.C.Salvar(p with { Ocupadas = 9 }));
        Invalido(() => a.C.Salvar(p with { Longitude = null }));
        Invalido(() => a.C.Salvar(p with { Latitude = 91 }));
        a.C.Salvar(p);
        var cto = a.C.Atual.Pontos.Single();
        var e = new Enlace(Guid.Empty, a.D.Id, "1", cto.Id, "2", "GPON", "c1");
        a.C.Salvar(e);
        Invalido(() => a.C.Salvar(e));
        Invalido(() => a.C.Excluir(cto.Id));
        Invalido(() => a.C.Salvar(e with { B = Guid.NewGuid() }));
        Verificar(new CadastroNoc(a.Pasta, () => [a.D]).Atual.Enlaces.Single().B == cto.Id);
        var s = a.Adicionar("optical.rx");
        Invalido(() => CadastroNoc.Validar(s with { Oid = "invalid" }));
        Invalido(() => CadastroNoc.Validar(s with { Minimo = -32 }));
    }
    public static async Task Servicos()
    {
        using var a = new Ambiente();
        using var col = new ColetorDeSensores(a.C, () => [a.D]);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        using var prazo = new CancellationTokenSource(10000);
        var ct = prazo.Token;
        listener.Start();
        int porta = ((IPEndPoint)listener.LocalEndpoint).Port;
        var tcp = a.Adicionar("tcp.port", porta);
        Verificar((await col.ColetarAsync(tcp.Configurar(), ct))?.Valor >= 0);
        using var cliente = await listener.AcceptTcpClientAsync(ct);
        var http = a.Adicionar("http.response", porta);
        var tarefa = col.ColetarAsync(http.Configurar(), ct);
        using var peer = await listener.AcceptTcpClientAsync(ct);
        using var reader = new StreamReader(peer.GetStream());
        Verificar((await reader.ReadLineAsync(ct))?.StartsWith("HEAD / ", StringComparison.Ordinal) == true);
        await peer.GetStream().WriteAsync("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"u8.ToArray(), ct);
        Verificar((await tarefa)?.Origem == "HTTP 204");
        a.D.Address = "localhost";
        Verificar((await col.ColetarAsync(a.Adicionar("dns.query").Configurar(), ct))?.Valor >= 0);
    }
    public static async Task Snmp()
    {
        using var a = new Ambiente();
        using var col = new ColetorDeSensores(a.C, () => [a.D]);
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        a.D.SnmpPort = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        using var prazo = new CancellationTokenSource(6000);
        var s = a.Adicionar("optical.rx");
        var tarefa = col.ColetarAsync(s.Configurar(), prazo.Token);
        var dg = await udp.ReceiveAsync(prazo.Token);
        var msg = MessageFactory.ParseMessages(dg.Buffer, new UserRegistry()).Single();
        Verificar(msg.Scope.Pdu.Variables.Single().Id.ToString() == s.Oid);
        byte[] varbind = Ber.CriarTlv(0x30, Ber.Concatenar(Ber.CodificarOid(s.Oid), Ber.CodificarInteiro(-2675)));
        byte[] pdu = Ber.CriarTlv(0xa2, Ber.Concatenar(Ber.CodificarInteiro(msg.Scope.Pdu.RequestId.ToInt32()),
            Ber.CodificarInteiro(0), Ber.CodificarInteiro(0), Ber.CriarTlv(0x30, varbind)));
        byte[] resposta = Ber.CriarTlv(0x30, Ber.Concatenar(Ber.CodificarInteiro(1), Ber.CriarTlv(4, Encoding.ASCII.GetBytes(a.D.Community)), pdu));
        await udp.SendAsync(resposta, dg.RemoteEndPoint, prazo.Token);
        Verificar((await tarefa)?.Valor == -26.75);
        Invalido(() => ColetorDeSensores.Normalizar(new(TipoSnmp.NoSuchInstance), s));
        Invalido(() => ColetorDeSensores.Normalizar(new(TipoSnmp.Integer, 65535), s));
    }
    private sealed class Fonte : IColetorDeAmostrasDeSensor
    {
        public AmostraDeSensor? Amostra;
        public Task<AmostraDeSensor?> ColetarAsync(ConfiguracaoDeSensor c, CancellationToken ct = default) => Task.FromResult(Amostra);
    }
    public static async Task Ciclo()
    {
        using var a = new Ambiente();
        var s = a.Adicionar("optical.rx");
        var c = s.Configurar();
        var historico = new HistoricoDiario(Path.Combine(a.Pasta, "series"));
        var alarmes = new MotorDeAlarmes();
        var fonte = new Fonte();
        var servico = new ServicoDeExecucaoDeSensores(fonte, historico, alarmes);
        var m = new AmostraDeSensor(c.Id, c.IdentificadorDeDispositivo, c.IdentificadorDoSensor, -30, UnidadeDeMedida.DecibeisMiliwatt, DateTimeOffset.UtcNow, "teste");
        fonte.Amostra = m;
        Verificar(await servico.ColetarEProcessarAsync(c, default) && alarmes.ObterTotais().Critical == 1);
        foreach (var falha in new AmostraDeSensor?[] { null, m with { DadosSimulados = true }, m with { QualidadeValida = false } })
        {
            fonte.Amostra = falha;
            Verificar(!await servico.ColetarEProcessarAsync(c, default));
            Verificar(servico.ConsultarEstados().Single().ValorAtual == null);
        }
        Verificar(alarmes.ObterTotais().Warning == 1);
        fonte.Amostra = m with { Valor = -20, ColetadoEmUtc = DateTimeOffset.UtcNow };
        Verificar(await servico.ColetarEProcessarAsync(c, default) && alarmes.ContarAtivos(a.D.Id) == 0);
        var dados = await historico.ConsultarAsync(s.Id, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow, 20);
        Verificar(dados.Count == 2 && dados.Last().Valor == -20);
    }
    public static async Task ContatoPop()
    {
        using var a = new Ambiente();
        using var eventos = new EventosNoc(a.Pasta, a.C);
        var agora = DateTimeOffset.UtcNow;
        var ciclo = new CicloDePop("leste","principal",60,agora.AddSeconds(-181),[new("tx","interface.tx",3,"Mbps","OK")]);
        await eventos.VerificarContatoAsync(ciclo,agora,default);
        await eventos.VerificarContatoAsync(ciclo,agora.AddSeconds(10),default);
        var alarme = (await eventos.Incidentes.ListarAsync()).Single();
        Verificar(alarme.Estado == EstadoDeIncidente.Aberto && alarme.QuantidadeDeEventos == 1);
        using var reaberto = new EventosNoc(a.Pasta, a.C);
        await reaberto.VerificarContatoAsync(ciclo with { No = "reserva", Instante = agora },agora.AddSeconds(20),default);
        var recuperado = (await reaberto.Incidentes.ListarAsync()).Single();
        Verificar(recuperado.Id == alarme.Id && recuperado.Estado == EstadoDeIncidente.Resolvido);
    }

    public static async Task Incidentes()
    {
        using var a = new Ambiente();
        var s = a.Adicionar("optical.rx");
        var eventos = new EventosNoc(a.Pasta, a.C);
        using var fim = new CancellationTokenSource(5000);
        var tarefa = eventos.ProcessarAsync(fim.Token);
        var estado = new EstadoAtualDeSensor(s.Id, EstadoDeSensor.Critico, -32, DateTimeOffset.UtcNow, null, false, 0);
        eventos.Receber(estado);
        eventos.Receber(estado);
        eventos.Receber(estado with { Estado = EstadoDeSensor.Saudavel, ValorAtual = -22 });
        while ((await eventos.Incidentes.ListarAsync()).SingleOrDefault()?.Estado != EstadoDeIncidente.Resolvido) await Task.Delay(30, fim.Token);
        fim.Cancel();
        try { await tarefa; } catch (OperationCanceledException) { }
        Verificar((await eventos.Incidentes.ListarAsync()).Single().QuantidadeDeEventos == 1);
    }
    public static void Interface()
    {
        var d = new DispositivoInventariado();
        var linha = new LinhaDeDispositivo(d);
        var i = new EstatisticaDeInterface(10, "teste", "", true, true, 1e9, 0, 0, 0, false, false);
        var e = new EstadoDoDispositivo(d.Id, DateTime.Now, true, null, "", "", null, 12, [i], 0, 0, 0, null);
        linha.AplicarEstado(e, 0);
        Verificar(linha.InText == "—" && i.UtilText == "—");
        linha.AplicarEstado(e with { Reachable = false, Failures = 1 }, 0);
        Verificar(linha.Status == Alcancabilidade.Unknown && linha.CpuText == "—");
    }
    public static void Mpls()
    {
        const string raiz = "1.3.6.1.2.1.10.166.2.1.7.1.";
        var dados = TabelasDeRede.Segmentos([
            new(raiz+"4.2.1.6",new(TipoSnmp.Integer,16002)),new(raiz+"2.2.1.5",new(TipoSnmp.Integer,77)),
            new(raiz+"7.2.1.6",new(TipoSnmp.OctetString,Bytes:[192,0,2,1])),
            new(raiz+"2.2.1.6",new(TipoSnmp.Integer,4))], false);
        var linha = JsonSerializer.SerializeToElement(dados.First());
        Verificar(linha.GetProperty("ifIndex").GetString() == "4" && linha.GetProperty("nextHop").GetString() == "192.0.2.1");
    }
    public static void Fluxos()
    {
        var parser = new DecodificadorDeFluxos();
        var origem = new IPEndPoint(IPAddress.Loopback, 3030);
        var agora = DateTimeOffset.UtcNow;
        byte[] nf = new byte[72]; nf[1] = 5; nf[3] = 1; nf[24] = 10; nf[28] = 11; nf[47] = 99; nf[62] = 6;
        Verificar(parser.Ler(nf, origem, agora).Single().Bytes == 99);
        foreach (int versao in new[] { 9, 10 })
        {
            int pos = versao == 9 ? 20 : 16;
            var modelo = new byte[pos + 24]; modelo[1] = (byte)versao;
            modelo[3] = (byte)(versao == 9 ? 1 : modelo.Length);
            Convert.FromHexString("000200180100000400080004000C00040001000400040001").CopyTo(modelo, pos);
            if (versao == 9) modelo[pos + 1] = 0;
            var dados = new byte[pos + 20]; dados[1] = (byte)versao; dados[3] = (byte)(versao == 9 ? 1 : dados.Length);
            Convert.FromHexString("01000014C0000201C00002020000020006000000").CopyTo(dados, pos);
            Verificar(parser.Ler(dados, origem, agora).Count == 0);
            parser.Ler(modelo, origem, agora);
            Verificar(parser.Ler(dados, origem, agora).Single().Bytes == 512);
            Verificar(parser.Ler(dados, new(IPAddress.Loopback, 3031), agora).Count == 0);
            Verificar(parser.Ler(dados, origem, agora.AddMinutes(21)).Count == 0);
        }
        byte[] sf = new byte[108];
        void U32(int offset, uint valor) => BinaryPrimitives.WriteUInt32BigEndian(sf.AsSpan(offset), valor);
        U32(0, 5); U32(4, 1); U32(24, 1); U32(28, 1); U32(32, 72); U32(44, 1000);
        U32(64, 1); U32(68, 3); U32(72, 32); U32(76, 1500); U32(80, 17);
        Verificar(parser.Ler(sf, origem, agora).Single().Amostragem == 1000);
        Invalido(() => parser.Ler(nf[..^1], origem, agora));
    }
    public static async Task Rotas()
    {
        using var a = new Ambiente();
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        a.D.SnmpPort = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        using var prazo = new CancellationTokenSource(10000);
        var tarefa = new ColetorDeRotas().ColetarAsync(a.D, prazo.Token);
        const string raiz = "1.3.6.1.2.1.";
        for (int i = 0; i < 14; i++)
        {
            var dg = await udp.ReceiveAsync(prazo.Token);
            var msg = MessageFactory.ParseMessages(dg.Buffer, new UserRegistry()).Single();
            string tabela = msg.Scope.Pdu.Variables.Single().Id.ToString();
            var lista = new List<byte>();
            void Var(string oid, byte[] valor) => lista.AddRange(Ber.CriarTlv(0x30, Ber.Concatenar(Ber.CodificarOid(oid), valor)));
            void Numero(string campo, int n) => Var(tabela + "." + campo, Ber.CodificarInteiro(n));
            void Ip(string campo, params byte[] bytes) => Var(tabela + "." + campo, Ber.CriarTlv(0x40, bytes));
            switch (tabela)
            {
                case raiz + "15.3.1":
                    Numero("2.192.0.2.2", 6);
                    Numero("9.192.0.2.2", 64512);
                    break;
                case raiz + "15.6.1":
                    Ip("6.198.51.100.0.24.192.0.2.2", 192, 0, 2, 2);
                    Numero("13.198.51.100.0.24.192.0.2.2", 2);
                    Numero("13.198.51.100.0.24.192.0.2.3", 1);
                    break;
                case raiz + "14.10.1":
                    Ip("3.192.0.2.2.0", 10, 0, 0, 7);
                    Numero("6.192.0.2.2.0", 8);
                    break;
                case raiz + "14.8.1":
                    Numero("4.192.0.2.1.0.0", 25);
                    break;
                case raiz + "4.20.1":
                    Numero("2.192.0.2.1", 12);
                    Ip("3.192.0.2.1", 255, 255, 255, 252);
                    break;
            }
            Var("1.3.6.1.6.3.1.0", Ber.CodificarInteiro(0));
            byte[] pdu = Ber.CriarTlv(0xa2, Ber.Concatenar(Ber.CodificarInteiro(msg.Scope.Pdu.RequestId.ToInt32()),
                Ber.CodificarInteiro(0), Ber.CodificarInteiro(0), Ber.CriarTlv(0x30, lista.ToArray())));
            byte[] resposta = Ber.CriarTlv(0x30, Ber.Concatenar(Ber.CodificarInteiro(1), Ber.CriarTlv(4, Encoding.ASCII.GetBytes(a.D.Community)), pdu));
            await udp.SendAsync(resposta, dg.RemoteEndPoint, prazo.Token);
        }
        var r = await tarefa;
        Verificar(r.BgpPeers.Single().State == "Established" && r.BgpPeers.Single().AsNumber == "64512");
        Verificar(r.BgpRoutes.Single(x => x.IsBest == true).NextHop == "192.0.2.2");
        Verificar(r.BgpRoutes.Single(x => x.IsBest == false).PeerAddress == "192.0.2.3");
        var ospf = r.OspfLinks.Single();
        Verificar(ospf.Cost == 25 && ospf.InterfaceIndex == 12 && ospf.RouterId == "10.0.0.7" && ospf.Oid.EndsWith(".6.192.0.2.2.0", StringComparison.Ordinal));
    }
}
