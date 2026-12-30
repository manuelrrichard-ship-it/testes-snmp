using System.Diagnostics;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Services.Notificacoes;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal sealed class ServicoDePop(PlanoDeColeta plano,string conexao,string pasta)
{
    private readonly Dictionary<string,(string Estado,DateTimeOffset Desde,DateTimeOffset? Envio)> alertas = [];
    private GatilhosDePop gatilhos=new(plano.Intervalo);
    private readonly HashSet<string> escalados=[];
    private Dictionary<string,PoliticaDePop> politicas = [];
    private readonly SortedSet<DateTimeOffset> consolidar = [];
    private DateTimeOffset limpar;
    private DateTimeOffset relatorio;

    private Medicao Aplicar(Medicao m)
    {
        if (!politicas.TryGetValue(m.Id,out var p)) return m;
        var alterado = m with {Min=p.Minimo??m.Min,Max=p.Maximo??m.Max};
        if (alterado.Min<=alterado.Max || alterado.Min==null || alterado.Max==null) return alterado;
        Console.Error.WriteLine("Limites incompatíveis com o plano · "+m.Id);
        return m;
    }

    internal async Task<int> ExecutarAsync(bool umaVez,CancellationToken ct)
    {
        await using var bancos=new BancosDaSonda(conexao);
        var fonte=bancos.Fonte;
        var banco = new RepositorioDeSondas(fonte);
        var agenda=new AgendaDeRelatorios(plano,pasta);
        var original=plano;
        using var cofre=CofreRemoto.Abrir(plano,pasta);
        bool gerenciado=!plano.Central && plano.Pop!="local" &&
            Environment.GetEnvironmentVariable("NGS_PLANOS_REMOTOS")=="1";
        var alvos=(Environment.GetEnvironmentVariable("NGS_PLANO_ALVOS")??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var distribuicao=new EstadoDaDistribuicao(Estado:gerenciado?"aguardando":"local");
        using var fila = new FilaDeCiclos(pasta,plano);
        using var coletor = new ColetorDeServicos();
        using var canais = new CanaisOperacionais(pasta,true);
        using var vida = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var entregas = umaVez ? Task.CompletedTask : canais.ExecutarAsync(vida.Token);
        NpgsqlConnection? lider = null;
        async Task<(double,string)> Medir(Medicao m,CancellationToken token)
        {
            cofre?.VerificarDisponibilidade(m);
            if((m.Tipo is "email.transacao" or "email.transacao.oauth") && (umaVez || lider==null))
                throw new InvalidDataException("Transação de e-mail requer sonda titular contínua.");
            if(m.Tipo=="mqtt.roundtrip" && (umaVez || lider==null))
                throw new InvalidDataException("Eco MQTT requer sonda titular contínua.");
            if (m.Tipo!="externo.push") return await coletor.MedirAsync(m,token);
            await using var cmd=fonte.CreateCommand("""
                SELECT valor FROM ngs.entradas_externas WHERE pop=$1 AND sensor=$2
                    AND instante BETWEEN now()-($3 * interval '1 second') AND now()
                """);
            cmd.Parameters.AddWithValue(plano.Pop);
            cmd.Parameters.AddWithValue(m.Id);
            cmd.Parameters.AddWithValue(int.Parse(m.Campo,System.Globalization.CultureInfo.InvariantCulture));
            if (await cmd.ExecuteScalarAsync(token) is not double valor) throw new InvalidDataException("Entrada ausente ou expirada.");
            return (valor,m.Unidade);
        }
        async Task Desconectar()
        {
            if (lider!=null) await lider.DisposeAsync();
            lider=null;
        }
        async Task Reenviar()
        {
            foreach (var anterior in fila.Pendentes())
            {
                await RepositorioDeSondas.RegistrarCicloAsync(lider!,anterior,true,ct);
                var dia = new DateTimeOffset(anterior.Instante.UtcDateTime.Date.AddDays(1));
                if (dia<=DateTimeOffset.UtcNow) consolidar.Add(dia);
                fila.Confirmar(anterior.Instante.UtcTicks);
            }
        }
        async Task AtualizarCofreAsync(NpgsqlConnection sessao,bool titular)
        {
            if(cofre==null)return;
            try{await cofre.AtualizarAsync(sessao,titular,ct);}
            catch(Exception e) when(!ct.IsCancellationRequested&&e is not OutOfMemoryException)
            {cofre.Limpar();Console.Error.WriteLine("Cofre remoto indisponível · "+e.GetType().Name);}
        }
        async Task ConfigurarAsync(NpgsqlConnection sessao)
        {
            if(!gerenciado)return;
            PublicacaoDePlano p;
            try {p=await PlanosDistribuidos.LerAsync(sessao,original.Pop,ct);}
            catch(System.Text.Json.JsonException)
            {
                distribuicao=distribuicao with {Estado="documento inválido"};
                return;
            }
            if(p.Revisao==distribuicao.Disponivel && distribuicao.Estado!="aguardando")return;
            try
            {
                plano=PlanosDistribuidos.Aplicar(original,p.Documento,alvos);
                gatilhos=new GatilhosDePop(plano.Intervalo);
                agenda=new AgendaDeRelatorios(plano,pasta);
                alertas.Clear();escalados.Clear();
                distribuicao=new(p.Revisao,p.Revisao,p.Documento==null?"local":"aplicado");
            }
            catch(InvalidDataException)
            {
                distribuicao=distribuicao with {Disponivel=p.Revisao,Estado="rejeitado"};
                Console.Error.WriteLine("Revisão remota rejeitada pelas regras locais.");
            }
        }
        static bool Indisponivel(Exception e) => e is TimeoutException or IOException or NpgsqlException {IsTransient:true};
        try
        {
            while (!ct.IsCancellationRequested)
            {
                long inicio = Stopwatch.GetTimestamp();
                try
                {
                    if (lider==null)
                    {
                        lider = await bancos.SessaoAsync(ct);
                        await ConfigurarAsync(lider);
                        bool titular = await RepositorioDeSondas.AssumirAsync(lider,plano.Pop,ct);
                        fila.Lideranca(titular);
                        if (!titular)
                        {
                            await AtualizarCofreAsync(lider,false);
                            await NosDaRede.SinalAsync(lider,plano,false,fila.Quantidade,ct,distribuicao);
                            await Reenviar();
                            await Desconectar();
                            if (umaVez) return 3;
                            await Task.Delay(5000,ct);
                            continue;
                        }
                    }
                    await ConfigurarAsync(lider);
                    await NosDaRede.SinalAsync(lider,plano,true,fila.Quantidade,ct,distribuicao);
                    await AtualizarCofreAsync(lider,true);
                    politicas = (await banco.PoliticasAsync(plano.Pop,ct)).ToDictionary(x=>x.Sensor);
                }
                catch (Exception e) when (Indisponivel(e) && !ct.IsCancellationRequested)
                {
                    cofre?.Limpar();
                    await Desconectar();
                    Console.Error.WriteLine("Banco indisponível · "+e.GetType().Name);
                    if (!fila.EraLider)
                    {
                        if (umaVez) return 1;
                        await Task.Delay(5000,ct);
                        continue;
                    }
                }

                var instante=DateTimeOffset.UtcNow;
                var pausados=politicas.Values.Where(p=>p.PausarColeta && p.EmManutencao(instante)).Select(p=>p.Sensor).ToHashSet();
                coletor.IniciarRodada();
                var motor = new MotorDeColeta(plano with {Sensores=plano.Sensores.Select(Aplicar).ToArray()},Medir,pausados);
                var leituras = await motor.ColetarAsync(ct);
                var agora = DateTimeOffset.UtcNow;
                for(int i=0;i<leituras.Length;i++)
                    leituras[i]=gatilhos.Processar(leituras[i],politicas.GetValueOrDefault(leituras[i].Id),agora);
                var ciclo = new CicloDePop(plano.Pop,plano.No,plano.Intervalo,agora,leituras);
                fila.Guardar(ciclo);
                Console.WriteLine($"{agora:O} · {plano.Pop} · {plano.No} · {leituras.Length} leituras");
                if (lider!=null)
                {
                    try
                    {
                        await RepositorioDeSondas.RegistrarCicloAsync(lider,ciclo,false,ct);
                        fila.Confirmar(agora.UtcTicks);
                        if (!umaVez && canais.Ativo) await NotificarAsync(canais,leituras,agora,ct);
                        await Reenviar();
                        if (agora>=limpar)
                        {
                            await using var cmd = new NpgsqlCommand("""
                                DELETE FROM ngs.ciclos_pop WHERE pop=$1 AND instante IN (
                                    SELECT instante FROM ngs.ciclos_pop WHERE pop=$1 AND instante < now()-interval '31 days'
                                    ORDER BY instante LIMIT 1000
                                )
                                """,lider);
                            cmd.Parameters.AddWithValue(plano.Pop);
                            int removidos=await cmd.ExecuteNonQueryAsync(ct);
                            limpar=removidos>=1000?agora.AddMinutes(1):agora.AddHours(6);
                        }
                        var hoje = new DateTimeOffset(agora.UtcDateTime.Date);
                        if (relatorio!=hoje) { consolidar.Add(hoje); relatorio=hoje; }
                        foreach (var dia in consolidar.Take(2).ToArray())
                        {
                            await RelatorioDeSla.GerarAsync(banco,plano.Pop,pasta,dia,ct);
                            consolidar.Remove(dia);
                        }
                        if (!umaVez && consolidar.Count==0 && !fila.TemPendencias)
                        {
                            try { await agenda.ExecutarAsync(banco,canais,agora,ct); }
                            catch (Exception ex) when (!ct.IsCancellationRequested && ex is not OutOfMemoryException)
                            { Console.Error.WriteLine("Relatório pendente · "+ex.GetType().Name); }
                        }
                    }
                    catch (Exception e) when (Indisponivel(e) && !ct.IsCancellationRequested)
                    {
                        Console.Error.WriteLine("Entrega pendente · "+e.GetType().Name);
                        await Desconectar();
                    }
                }
                if (umaVez) return lider==null ? 1 : 0;
                var restante = TimeSpan.FromSeconds(plano.Intervalo)-Stopwatch.GetElapsedTime(inicio);
                if (restante>TimeSpan.Zero) await Task.Delay(restante,ct);
            }
            return 0;
        }
        finally
        {
            await Desconectar();
            await vida.CancelAsync();
            try { await entregas; } catch (OperationCanceledException) { }
        }
    }

    private async Task NotificarAsync(CanaisOperacionais canais,LeituraDePop[] dados,DateTimeOffset agora,CancellationToken ct)
    {
        foreach (var item in dados)
        {
            var p = politicas.GetValueOrDefault(item.Id);
            if (item.Estado is "Dependente" or "Pausado" || p?.EmManutencao(agora)==true)
            { alertas.Remove(item.Id); escalados.Remove(item.Id); continue; }
            bool existe = alertas.TryGetValue(item.Id,out var a);
            if (item.Estado=="OK")
            {
                if (!existe || a.Envio==null) { alertas.Remove(item.Id); continue; }
            }
            else
            {
                if (!existe || a.Estado!=item.Estado)
                {
                    alertas[item.Id]=a=(item.Estado,agora,null);
                    escalados.Remove(item.Id);
                }
                if (canais.TemPlantao && p is {Escalar:>0} && agora>=a.Desde.AddSeconds(Math.Max(p.Atraso,p.Escalar)) &&
                    !escalados.Contains(item.Id))
                {
                    if(await canais.EscalarAsync(new(Guid.NewGuid(),agora,plano.Pop,SeveridadeDeNotificacao.Critica,
                        $"Plantão · {plano.Pop} · {item.Id}",$"{item.Estado} desde {a.Desde:O} · {p.Equipe}",
                        new Dictionary<string,string>{{"equipe",p.Equipe??""}},EquipeDestino:p.Equipe),ct))
                        escalados.Add(item.Id);
                }
                if (agora<a.Desde.AddSeconds(p?.Atraso??0) ||
                    a.Envio is {} envio && (p is not {Repetir:>0} || agora<envio.AddSeconds(p.Repetir))) continue;
            }
            var nivel = item.Estado switch { "OK"=>SeveridadeDeNotificacao.Informativa,
                "Crítico"=>SeveridadeDeNotificacao.Critica, _=>SeveridadeDeNotificacao.Aviso };
            await canais.AvisarAsync(new(Guid.NewGuid(),agora,plano.Pop,nivel,
                $"{plano.Pop} · {item.Id} · {item.Estado}",$"{item.Tipo} · {item.Valor} {item.Unidade} · {item.Causa} · {p?.Equipe}",
                new Dictionary<string,string>{{"equipe",p?.Equipe??""}},EquipeDestino:p?.Equipe),ct);
            if (item.Estado=="OK")
            {
                if (escalados.Contains(item.Id))
                {
                    await canais.EscalarAsync(new(Guid.NewGuid(),agora,plano.Pop,SeveridadeDeNotificacao.Informativa,
                        $"Recuperação · {plano.Pop} · {item.Id}","Sensor normalizado.",new Dictionary<string,string>{{"equipe",p?.Equipe??""}},EquipeDestino:p?.Equipe),ct);
                    escalados.Remove(item.Id);
                }
                alertas.Remove(item.Id);
            }
            else alertas[item.Id]=(item.Estado,a.Desde,agora);
        }
    }
}
