using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc
{
    internal interface IEventosNoc
    {
        string Estado { get; }

        Task DespacharAsync(CancellationToken ct);
        void Dispose();
        Task ProcessarAsync(CancellationToken ct);
        void Receber(EstadoAtualDeSensor estado);
    }
}