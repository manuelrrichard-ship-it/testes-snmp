using System.Net;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public interface IInterpretadorDatagramaSnmp
{
    ValueTask<NotificacaoSnmp?> InterpretarAsync(
        ReadOnlyMemory<byte> datagrama,
        IPEndPoint origem,
        CancellationToken cancellationToken = default);

    byte[]? CriarConfirmacao(ReadOnlyMemory<byte> datagrama) => null;

    void DescartarConfirmacao(ReadOnlyMemory<byte> datagrama) { }
}
