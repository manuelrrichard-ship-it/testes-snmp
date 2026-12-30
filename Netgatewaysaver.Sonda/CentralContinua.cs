using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Sensores;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal sealed class CentralContinua(PlanoDeColeta plano,string conexao,string pasta)
{
    private sealed record Equipamento(Guid Id,string Name,string Address,string Location,bool SnmpEnabled,int SnmpPort,int SnmpVersion);
    private static string Segredo(string nome) => Environment.GetEnvironmentVariable(nome)??"";
    private DispositivoInventariado Converter(Equipamento d)
    {
        var item=new DispositivoInventariado {Id=d.Id,Name=d.Name,Address=d.Address,Location=d.Location,
            SnmpPort=d.SnmpPort,SnmpVersion=d.SnmpVersion,SnmpEnabled=false};
        if (!d.SnmpEnabled || plano.CredenciaisSnmp==null || !plano.CredenciaisSnmp.TryGetValue(d.Address,out var chave)) return item;
        if (d.SnmpVersion==3)
        {
            item.SnmpV3UserName=Segredo(chave+"_USUARIO");
            item.SnmpV3AuthenticationPassword=Segredo(chave+"_AUTH");
            item.SnmpV3PrivacyPassword=Segredo(chave+"_PRIV");
            item.SnmpEnabled=item.SnmpV3UserName.Length>0 && item.SnmpV3AuthenticationPassword.Length>0 && item.SnmpV3PrivacyPassword.Length>0;
        }
        else if (d.SnmpVersion is 0 or 1)
        {
            item.Community=Segredo(chave);
            item.SnmpEnabled=item.Community.Length>0;
        }
        return item;
    }

    internal async Task ExecutarAsync(CancellationToken ct)
    {
        var cfg=new NpgsqlConnectionStringBuilder(ColetorDeServicos.ConexaoSegura(conexao,true));
        if (cfg.Username!="ngs_app") throw new InvalidDataException("A central requer a conta ngs_app.");
        Directory.CreateDirectory(pasta);
        await using var bancos=new BancosDaSonda(conexao);
        var fonte=bancos.Fonte;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var lider=await bancos.SessaoAsync(ct);
                await using var eleicao=new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended('ngs/central',43))",lider);
                if (await eleicao.ExecuteScalarAsync(ct) is true)
                {
                    var banco=new RepositorioPostgreSqlDeCadastro(fonte);
                    while (!ct.IsCancellationRequested)
                    {
                        var versao=await banco.LerAsync(ct);
                        if (versao==null)
                        {
                            await EstadoDaCentral.PublicarAsync(lider,plano.No,0,[],"Aguardando cadastro inicial",ct);
                            await Task.Delay(5000,ct);
                            continue;
                        }
                        await MonitorarAsync(versao,fonte,lider,ct);
                    }
                }
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e is not OutOfMemoryException)
            {
                string aviso=$"{DateTimeOffset.UtcNow:O} · Central indisponível · {e.GetType().Name}";
                Console.Error.WriteLine(aviso);
                await File.WriteAllTextAsync(Path.Combine(pasta,"ultima-falha.txt"),aviso,ct);
            }
            await Task.Delay(5000,ct);
        }
    }

    private async Task MonitorarAsync(CadastroPersistido registro,NpgsqlDataSource fonte,NpgsqlConnection lider,CancellationToken ct)
    {
        var mapa=JsonSerializer.Deserialize<Cadastro>(registro.Topologia)??throw new InvalidDataException();
        var dispositivos=(JsonSerializer.Deserialize<Equipamento[]>(registro.InventarioProtegido)??[]).Select(Converter).ToArray();
        var persistencia=new RepositorioPostgreSqlDeCadastro(fonte);
        var cadastro=new CadastroNoc(pasta,()=>dispositivos,mapa,null);
        var selecionados=(mapa.Descobertas??[]).Select(r=>r.Alvo).ToHashSet();
        var alvos=dispositivos.Where(x=>x.SnmpEnabled && selecionados.Contains(x.Id)).ToArray();
        var amostras=new System.Collections.Concurrent.ConcurrentDictionary<Guid,EstadoDoDispositivo>();
        var monitor=new MonitorSnmp();
        monitor.Polled+=s=>amostras[s.Id]=s;
        var autorizados=dispositivos.Where(d=>d.SnmpEnabled).Select(d=>d.Id).ToHashSet();
        var habilitados=mapa.Sondas.Where(s=>!CadastroNoc.EhSnmp(s.Tipo)||autorizados.Contains(s.Alvo)).ToArray();
        using var coletor=new ColetorDeSensores(cadastro,()=>dispositivos);
        var historico=new RepositorioPostgreSqlDeHistoricoDeSensores(fonte);
        var motor=new ServicoDeExecucaoDeSensores(coletor,historico,new MotorDeAlarmes(),12);
        using var eventos=new EventosNoc(pasta,cadastro,new RepositorioPostgreSqlDeIncidentes(fonte));
        var fluxos=new ReceptorDeFluxos(new RepositorioPostgreSqlDeFluxos(fonte));
        motor.EstadoAtualizado+=eventos.Receber;
        ConfiguracaoDeSensor[] Configuracoes()
        {
            var regras=cadastro.Resolver(mapa,motor.ConsultarEstados().ToDictionary(x=>x.SensorId));
            return habilitados.Select(s=>s.Configurar() with {Ativo=!regras[s.Id].Pausado&&!regras[s.Id].Dependente,
                Intervalo=TimeSpan.FromSeconds(regras[s.Id].Intervalo)}).ToArray();
        }
        using var vida=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token=vida.Token;
        Task[] tarefas=[motor.ExecutarAsync(Configuracoes,token),eventos.ProcessarAsync(token),
            eventos.AcompanharPopsAsync(new RepositorioDeSondas(fonte),token),eventos.DespacharAsync(token),
            fluxos.ExecutarAsync(token),
            alvos.Length==0?Task.CompletedTask:monitor.ExecutarMonitoramentoAsync(()=>alvos,token)];
        try
        {
            var publicarFluxos=DateTimeOffset.MinValue;
            var proximaLimpeza=DateTimeOffset.MinValue;
            var descobrir=DateTimeOffset.UtcNow.AddSeconds(60);
            string diagnostico="";
            while (!token.IsCancellationRequested)
            {
                foreach (var tarefa in tarefas.Where(t=>t.IsFaulted)) await tarefa;
                await using var cmd=new NpgsqlCommand("SELECT versao FROM ngs.cadastro_noc WHERE id=1",lider);
                if (await cmd.ExecuteScalarAsync(token) is not long versao || versao!=registro.Versao) return;
                if (selecionados.Count>0 && DateTimeOffset.UtcNow>=descobrir)
                {
                    descobrir=DateTimeOffset.UtcNow.AddMinutes(15);
                    try
                    {
                        var baseNovas=CadastroNoc.Sugerir(mapa,dispositivos,amostras,mapa.Descobertas!);
                        var perfis=await PerfisDeFabricante.SugerirAsync(mapa,dispositivos,mapa.Descobertas!,token);
                        var conhecidos=mapa.Sondas.Concat(baseNovas).Select(x=>(x.Alvo,x.Oid)).ToHashSet();
                        var rotulos=mapa.Sondas.Concat(baseNovas).Select(x=>(x.Alvo,x.Tipo,x.Rotulo)).ToHashSet();
                        var novas=baseNovas.Concat(perfis.Where(x=>conhecidos.Add((x.Alvo,x.Oid))&&rotulos.Add((x.Alvo,x.Tipo,x.Rotulo)))
                            .Take(Math.Max(0,2048-mapa.Sondas.Length-baseNovas.Length))).ToArray();
                        if (novas.Length>0)
                        {
                            var novo=mapa with {Sondas=[..mapa.Sondas,..novas]};
                            string json=JsonSerializer.Serialize(novo);
                            if (System.Text.Encoding.UTF8.GetByteCount(json)>8388608) throw new InvalidDataException("Cadastro acima de 8 MB.");
                            await persistencia.AtualizarAsync(registro.Versao,null,json,token);
                            return;
                        }
                        diagnostico="";
                    }
                    catch (ConflitoDeCadastroException) { return; }
                    catch (InvalidDataException e) { diagnostico=" · Descoberta pendente · "+e.Message; }
                }
                string mensagem=$"{habilitados.Length}/{mapa.Sondas.Length} sensores habilitados · {eventos.Estado}"+diagnostico;
                await EstadoDaCentral.PublicarAsync(lider,plano.No,registro.Versao,motor.ConsultarEstados(),mensagem,token);
                if (DateTimeOffset.UtcNow>=publicarFluxos)
                {
                    await FluxosDaCentral.PublicarAsync(lider,fluxos,token);
                    publicarFluxos=DateTimeOffset.UtcNow.AddSeconds(15);
                }
                if (DateTimeOffset.UtcNow>=proximaLimpeza)
                {
                    await using var remover=new NpgsqlCommand("DELETE FROM ngs.nos_coleta WHERE instante<now()-interval '30 days'",lider);
                    await remover.ExecuteNonQueryAsync(token);
                    await historico.ExpurgarAntesDeAsync(DateTimeOffset.UtcNow.AddDays(-30),token);
                    proximaLimpeza=DateTimeOffset.UtcNow.AddDays(1);
                }
                await Task.Delay(5000,token);
            }
        }
        finally
        {
            await vida.CancelAsync();
            try { await Task.WhenAll(tarefas); } catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            motor.EstadoAtualizado-=eventos.Receber;
        }
    }
}

internal static class Hospedagem
{
    internal static async Task<int> RodarAsync(PlanoDeColeta plano,string conexao,string pasta,bool umaVez,CancellationToken ct)
    {
        var sonda=new ServicoDePop(plano,conexao,pasta);
        if(umaVez) return await sonda.ExecutarAsync(true,ct);
        var descoberta=DescobertaAgendada.Abrir(pasta);
        if(!plano.Central && descoberta==null) return await sonda.ExecutarAsync(false,ct);
        using var vida=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var coleta=sonda.ExecutarAsync(false,vida.Token);
        List<Task> executores=[coleta];
        if(descoberta!=null) executores.Add(descoberta.ExecutarAsync(vida.Token));
        if(plano.Central)
        {
            var central=new CentralContinua(plano,conexao,Path.Combine(pasta,"central"));
            executores.Add(central.ExecutarAsync(vida.Token));
            executores.Add(AgendaEntrePops.RodarAsync(conexao,vida.Token));
            executores.Add(EnvioDeRelatorios.RodarAsync(conexao,vida.Token));
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NGS_API_BIND")))
                executores.Add(ApiDeOperacao.ServirAsync(conexao,vida.Token));
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NGS_API_SSO_BIND")))
                executores.Add(ApiDeOperacao.ServirAsync(conexao,vida.Token,true));
        }
        var primeira=await Task.WhenAny(executores);
        await vida.CancelAsync();
        try { await Task.WhenAll(executores); } catch (OperationCanceledException) when (vida.IsCancellationRequested) { }
        await primeira;
        return await coleta;
    }
}
