using System.Threading.Channels;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Eventos;
using Netgatewaysaver.Services.Notificacoes;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

internal sealed partial class EventosNoc : IDisposable
{
    private readonly Channel<EstadoAtualDeSensor> fila = Channel.CreateBounded<EstadoAtualDeSensor>(8192);
    private readonly Dictionary<Guid, EstadoDeSensor> ultimo = [];
    internal readonly IRepositorioDeIncidentes Incidentes;
    private readonly ServicoDeIncidentes motor;
    private readonly CadastroNoc cadastro;
    private readonly CanaisOperacionais adicionais;
    private readonly EntradasDeEventos entradas;
    public void Dispose() => adicionais.Dispose();
    private volatile string? erro;
    public string Estado => erro ?? erroSondas ?? entradas.Erro ?? ((!adicionais.TemCorreio ? "SMTP desativado" : "SMTP configurado") + (adicionais.Ativo ? " · canais adicionais configurados" : ""));
    public EventosNoc(string pasta, CadastroNoc cadastro, IRepositorioDeIncidentes? repositorio = null)
    {
        this.cadastro = cadastro;
        Incidentes = repositorio ?? new RepositorioJsonDeIncidentes(Path.Combine(pasta, "incidentes.json"));
        motor = new(Incidentes);
        entradas = new(motor);
        adicionais = new(pasta,noc:true);
    }
    public void Receber(EstadoAtualDeSensor estado)
    {
        if (!fila.Writer.TryWrite(estado)) erro = "Fila de eventos cheia. Verifique o armazenamento.";
    }
    public Task DespacharAsync(CancellationToken ct) => Task.WhenAll(adicionais.ExecutarAsync(ct), entradas.ExecutarAsync(ct));
    public async Task ProcessarAsync(CancellationToken ct)
    {
        await foreach (var estado in fila.Reader.ReadAllAsync(ct))
        {
            var s = cadastro.Atual.Sondas.FirstOrDefault(x => x.Id == estado.SensorId);
            if (s == null || estado.DadosSimulados || estado.Estado == EstadoDeSensor.SemDados && estado.FalhasConsecutivas < 3 ||
                ultimo.GetValueOrDefault(s.Id) == estado.Estado) continue;
            try
            {
                var sev = estado.Estado == EstadoDeSensor.Critico ? SeveridadeSyslog.Critico : SeveridadeSyslog.Aviso;
                var evento = new EventoSyslog(Guid.NewGuid(), DateTimeOffset.UtcNow, null, s.Alvo.ToString(), s.Rotulo,
                    "sensor", null, s.Id.ToString(), 1, sev, $"{s.Tipo} · {s.Rotulo}", new Dictionary<string, string>(), "sensor");
                string chave = ServicoDeIncidentes.CriarChave(evento);
                var ativo = await Incidentes.ObterAtivoPorChaveAsync(chave, ct);
                bool recuperou = estado.Estado == EstadoDeSensor.Saudavel;
                if (recuperou && ativo == null) { ultimo[s.Id] = estado.Estado; continue; }
                if (recuperou)
                {
                    var item = ativo!;
                    var agora = DateTimeOffset.UtcNow;
                    await Incidentes.SalvarAsync(item with
                    {
                        Estado = EstadoDeIncidente.Resolvido,
                        AtualizadoEmUtc = agora,
                        ResolvidoEmUtc = agora,
                        Versao = item.Versao + 1,
                        Historico = [.. item.Historico, new(agora, "motor-sensores", "Resolvido", "Leitura válida dentro dos limites.")]
                    }, item.Versao, ct);
                }
                else await motor.RegistrarEventoAsync(evento, estado.Estado == EstadoDeSensor.SemDados ?
                    EstadoDeSensor.Aviso : estado.Estado, "motor-sensores", ct);
                if (adicionais.Ativo)
                {
                    var nivel = recuperou ? SeveridadeDeNotificacao.Informativa : estado.Estado == EstadoDeSensor.Critico ?
                        SeveridadeDeNotificacao.Critica : SeveridadeDeNotificacao.Aviso;
                    var aviso = new NotificacaoOperacional(Guid.NewGuid(), DateTimeOffset.UtcNow, s.Alvo.ToString(), nivel,
                        $"{s.Rotulo} · {estado.Estado}", $"{s.Tipo} · {estado.ValorAtual} · {estado.Mensagem}",
                        new Dictionary<string, string>());
                    await adicionais.AvisarAsync(aviso, ct);
                }
                ultimo[s.Id] = estado.Estado;
            }
            catch (Exception e) when (e is not OperationCanceledException) { erro = "Erro ao registrar eventos · " + e.GetType().Name; }
        }
    }
}
