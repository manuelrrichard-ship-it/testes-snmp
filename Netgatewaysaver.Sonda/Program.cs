using Microsoft.Extensions.Hosting;
using Netgatewaysaver.Sonda;
using Npgsql;

try
{
    if(args is ["--cofre-inicializar",var pastaCofre])
    {
        CofreRemoto.Inicializar(pastaCofre);return 0;
    }
    if(args is ["--cofre-cifrar",var popCofre,var noCofre,var nomeCofre,var revisaoCofre,var publica,var fingerprint,var destinoCofre])
    {
        if(!long.TryParse(revisaoCofre,out long revisao)||Console.IsInputRedirected)throw new InvalidDataException("Use terminal interativo.");
        var pedido=new PublicacaoDeCredencial(popCofre,noCofre,nomeCofre,revisao,null);
        CofreRemoto.Validar(pedido);
        Console.Error.Write("Credencial (entrada oculta, Enter confirma): ");
        var segredo=new System.Text.StringBuilder();
        while(true)
        {
            var tecla=Console.ReadKey(true);
            if(tecla.Key==ConsoleKey.Enter)break;
            if(tecla.Key==ConsoleKey.Backspace){if(segredo.Length>0)segredo.Length--;continue;}
            if(!char.IsControl(tecla.KeyChar)&&segredo.Length<8192)segredo.Append(tecla.KeyChar);
        }
        Console.Error.WriteLine();
        var envelope=CofreRemoto.Cifrar(pedido,publica,segredo.ToString(),fingerprint);
        segredo.Clear();
        using var arquivo=new StreamWriter(new FileStream(destinoCofre,FileMode.CreateNew,FileAccess.Write,FileShare.None));
        arquivo.Write(System.Text.Json.JsonSerializer.Serialize(pedido with {Envelope=envelope},PlanoDeColeta.Json));
        return 0;
    }
    if(args is ["--versao"])
    {
        Console.WriteLine(typeof(Hospedagem).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute),false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().Single().InformationalVersion.Split('+')[0]);
        return 0;
    }
    if(args is ["--estado-instalacao"])
    {
        if(!OperatingSystem.IsWindows())return 2;
        using var prazoEstado=new CancellationTokenSource(TimeSpan.FromSeconds(18));
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(await EstadoDaInstalacaoWindows.ConsultarAsync(prazoEstado.Token),PlanoDeColeta.Json));
        return 0;
    }
    if(args is ["--estado-instalacao-linux"])
    {
        if(!OperatingSystem.IsLinux())return 2;
        using var prazoEstado=new CancellationTokenSource(TimeSpan.FromSeconds(18));
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(await EstadoDaInstalacao.ConsultarLinuxAsync(prazoEstado.Token),PlanoDeColeta.Json));
        return 0;
    }
    if(args is ["--refletor"])
    {
        using var fim=new CancellationTokenSource();
        Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;fim.Cancel();};
        await QualidadeUdp.RefletirAsync(fim.Token);
        return 0;
    }
    if (args is ["--servico-windows"])
    {
        if (!OperatingSystem.IsWindows()) return 2;
        using var servico = new ServicoWindows();
        System.ServiceProcess.ServiceBase.Run(servico);
        return 0;
    }
    if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] is not ("--uma-vez" or "--verificar" or "--verificar-provisionamento" or "--local" or "--painel"))
    {
        Console.Error.WriteLine("Informe o caminho do plano JSON e opcionalmente --verificar, --verificar-provisionamento, --local, --painel ou --uma-vez.");
        return 2;
    }
    var plano = PlanoDeColeta.Abrir(args[0]);
    if (args is [_, "--verificar-provisionamento"])
    {
        if(plano.Central||plano.Pop=="local")throw new InvalidDataException("Provisionamento remoto exclusivo para sondas de POP.");
        string conexaoProvisionamento=Environment.GetEnvironmentVariable("NGS_SONDA_BANCO")??throw new InvalidDataException("Falta a conexão da sonda.");
        var cfg=new NpgsqlConnectionStringBuilder(ColetorDeServicos.ConexaoSegura(conexaoProvisionamento));
        if(cfg.Username!="ngs_pop_"+plano.Pop||cfg.SslMode!=SslMode.VerifyFull)
            throw new InvalidDataException("Use a conta exclusiva do POP com SSL Mode=VerifyFull.");
        using var prazo=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var bancos=new BancosDaSonda(cfg.ConnectionString);
        await using var sessao=await bancos.SessaoAsync(prazo.Token);
        await using var verificar=new NpgsqlCommand("""
            SELECT current_user=$1 AND pg_has_role(current_user,'ngs_coletor','MEMBER')
                AND NOT (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls)
            FROM pg_roles WHERE rolname=current_user
            """,sessao);
        verificar.Parameters.AddWithValue(cfg.Username);
        if(await verificar.ExecuteScalarAsync(prazo.Token) is not true)throw new InvalidDataException("Privilégios incompatíveis com a sonda.");
        await PlanosDistribuidos.LerAsync(sessao,plano.Pop,prazo.Token);
        Console.WriteLine($"Plano, TLS, conta e leitura do POP válidos · {plano.Sensores.Length} sensores");
        return 0;
    }
    if (args is [_, "--verificar"])
    {
        Console.WriteLine($"Plano válido · {plano.Sensores.Length} sensores");
        return 0;
    }
    if (args is [_, "--painel"])
    {
        await PainelMovel.IniciarAsync(plano.Pop);
        return 0;
    }
    using var host = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings()).Build();
    var vida = (IHostApplicationLifetime)host.Services.GetService(typeof(IHostApplicationLifetime))!;
    await host.StartAsync();
    try
    {
        if (args is [_, "--local"])
        {
            using var coletor = new ColetorDeServicos();
            var dados = await new MotorDeColeta(plano,coletor.MedirAsync).ColetarAsync(vida.ApplicationStopping);
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(dados,PlanoDeColeta.Json));
            return 0;
        }
        string conexao = Environment.GetEnvironmentVariable("NGS_SONDA_BANCO") ?? throw new InvalidDataException("Defina NGS_SONDA_BANCO.");
        Environment.SetEnvironmentVariable("NGS_SONDA_BANCO",null);
        var pasta = Path.Combine(Environment.GetEnvironmentVariable("NGS_SONDA_DADOS") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Netgatewaysaver","Sondas"),plano.Pop);
        Directory.CreateDirectory(pasta);
        return await Hospedagem.RodarAsync(plano,conexao,pasta,args is [_, "--uma-vez"],vida.ApplicationStopping);
    }
    finally { await host.StopAsync(); }
}
catch (OperationCanceledException) { return 0; }
catch (Exception e)
{
    Console.Error.WriteLine("Não foi possível executar a sonda · "+e.GetType().Name+(e is InvalidDataException ? " · "+e.Message : ""));
    return 1;
}
