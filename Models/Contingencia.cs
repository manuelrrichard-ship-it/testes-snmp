namespace Netgatewaysaver.Models;

public sealed record ResultadoDeSimulacaoDeContingencia(
    bool EnlaceEncontrado,
    bool EnlaceNoCaminhoPrincipal,
    CaminhoDeRoteamento? CaminhoPrincipal,
    CaminhoDeRoteamento? CaminhoAlternativo,
    IReadOnlyList<ImpactoDePrefixo> PrefixosRelacionados,
    IReadOnlyList<string> Observacoes,
    string Resumo);

public sealed record ImpactoDePrefixo(
    string Prefixo,
    string PeerAfetado,
    int QuantidadeDePeersAlternativos,
    string Avaliacao);
