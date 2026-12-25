using System.Net;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Services.Integracoes.Fabricantes;

public sealed class AdaptadorSnmpV3Generico : IAdaptadorDeEquipamento
{
    private const string OidDescricao = "1.3.6.1.2.1.1.1.0";
    private const string OidIdentificador = "1.3.6.1.2.1.1.2.0";
    private const string OidNome = "1.3.6.1.2.1.1.5.0";
    private const string OidTempoAtividade = "1.3.6.1.2.1.1.3.0";
    private readonly ClienteSnmpV3 _cliente;
    private readonly Func<string, CredenciaisSnmpV3> _obterCredenciais;

    public AdaptadorSnmpV3Generico(ClienteSnmpV3 cliente,
        Func<string, CredenciaisSnmpV3> obterCredenciais)
    {
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
        _obterCredenciais = obterCredenciais ?? throw new ArgumentNullException(nameof(obterCredenciais));
    }

    public string Identificador => "snmpv3-mib2-generico";
    public string Fabricante => "Multifabricante";

    public IReadOnlyCollection<CapacidadeDeAdaptador> Capacidades { get; } =
    [
        new("system-mib2", "Identificação básica por MIB-II: sysDescr, sysObjectID, sysName e sysUpTime.",
            new HashSet<ProtocoloDeGerenciamento> { ProtocoloDeGerenciamento.SnmpV3 },
            EstadoDoAdaptador.Experimental)
    ];

    public bool Reconhece(IdentidadeDeEquipamento identidade) =>
        identidade is not null && string.Equals(identidade.Fabricante, "Desconhecido", StringComparison.OrdinalIgnoreCase);

    public async Task<ResultadoDeDescobertaDeEquipamento> DescobrirIdentidadeAsync(
        ContextoDeConexaoDeEquipamento contexto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (contexto.Protocolo != ProtocoloDeGerenciamento.SnmpV3)
            throw new NotSupportedException("O adaptador genérico exige SNMPv3 autenticado e criptografado.");
        if (!IPAddress.TryParse(contexto.Endereco, out var endereco))
            throw new ArgumentException("Informe o endereço IP de gerenciamento do equipamento.", nameof(contexto));
        if (contexto.Porta is < 1 or > 65535 || contexto.Timeout < TimeSpan.FromMilliseconds(250) ||
            contexto.Timeout > TimeSpan.FromSeconds(30))
            throw new ArgumentOutOfRangeException(nameof(contexto), "Porta ou timeout inválidos.");
        if (string.IsNullOrWhiteSpace(contexto.PerfilDeCredencial) || contexto.PerfilDeCredencial.Length > 128)
            throw new ArgumentException("Perfil de credencial inválido.", nameof(contexto));

        var credenciais = _obterCredenciais(contexto.PerfilDeCredencial)
            ?? throw new InvalidOperationException("O cofre não retornou credenciais para o perfil solicitado.");
        var endpoint = new IPEndPoint(endereco, contexto.Porta);
        var timeoutMs = (int)Math.Ceiling(contexto.Timeout.TotalMilliseconds);
        var variaveis = await _cliente.ConsultarAsync(endpoint, credenciais,
            [OidDescricao, OidIdentificador, OidNome, OidTempoAtividade], cancellationToken, timeoutMs)
            .ConfigureAwait(false);
        var valores = variaveis.ToDictionary(x => x.Oid, x => x.Value, StringComparer.Ordinal);
        string descricao = ObterTexto(valores, OidDescricao);
        string objectId = ObterTexto(valores, OidIdentificador);
        string nome = ObterTexto(valores, OidNome);
        string uptime = ObterTexto(valores, OidTempoAtividade);
        if (string.IsNullOrWhiteSpace(descricao) || string.IsNullOrWhiteSpace(objectId))
            throw new InvalidDataException("O agente SNMPv3 não retornou sysDescr ou sysObjectID válidos.");

        var identidade = new IdentidadeDeEquipamento("Desconhecido", "Agente SNMP MIB-II",
            objectId, descricao, null, string.IsNullOrWhiteSpace(nome) ? contexto.Endereco : nome);
        var avisos = new List<string>
        {
            "Identificação genérica concluída. A identificação do fabricante/modelo requer adaptador ou catálogo de sysObjectID validado.",
            "sysDescr é texto fornecido pelo agente e não deve ser usado isoladamente como prova de identidade."
        };
        if (!string.IsNullOrWhiteSpace(uptime)) avisos.Add($"sysUpTime informado pelo agente: {uptime} centésimos de segundo.");
        return new ResultadoDeDescobertaDeEquipamento(identidade, DateTimeOffset.UtcNow,
            Identificador, "1.0.0", avisos);
    }

    private static string ObterTexto(IReadOnlyDictionary<string, ValorSnmp> valores, string oid) =>
        valores.TryGetValue(oid, out var valor) && !valor.IsMissing ? valor.ComoTexto().Trim() : string.Empty;
}
