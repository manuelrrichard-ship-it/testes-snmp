using System.Net;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Eventos;

namespace Netgatewaysaver.Noc;

internal sealed class EntradasDeEventos(ServicoDeIncidentes motor)
{
    private volatile string? erro;
    public string? Erro => erro;
    public Task ExecutarAsync(CancellationToken ct) => Task.WhenAll(EscutarAsync("SYSLOG",ct),EscutarAsync("TRAP",ct));
    private async Task EscutarAsync(string protocolo,CancellationToken ct)
    {
        string? local = Environment.GetEnvironmentVariable("NGS_"+protocolo+"_BIND");
        if (string.IsNullOrWhiteSpace(local)) return;
        try
        {
            var destino = IPEndPoint.Parse(local);
            var permitidos = (Environment.GetEnvironmentVariable("NGS_"+protocolo+"_SOURCES") ?? "")
                .Split(',',StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(IPAddress.Parse).ToHashSet();
            if (destino.Port < 1024 || destino.Address.Equals(IPAddress.Any) || destino.Address.Equals(IPAddress.IPv6Any) ||
                destino.Address.IsIPv4MappedToIPv6 || permitidos.Count is 0 or > 256 ||
                permitidos.Any(ip => ip.AddressFamily != destino.AddressFamily)) throw new InvalidDataException();
            if (protocolo == "SYSLOG")
            {
                await new ReceptorSyslogUdp().ExecutarAsync(destino.Address,destino.Port,permitidos,async (evento,token) =>
                {
                    if (evento.DadosSimulados || evento.Severidade > SeveridadeSyslog.Aviso) return;
                    await motor.RegistrarEventoAsync(evento,evento.Severidade <= SeveridadeSyslog.Erro ?
                        EstadoDeSensor.Critico : EstadoDeSensor.Aviso,"syslog",token);
                },ct);
                return;
            }
            var comunidade = Environment.GetEnvironmentVariable("NGS_TRAP_COMUNIDADE");
            if (string.IsNullOrWhiteSpace(comunidade)) throw new InvalidDataException();
            var receptor = new ReceptorDeNotificacoesSnmpUdp(new(destino,OrigensPermitidas:permitidos),
                new InterpretadorDatagramaSnmpV1V2c(new HashSet<string> { comunidade }),new ProcessadorDeNotificacoesSnmp(motor));
            await receptor.ExecutarAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested) { erro = protocolo+" indisponível. Confira IP, porta e origens."; }
    }
}
