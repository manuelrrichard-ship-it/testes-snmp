using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Integracoes;

public interface IAdaptadorDeCrm
{
    string Fornecedor { get; }
    Task<ResultadoDeIntegracao> SincronizarServicosAsync(LoteDeDadosCorporativos lote, string chaveDeIdempotencia,
        CancellationToken cancellationToken = default);
}

public interface IAdaptadorDeMapa
{
    string Provedor { get; }
    Task<ResultadoDeTrechoGeografico> ConsultarTrechoAsync(TrechoGeograficoSolicitado trecho,
        CancellationToken cancellationToken = default);
}

public interface IAdaptadorDeInventarioDeAcesso
{
    string Fabricante { get; }
    Task<IReadOnlyList<OltInventariada>> DescobrirOltsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PortaPonInventariada>> DescobrirPortasPonAsync(Guid oltId,
        CancellationToken cancellationToken = default);
}

public sealed record MapeamentoDeIdentidadeExterna(Guid IdInterno, string Sistema, string IdExterno,
    string TipoDeEntidade, DateTime ValidoDesdeUtc, DateTime? ValidoAteUtc, string Origem);
