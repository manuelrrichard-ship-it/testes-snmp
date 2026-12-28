using System.Net;
using System.Net.Sockets;
using System.Text;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Services;
using Netgatewaysaver.Sonda;

internal static class TestesSondas
{
    private static void Exigir(bool sucesso)
    {
        if (!sucesso) throw new InvalidOperationException("Resultado inesperado na validação da sonda.");
    }

    internal static void Plano()
    {
        PlanoDeColeta plano = new("local","no",[new("b","cpu"),new("a","memoria",Depende:"b")]);
        plano.Validar();
        foreach (var incorreto in new[] { plano with { Pop = "x/y" },plano with { Intervalo = 10 },
            plano with { Sensores = [new("x","cpu"),new("x","cpu")] },
            plano with { Sensores = [new("a","cpu",Depende:"b"),new("b","cpu",Depende:"a")] },
            plano with { Sensores = [new("x","https","http://localhost/")] },
            plano with { Sensores = [new("x","postgresql",Segredo:"senha")] } })
        {
            try { incorreto.Validar(); } catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Plano inválido aceito.");
        }
    }

    internal static async Task DependenciasAsync()
    {
        PlanoDeColeta plano = new("local","no",[new("a","cpu",Max:90),new("b","cpu",Depende:"a"),
            new("c","cpu",Depende:"b"),new("d","cpu",Fator:2)]);
        int chamadas = 0;
        var motor = new MotorDeColeta(plano,(m,_) =>
        {
            Interlocked.Increment(ref chamadas);
            return Task.FromResult((m.Id == "a" ? 91d : 3d,"%"));
        });
        var l = await motor.ColetarAsync(default);
        Exigir(chamadas == 2 && l[0].Estado == "Crítico" && l[1].Estado == "Dependente" &&
            l[2].Causa == "a" && l[2].Valor == null && l[3].Valor == 6);
    }

    internal static async Task SipAsync()
    {
        using var ct = new CancellationTokenSource(5000);
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        using var coletor = new ColetorDeServicos();
        Medicao m = new("central","sip","127.0.0.1",((IPEndPoint)udp.Client.LocalEndPoint!).Port);
        foreach (bool correta in new[] { true,false })
        {
            var resposta = coletor.MedirAsync(m,ct.Token);
            var pacote = await udp.ReceiveAsync(ct.Token);
            string texto = Encoding.ASCII.GetString(pacote.Buffer);
            Exigir(texto.StartsWith("OPTIONS sip:",StringComparison.Ordinal));
            string id = texto.Split("\r\n").Single(s => s.StartsWith("Call-ID:",StringComparison.Ordinal));
            var bytes = Encoding.ASCII.GetBytes("SIP/2.0 200 OK\r\n"+id+(correta ? "" : "X")+"\r\n\r\n");
            await udp.SendAsync(bytes,pacote.RemoteEndPoint,ct.Token);
            try { Exigir((await resposta).Valor >= 0 && correta); } catch (IOException) when (!correta) { }
        }
    }

    internal static void Serie()
    {
        var inicio = DateTimeOffset.UtcNow.AddHours(-2);
        var fim = inicio.AddHours(2);
        var ciclos = Enumerable.Range(0,24).Select(i => new CicloDePop("local","a",300,inicio.AddMinutes(i*5),
            [new("uso","memoria",i,"%","OK",Maximo:47)])).ToArray();
        var s = AnaliseDeSerieDePop.Calcular(ciclos,inicio,fim).Single();
        Exigir(s.Cobertura == 100 && s.Disponibilidade == 100 && Math.Abs(s.HorasAteLimite!.Value-2)<.001);
        ciclos[0] = ciclos[0] with { Leituras = [new("uso","memoria",null,"%","Crítico")] };
        var parcial = AnaliseDeSerieDePop.Calcular(ciclos.Take(2),inicio,fim).Single();
        Exigir(parcial.Cobertura < 9 && parcial.Disponibilidade == 50 && parcial.HorasAteLimite == null);
        var sem = AnaliseDeSerieDePop.Calcular([ciclos[0] with { Leituras = [new("uso","memoria",null,"%","Sem dados")] }],inicio,fim).Single();
        Exigir(sem.Cobertura == 0 && sem.Disponibilidade == null);
    }

    internal static void Impacto()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        Enlace Trecho(Guid x,Guid y,int custo,string grupo = "") =>
            new(Guid.NewGuid(),x,"",y,"","L1","",new("ISP",custo,100,10,grupo,Pop:"local",Medicao:"tx"));
        var ab = Trecho(a,b,1,"norte");
        var ac = Trecho(a,c,2);
        var cb = Trecho(c,b,2);
        var bd = Trecho(b,d,1,"NORTE");
        Cadastro mapa = new([new(d,"Empresa","Cliente","",null,null,null,null)],[ab,ac,cb,bd],[]);
        var agora = DateTimeOffset.UtcNow;
        EstadoDeEnlace Ler(Enlace e, int atraso) => AnaliseDeTransporte.Classificar(e,
            new Dictionary<Guid,Netgatewaysaver.Noc.Sonda>(),new Dictionary<Guid,EstadoAtualDeSensor>(),null,
            new("local","a",60,agora.AddSeconds(-atraso),[new("tx","interface.tx",55,"Mbps","OK")]),agora);
        var estados = mapa.Enlaces.ToDictionary(e => e.Id,e => Ler(e,0));
        DiagnosticoDeTransporte Calcular(Guid? falha,double taxa) => AnaliseDeTransporte.Avaliar(mapa,"ISP",a,b,falha,taxa,estados);
        Exigir(Calcular(null,35).Redundante!.Custo == 4);
        var corte = Calcular(ab.Id,35);
        Exigir(corte.Referencia!.Custo == 1 && corte.Recomendado!.LivreMbps == 35 && corte.Clientes.Single().Id == d &&
            corte.RiscoComum.Single() == bd.Id && corte.Impactados.Single() == d);
        Exigir(Calcular(ab.Id,36).Recomendado == null);
        estados[ac.Id] = Ler(ac,181);
        var desatualizado = Calcular(ab.Id,10);
        Exigir(desatualizado.Restante != null && desatualizado.Recomendado == null);
    }
}
