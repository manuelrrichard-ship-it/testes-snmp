using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Services.Eventos;
using Netgatewaysaver.Services.Notificacoes;

namespace Netgatewaysaver.Noc;

internal sealed partial class EventosNoc
{
    private readonly Dictionary<string,bool> contatos = [];
    private volatile string? erroSondas;

    internal async Task AcompanharPopsAsync(RepositorioDeSondas banco,CancellationToken ct)
    {
        using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                IReadOnlyList<CicloDePop> atuais = await banco.ConsultarAsync(null,default,default,ct);
                foreach (CicloDePop ciclo in atuais)
                {
                    await VerificarContatoAsync(ciclo,DateTimeOffset.UtcNow,ct);
                }
                erroSondas = null;
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e is not OutOfMemoryException)
            {
                erroSondas = "Falha no acompanhamento de sondas · "+e.GetType().Name;
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    internal async Task VerificarContatoAsync(CicloDePop ciclo,DateTimeOffset agora,CancellationToken ct)
    {
        bool atual = ciclo.Atual(agora);
        if (contatos.TryGetValue(ciclo.Pop,out bool antes) && antes == atual)
        {
            return;
        }
        string titulo = "POP "+ciclo.Pop;
        string mensagem = "Sem contato com a sonda do "+titulo+".";
        EventoSyslog evento = new EventoSyslog(Guid.NewGuid(),agora,null,"pop:"+ciclo.Pop,titulo,
            "sonda",null,"contato",1,SeveridadeSyslog.Critico,mensagem,new Dictionary<string,string>(),"sonda");
        IncidenteDeRede? ativo = await Incidentes.ObterAtivoPorChaveAsync(ServicoDeIncidentes.CriarChave(evento),ct);
        if (atual && ativo != null)
        {
            mensagem = "Coleta retomada no "+titulo+" pelo nó "+ciclo.No+".";
            await Incidentes.SalvarAsync(ativo with
            {
                Estado = EstadoDeIncidente.Resolvido,AtualizadoEmUtc = agora,ResolvidoEmUtc = agora,
                Versao = ativo.Versao + 1,
                Historico = [.. ativo.Historico,new(agora,"monitor-pop","Resolvido",mensagem)]
            },ativo.Versao,ct);
        }
        else if (!atual && ativo == null)
        {
            await motor.RegistrarEventoAsync(evento,EstadoDeSensor.Critico,"monitor-pop",ct);
        }
        else
        {
            contatos[ciclo.Pop] = atual;
            return;
        }
        contatos[ciclo.Pop] = atual;
        NotificacaoOperacional aviso = new NotificacaoOperacional(Guid.NewGuid(),agora,ciclo.Pop,atual ?
            SeveridadeDeNotificacao.Informativa : SeveridadeDeNotificacao.Critica,titulo,mensagem,new Dictionary<string,string>());
        await adicionais.AvisarAsync(aviso,ct);
    }
}
