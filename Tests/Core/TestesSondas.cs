using System.Net;
using System.Net.Sockets;
using System.Text;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Services;
using Netgatewaysaver.Sonda;

internal static class TestesSondas
{
    internal static void ChavesDeApi()
    {
        string pasta = Path.Combine(Path.GetTempPath(), "ngs-chaves-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        string caminho = Path.Combine(pasta, "chaves.json");
        try
        {
            string token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            string hash = Convert.ToHexString(ArquivoDeChaves.CalcularHash(token));
            string outro = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            var ate = DateTimeOffset.UtcNow.AddMinutes(10);
            void Gravar(object valor) => File.WriteAllText(caminho, System.Text.Json.JsonSerializer.Serialize(valor, PlanoDeColeta.Json));
            Gravar(new[] { new { id = "operador", tokenHash = hash, perfil = "leitura", ate, pop = "local", sensor = "tx" } });
            var chave = ArquivoDeChaves.Autorizar(caminho, "Bearer " + token, false, false);
            Exigir(chave is { Id: "operador", Perfil: "leitura", Pop: "local", Sensor: "tx" });
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + outro, false, false) == null);
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + token + ",Bearer " + token, false, false) == null);
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + token, true, false) == null);
            Gravar(new[] { new { id = "expirada", tokenHash = hash, perfil = "leitura", ate = ate.AddHours(-1) } });
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + token, false, false) == null);
            Gravar(new[] { new { id = "legado", token, perfil = "leitura", ate } });
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + token, false, false) == null);
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + token, false, true) != null);
            Gravar(new[] { new { id = "painel", tokenHash = hash, ate } });
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + token, true, false) != null);
            Gravar(new[] { new { id = "a", tokenHash = hash, ate }, new { id = "b", tokenHash = hash, ate } });
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + token, true, false) == null);
            File.WriteAllText(caminho, "{");
            Exigir(ArquivoDeChaves.Autorizar(caminho, "Bearer " + token, false, false) == null);
        }
        finally { Directory.Delete(pasta, true); }
    }
    private static void Exigir(bool sucesso)
    {
        if (!sucesso) throw new InvalidOperationException("Resultado inesperado na validação da sonda.");
    }

    internal static void NuvemEspecializada()
    {
        const string raiz="/subscriptions/12345678-1234-1234-1234-123456789012/resourceGroups/teste/providers/";
        var vm=new Medicao("cpu","azure.vm.cpu",raiz+"Microsoft.Compute/virtualMachines/minha-vm",Segredo:"NGS_CRED_AZUREAPP");
        vm.Validar();
        Exigir(!CatalogoNuvem.Validar(vm with {Alvo=raiz+"Microsoft.Web/sites/minha-web"}));
        Exigir(!CatalogoNuvem.Validar(vm with {Segredo="NGS_CRED_SNMP"}));
        var gcp=new Medicao("cpu","gcp.compute.cpu","projeto-teste",Campo:"123456789012345678",Segredo:"NGS_CRED_GCPSVC");
        gcp.Validar();
        Exigir(CatalogoNuvem.FiltroGoogle(gcp)!.Contains("resource.labels.project_id",StringComparison.Ordinal));
        Exigir(!CatalogoNuvem.Validar(gcp with {Campo="1 AND outro"}));
        var sql=gcp with {Tipo="gcp.sql.estado",Campo="projeto-teste:db1"};
        sql.Validar();
        Exigir(CatalogoNuvem.FiltroGoogle(sql)!.Contains("RUNNING",StringComparison.Ordinal));
        Exigir(!CatalogoNuvem.Validar(sql with {Campo="outro-projeto:db1"}));
        using var doc=System.Text.Json.JsonDocument.Parse("""
            {"statuses":[{"code":"ProvisioningState/succeeded"},{"code":"PowerState/running"}]}
            """);
        Exigir(MetricasDeApi.EstadoVmAzure(doc.RootElement)==1);
    }

    internal static void CalendarioDeAlertas()
    {
        var regra=new RoteadorDeAvisos.Regra
        {
            Tipo="qualquer",Inicio="22:00",Fim="06:00",FusoMinutos=-180,
            Dias=[1,2,3,4,5,6,7],Canais=["ntfy"],InicioRodizio=new DateOnly(2026,1,5),
            RodizioDias=7,RodizioCanais=[["smtp-a"],["smtp-b"]],DatasExcluidas=[new DateOnly(2026,1,12)]
        };
        var canais=new HashSet<string>{"ntfy","smtp-a","smtp-b"};
        regra.Validar(canais);
        var aviso=new Netgatewaysaver.Services.Notificacoes.NotificacaoOperacional(Guid.NewGuid(),
            new DateTimeOffset(2026,1,6,6,0,0,TimeSpan.Zero),"pop",Netgatewaysaver.Services.Notificacoes.SeveridadeDeNotificacao.Critica,
            "Alerta","Mensagem",new Dictionary<string,string>());
        Exigir(regra.Corresponde(aviso,false)&&regra.Destinos(aviso).SequenceEqual(new[]{"ntfy","smtp-a"}));
        Exigir(!regra.Corresponde(aviso with {CriadaEmUtc=aviso.CriadaEmUtc.AddDays(7)},false));
        var semana2=aviso with {CriadaEmUtc=aviso.CriadaEmUtc.AddDays(8)};
        Exigir(regra.Corresponde(semana2,false)&&regra.Destinos(semana2).SequenceEqual(new[]{"ntfy","smtp-b"}));
        var apenasData=new RoteadorDeAvisos.Regra
        {
            Dias=[],DatasIncluidas=[new DateOnly(2026,1,6)],Canais=[],Silenciar=true,FusoMinutos=-180
        };
        apenasData.Validar(canais);
        Exigir(apenasData.Corresponde(aviso,false)&&apenasData.Destinos(aviso).Count==0);
        Exigir(!apenasData.Corresponde(semana2,false));
        using var config=System.Text.Json.JsonDocument.Parse("""
            {"provedor":"gmail","usuario":"noc@example.invalid","cliente":"exemplo","segredo":"exemplo","refreshToken":"exemplo"}
            """);
        var oauth=new OAuthDeEmail(config.RootElement);
        oauth.Vincular("smtp","smtp.gmail.com",587,"noc@example.invalid");
        try{oauth.Vincular("smtp","smtp.example.invalid",587,"noc@example.invalid");}
        catch(InvalidDataException){return;}
        throw new InvalidOperationException("Destino OAuth2 externo ao provedor aceito.");
    }

    internal static void HistoricoDiario()
    {
        var hoje=DateOnly.FromDateTime(DateTime.UtcNow);
        var de=Netgatewaysaver.PostgreSql.HistoricoDiarioLongo.Data("2025-01-02");
        Exigir(de==new DateOnly(2025,1,2));
        Netgatewaysaver.PostgreSql.HistoricoDiarioLongo.Validar(hoje.AddDays(-499),hoje.AddDays(1));
        foreach(Action falhar in new Action[]{
            ()=>Netgatewaysaver.PostgreSql.HistoricoDiarioLongo.Validar(hoje.AddDays(-501),hoje),
            ()=>Netgatewaysaver.PostgreSql.HistoricoDiarioLongo.Validar(hoje,hoje),
            ()=>Netgatewaysaver.PostgreSql.HistoricoDiarioLongo.Validar(hoje,hoje.AddDays(2)),
            ()=>{_=Netgatewaysaver.PostgreSql.HistoricoDiarioLongo.Data("02/01/2025");}})
        {
            try{falhar();}catch(InvalidDataException){continue;}
            throw new InvalidOperationException("Período de histórico inválido foi aceito.");
        }
    }

    internal static void EdicaoDePlano()
    {
        var inicial=new PublicacaoDePlano("leste",3,new AjusteDistribuido([
            new Medicao("cpu","cpu"),new Medicao("mem","memoria"),new Medicao("dep","cpu",Depende:"cpu")],60,6));
        var pedido=new EdicaoDePlano("leste",3,[
            new OperacaoDePlano("clonar","cpu",NovoId:"cpu2"),
            new OperacaoDePlano("alterar","mem",new Medicao("mem","memoria",Max:85)),
            new OperacaoDePlano("mover","cpu2",Posicao:1)],Intervalo:90,ValidarSomente:true);
        var editado=EditorDePlanoDistribuido.Preparar(pedido,inicial);
        Exigir(editado.Intervalo==90 && editado.Sensores.Select(s=>s.Id).SequenceEqual(new[]{"cpu","cpu2","mem","dep"}));
        Exigir(editado.Sensores.Single(s=>s.Id=="mem").Max==85);
        Exigir(inicial.Documento!.Sensores.Length==3 && inicial.Documento.Sensores[1].Max==null);
        var removeDependente=new EdicaoDePlano("leste",3,[new("remover","cpu"), new("remover","dep")]);
        Exigir(EditorDePlanoDistribuido.Preparar(removeDependente,inicial).Sensores.Single().Id=="mem");
        foreach(var invalido in new[]{
            pedido with {Operacoes=[new("remover","cpu")]},
            pedido with {Operacoes=[new("mover","cpu",Posicao:2)]},
            pedido with {Operacoes=[new("clonar","cpu",NovoId:"mem")]},
            pedido with {Operacoes=[new("alterar","mem",new("outro","cpu"))]},
            pedido with {Pop="local"}})
        {
            try{_=EditorDePlanoDistribuido.Preparar(invalido,inicial);}
            catch(InvalidDataException){continue;}
            throw new InvalidOperationException("Edição inválida foi aceita.");
        }
        try{_=EditorDePlanoDistribuido.Preparar(pedido with {Revisao=2},inicial);}
        catch(InvalidOperationException){return;}
        throw new InvalidOperationException("Revisão antiga foi aceita.");
    }

    internal static async Task AwsAsync()
    {
        var m=new Medicao("cpu","aws.ec2.cpu","sa-east-1",Campo:"i-0123456789abcdef0",Segredo:"NGS_CRED_AWS");
        m.Validar();
        var q=CatalogoAws.Consulta(m);
        Exigir(q!=null && q.Namespace=="AWS/EC2" && q.Metrica=="CPUUtilization" && q.Periodo==300 &&
            q.Dimensoes["InstanceId"]==m.Campo);
        Exigir(!CatalogoAws.Validar(m with {Alvo="exemplo.com"}));
        Exigir(!CatalogoAws.Validar(m with {Campo="i-x"}));
        Exigir(!CatalogoAws.Validar(m with {Segredo="NGS_CRED_SNMP"}));
        var target=m with {Tipo="aws.alb.target.falhos",Campo="app/ab/0123456789abcdef|targetgroup/xy/0123456789abcdef"};
        target.Validar();
        Exigir(CatalogoAws.Consulta(target)?.Dimensoes.Count==2);
        Exigir(!CatalogoAws.Validar(target with {Campo="net/ab/0123456789abcdef|targetgroup/xy/0123456789abcdef"}));
        var alarme=m with {Id="alarme",Tipo="aws.alarm",Campo="CPU alto"};
        alarme.Validar();
        Exigir(!CatalogoAws.Validar(alarme with {Fator=2}));
        using var doc=System.Text.Json.JsonDocument.Parse("""
            {"MetricAlarms":[{"AlarmName":"CPU alto","StateValue":"ALARM"}],"CompositeAlarms":[]}
            """);
        Exigir(MetricasDeApi.AlarmeAws(doc.RootElement,"CPU alto")==1);
        var plano=new PlanoDeColeta("local","no",[alarme]);
        var resultados=await new MotorDeColeta(plano,(_,_)=>Task.FromResult((1d,"estado"))).ColetarAsync(default);
        Exigir(resultados.Single().Estado=="Crítico");
        try { _=MetricasDeApi.AlarmeAws(doc.RootElement,"Outro"); }
        catch(InvalidDataException) { return; }
        throw new InvalidOperationException("Alarme ausente foi aceito.");
    }

    internal static void IpSlaCisco()
    {
        var m=new Medicao("sla","ipsla.rtt.media","192.168.1.1",161,"v3|17","NGS_CRED_SNMP");
        m.Validar();
        Exigir(!ConsultaSlaCisco.Validar(m with {Campo="v1|17"}));
        Exigir(!ConsultaSlaCisco.Validar(m with {Campo="v3|0"}));
        Exigir(!ConsultaSlaCisco.Validar(m with {Tipo="ipsla.estado",Fator=2}));
        Exigir(ColetorSlaCisco.EmMs(2500,2)==2.5);
        Exigir(ColetorSlaCisco.EmMs(2500,1)==2500);
        Exigir(ColetorSlaCisco.Idade(50,uint.MaxValue-49)==1);
        Exigir(ColetorSlaCisco.Media(1,4,4)==1073741825d);
        Exigir(ColetorSlaCisco.InterpretarMos(435)==4.35);
        Exigir(ColetorSlaCisco.InterpretarMos(1)==1);
        foreach(Action falhar in new Action[]
        {
            ()=>{_=ColetorSlaCisco.EmMs(3,0);},
            ()=>{_=ColetorSlaCisco.Idade(100,0);},
            ()=>{_=ColetorSlaCisco.Media(0,1,0);},
            ()=>{_=ColetorSlaCisco.InterpretarMos(0);}
        })
        {
            try { falhar(); } catch(InvalidDataException) { continue; }
            throw new InvalidOperationException("IP SLA inválido aceito.");
        }
    }

    internal static async Task FormulasAsync()
    {
        var plano=new PlanoDeColeta("local","no",[
            new("link-a","cpu",Max:50),new("link-b","memoria"),
            new("total","formula.valor",Campo:"valor(link-a)+valor(link-b)*2",Unidade:"Mbps",Max:100),
            new("reserva","formula.estado",Campo:"ou(ok(link-a),ok(link-b))"),
            new("redundancia","formula.estado",Campo:"e(ok(link-a),ok(link-b))"),
            new("ocupacao","formula.valor",Campo:"porcentagem(valor(total), 200)",Unidade:"%"),
            new("zero","formula.valor",Campo:"valor(total)/(ok(link-a))"),
            new("cadeia","formula.valor",Campo:"valor(zero)+1"),
            new("pause","formula.valor",Campo:"valor(link-b)")]);
        plano.Validar();
        int chamadas=0;
        var motor=new MotorDeColeta(plano,(m,_)=>{
            Interlocked.Increment(ref chamadas);
            return Task.FromResult((m.Id=="link-a"?60d:30d,"Mbps"));
        },new HashSet<string>{"pause"});
        var l=(await motor.ColetarAsync(default)).ToDictionary(x=>x.Id);
        Exigir(chamadas==2 && l["total"].Valor==120 && l["total"].Estado=="Crítico");
        Exigir(l["reserva"].Valor==1 && l["reserva"].Estado=="OK");
        Exigir(l["redundancia"].Valor==0 && l["redundancia"].Estado=="Crítico");
        Exigir(l["ocupacao"].Valor==60 && l["ocupacao"].Estado=="OK");
        Exigir(l["zero"].Valor==null && l["zero"].Estado=="Sem dados" && l["cadeia"].Valor==null);
        Exigir(l["pause"].Estado=="Pausado");
        var ausente=new MotorDeColeta(plano,(m,_)=>Task.FromResult((1d,"Mbps")),new HashSet<string>{"link-b"});
        var faltas=(await ausente.ColetarAsync(default)).ToDictionary(x=>x.Id);
        Exigir(faltas["reserva"].Estado=="Sem dados" && faltas["total"].Valor==null);
        Exigir(FormulaDeSensor.Analisar("min(raiz(9), abs(-4), valor(a))+potencia(2,3)").Avaliar((_,_)=>5)==11);
        Exigir(FormulaDeSensor.Analisar("se(valor(a)>=5,1,0)").Avaliar((_,_)=>5)==1);
        foreach(string texto in new[]{"valor(a)+", "1+2", "valor(a)+1e999", "exec(a)", "valor(a);", "valor(a)<1<2",
            new string('(',20)+"valor(a)"+new string(')',20)})
        {
            try{_=FormulaDeSensor.Analisar(texto);}catch(InvalidDataException){continue;}
            throw new InvalidOperationException("Fórmula inválida aceita.");
        }
        foreach(var sensores in new Medicao[][]{
            [new("a","formula.valor",Campo:"valor(a)")],
            [new("a","formula.valor",Campo:"valor(b)"),new("b","cpu")],
            [new("a","cpu"),new("b","formula.estado",Campo:"ok(a)",Fator:2)]})
        {
            try{(plano with {Sensores=sensores}).Validar();}catch(InvalidDataException){continue;}
            throw new InvalidOperationException("Plano de fórmulas inválido aceito.");
        }
    }

    internal static async Task ServidoresAsync()
    {
        var dell=new Medicao("dell","dell.idrac.fonte.estado","192.0.2.10",161,"v3|1.2","NGS_CRED_SNMP");
        var hpe=new Medicao("hpe","hpe.disco.smart","192.0.2.11",161,"v3|0.0","NGS_CRED_SNMP");
        var fans=new Medicao("fans","hpe.ventiladores.falhas","192.0.2.11",161,"v3","NGS_CRED_SNMP");
        var plano=new PlanoDeColeta("local","no",[dell,hpe,fans]);
        plano.Validar();
        Exigir(!SensoresPadronizados.Validar(dell with {Campo="v3|1"}));
        Exigir(!SensoresPadronizados.Validar(dell with {Campo="v3|0.1"}));
        Exigir(!SensoresPadronizados.Validar(hpe with {Campo="v1|0.0"}));
        Exigir(!SensoresPadronizados.Validar(hpe with {Fator=2}));
        Exigir(!SensoresPadronizados.Tipos["hpe.temperatura"].Aceita(-99));
        Exigir(!SensoresPadronizados.Tipos["hpe.volume.rebuild"].Aceita(uint.MaxValue));
        var p=new Dictionary<string,int>{{"0.1",3},{"0.2",2},{"0.3",3},{"0.4",3}};
        var c=new Dictionary<string,int>{{"0.1",2},{"0.2",1},{"0.3",3},{"0.4",4}};
        Exigir(ColetorHpe.Contar(p,c)==(3,1,1,1));
        c.Remove("0.1");
        bool rejeitado=false;
        try{_=ColetorHpe.Contar(p,c);}catch(InvalidDataException){rejeitado=true;}
        Exigir(rejeitado);
        var l=await new MotorDeColeta(plano,(m,_)=>Task.FromResult((m.Id switch{"dell"=>3d,"hpe"=>4d,_=>1d},"estado"))).ColetarAsync(default);
        Exigir(l[0].Estado=="OK"&&l[1].Estado=="Crítico"&&l[2].Estado=="Crítico");
    }

    internal static async Task ScriptsAsync()
    {
        var m=new Medicao("cap","script.valor","volume",Campo:"livre");
        var estado=new Medicao("estado","script.estado","volume",Campo:"estado");
        var plano=new PlanoDeColeta("local","no",[m,estado]);
        plano.Validar();
        Exigir(!ConsultaScript.Validar(m with {Alvo="../script"}));
        Exigir(!ConsultaScript.Validar(m with {Campo=";id"}));
        Exigir(!ConsultaScript.Validar(m with {Segredo="NGS_CRED_SCRIPT"}));
        Exigir(!ConsultaScript.Validar(estado with {Fator=2}));
        var canais=ColetorDeScripts.Interpretar(Encoding.UTF8.GetBytes("""{"canais":{"livre":{"valor":24,"unidade":"bytes"},"estado":{"valor":0,"unidade":"estado"}}}"""));
        Exigir(canais.Count==2&&canais["livre"].Valor==24&&canais["estado"].Valor==0);
        foreach(string json in new[]{
            """{"canais":{"x":{"valor":1e999,"unidade":"bytes"}}}""",
            """{"canais":{"x":{"valor":1,"valor":2,"unidade":"bytes"}}}""",
            """{"canais":{"x":{"valor":1,"unidade":"bytes"},"x":{"valor":2,"unidade":"bytes"}}}""",
            """{"canais":{"../x":{"valor":1,"unidade":"bytes"}}}""",
            """{"canais":{}}""",
            """{"canais":{"x":{"valor":"12","unidade":"bytes"}}}"""})
        {
            try{_=ColetorDeScripts.Interpretar(Encoding.UTF8.GetBytes(json));}
            catch(InvalidDataException){continue;}
            throw new InvalidOperationException("Saída de script inválida aceita.");
        }
        var resultado=await new MotorDeColeta(plano,(x,_)=>Task.FromResult((x.Id=="cap"?24d:0d,"estado"))).ColetarAsync(default);
        Exigir(resultado[0].Estado=="OK"&&resultado[1].Estado=="Crítico");
    }

    internal static async Task QnapAsync()
    {
        var smart=new Medicao("smart","qnap.disco.smart","192.0.2.10",161,"v3|1","NGS_CRED_SNMP");
        var estado=new Medicao("estado","qnap.volume.estado","192.0.2.10",161,"v3|1|Ready","NGS_CRED_SNMP");
        var mem=new Medicao("mem","qnap.memoria.ocupacao","192.0.2.10",161,"v3","NGS_CRED_SNMP");
        var plano=new PlanoDeColeta("local","no",[smart,estado,mem]);
        plano.Validar();
        Exigir(!SensoresPadronizados.Validar(smart with {Campo="v1|1"}));
        Exigir(!SensoresPadronizados.Validar(smart with {Campo="v3|0"}));
        Exigir(!ConsultaQnap.Validar(estado with {Campo="v3|1|"}));
        Exigir(!ConsultaQnap.Validar(estado with {Fator=2}));
        Exigir(ColetorQnap.CompararEstado(new ValorSnmp(TipoSnmp.OctetString,Bytes:Encoding.ASCII.GetBytes("ready")),"Ready")==1);
        Exigir(ColetorQnap.CompararEstado(new ValorSnmp(TipoSnmp.OctetString,Bytes:Encoding.ASCII.GetBytes("Degraded")),"Ready")==0);
        bool rejeitado=false;
        try{_=ColetorQnap.CompararEstado(new ValorSnmp(TipoSnmp.NoSuchInstance),"Ready");}
        catch(InvalidDataException){rejeitado=true;}
        Exigir(rejeitado);
        Exigir(!SensoresPadronizados.Tipos["qnap.fonte.temperatura"].Aceita(-1));
        Exigir(SensoresPadronizados.Tipos["qnap.disco.smart"].NormalBruto==0);
        var motor=new MotorDeColeta(plano,(m,_)=>Task.FromResult((m.Id switch{"smart"=>1d,"estado"=>0d,_=>72d},"estado")));
        var l=await motor.ColetarAsync(default);
        Exigir(l[0].Estado=="Crítico"&&l[1].Estado=="Crítico"&&l[2].Estado=="OK");
    }

    internal static async Task SynologyAsync()
    {
        var disco=new Medicao("disco","synology.disco.saude","192.0.2.10",161,"v3|0","NGS_CRED_SNMP");
        var estado=new Medicao("raid","synology.raid.estado","192.0.2.10",161,"v3|0","NGS_CRED_SNMP");
        var heartbeat=new Medicao("ha","synology.sha.heartbeat","192.0.2.10",161,"v3","NGS_CRED_SNMP");
        var ocupacao=new Medicao("uso","synology.raid.ocupacao","192.0.2.10",161,"v3|0","NGS_CRED_SNMP");
        var plano=new PlanoDeColeta("local","no",[disco,estado,heartbeat,ocupacao]);
        plano.Validar();
        Exigir(!SensoresPadronizados.Validar(disco with {Campo="v1|0"}));
        Exigir(!SensoresPadronizados.Validar(disco with {Campo="v3|-1"}));
        Exigir(!SensoresPadronizados.Validar(disco with {Fator=2}));
        Exigir(SensoresPadronizados.Tipos[disco.Tipo].NormalBruto==1);
        Exigir(!SensoresPadronizados.Tipos[disco.Tipo].Aceita(0));
        Exigir(ColetorSynology.Usado(ulong.MaxValue,ulong.MaxValue-1024)==1024);
        Exigir(ColetorSynology.Ocupacao(1000,250)==75);
        foreach(var par in new (ulong Total,ulong Livre)[]{(0,0),(10,11)})
        {
            try{_=ColetorSynology.Ocupacao(par.Total,par.Livre);}catch(InvalidDataException){continue;}
            throw new InvalidOperationException("Capacidade inválida aceita.");
        }
        var motor=new MotorDeColeta(plano,(m,_)=>Task.FromResult((m.Id switch{"disco"=>3d,"raid"=>11d,"ha"=>0d,_=>75d},"estado")));
        var l=await motor.ColetarAsync(default);
        Exigir(l[0].Estado=="Crítico"&&l[1].Estado=="Crítico"&&l[2].Estado=="OK"&&l[3].Estado=="OK");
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
