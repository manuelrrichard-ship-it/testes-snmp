namespace Netgatewaysaver.Security;

public static class ProtecaoSegredosAplicacao
{
    private static Netgatewaysaver.Core.Contratos.IProtecaoSegredos? _provedor;

    public static Netgatewaysaver.Core.Contratos.IProtecaoSegredos Provedor =>
        Volatile.Read(ref _provedor) ?? throw new InvalidOperationException(
            "O provedor seguro de segredos desta plataforma ainda não foi configurado.");

    public static void Configurar(Netgatewaysaver.Core.Contratos.IProtecaoSegredos provedor)
    {
        ArgumentNullException.ThrowIfNull(provedor);
        if (Interlocked.CompareExchange(ref _provedor, provedor, null) is not null)
            throw new InvalidOperationException("O provedor de segredos já foi configurado nesta execução.");
    }
}
