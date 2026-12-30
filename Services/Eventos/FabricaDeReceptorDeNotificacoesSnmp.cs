using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed record ReceptorSnmpPreparado(MotorDeSegurancaSnmpV3 Motor, ReceptorDeNotificacoesSnmpUdp Receptor) : IDisposable, IAsyncDisposable
{
    public void Dispose() => Motor.Dispose();
    public ValueTask DisposeAsync() => Motor.DisposeAsync();
}

public static class FabricaDeReceptorDeNotificacoesSnmp
{
    public static async Task<ReceptorSnmpPreparado> CriarAsync(
        ConfiguracaoDoReceptorSnmpUdp configuracao,
        IReadOnlySet<string> comunidadesV1V2c,
        IProcessadorDeNotificacoesSnmp processador,
        string caminhoDoEstadoDoMotor,
        uint numeroEnterpriseDaOrganizacao,
        Func<MotorDeSegurancaSnmpV3, IEnumerable<PerfilDeRecepcaoSnmpV3>> criarPerfisV3,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(comunidadesV1V2c);
        ArgumentNullException.ThrowIfNull(processador);
        ArgumentNullException.ThrowIfNull(criarPerfisV3);
        var motor = await MotorDeSegurancaSnmpV3.InicializarAsync(caminhoDoEstadoDoMotor, numeroEnterpriseDaOrganizacao, cancellationToken).ConfigureAwait(false);
        try
        {
            var interpretadorV1V2c = new InterpretadorDatagramaSnmpV1V2c(comunidadesV1V2c);
            var interpretadorV3 = new InterpretadorDatagramaSnmpV3(motor, criarPerfisV3(motor));
            var multiversao = new InterpretadorDatagramaSnmpMultiversao(interpretadorV1V2c, interpretadorV3);
            var receptor = new ReceptorDeNotificacoesSnmpUdp(configuracao, multiversao, processador);
            return new ReceptorSnmpPreparado(motor, receptor);
        }
        catch
        {
            await motor.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
