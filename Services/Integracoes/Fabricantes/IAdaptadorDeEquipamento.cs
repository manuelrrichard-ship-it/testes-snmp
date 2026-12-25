using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Integracoes.Fabricantes;

public interface IAdaptadorDeEquipamento
{
    string Identificador { get; }
    string Fabricante { get; }
    IReadOnlyCollection<CapacidadeDeAdaptador> Capacidades { get; }
    bool Reconhece(IdentidadeDeEquipamento identidade);
    Task<ResultadoDeDescobertaDeEquipamento> DescobrirIdentidadeAsync(
        ContextoDeConexaoDeEquipamento contexto, CancellationToken cancellationToken = default);
}

public interface IRegistroDeAdaptadoresDeEquipamento
{
    IReadOnlyList<IAdaptadorDeEquipamento> Listar();
    IAdaptadorDeEquipamento? Selecionar(IdentidadeDeEquipamento identidade);
}

public sealed class RegistroDeAdaptadoresDeEquipamento : IRegistroDeAdaptadoresDeEquipamento
{
    private readonly IReadOnlyList<IAdaptadorDeEquipamento> _adaptadores;

    public RegistroDeAdaptadoresDeEquipamento(IEnumerable<IAdaptadorDeEquipamento> adaptadores)
    {
        ArgumentNullException.ThrowIfNull(adaptadores);
        _adaptadores = adaptadores.ToArray();
        if (_adaptadores.Any(x => x is null) || _adaptadores.Select(x => x.Identificador).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _adaptadores.Count)
            throw new ArgumentException("Adaptadores nulos ou identificadores duplicados.", nameof(adaptadores));
    }

    public IReadOnlyList<IAdaptadorDeEquipamento> Listar() => _adaptadores;

    public IAdaptadorDeEquipamento? Selecionar(IdentidadeDeEquipamento identidade) =>
        _adaptadores.FirstOrDefault(x => x.Reconhece(identidade));
}
