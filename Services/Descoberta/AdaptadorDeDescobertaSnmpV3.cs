using System.Net;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Snmp;

namespace Netgatewaysaver.Services.Descoberta;

public sealed class AdaptadorDeDescobertaSnmpV3
    (ClienteSnmpV3 cliente, Func<string, CredenciaisSnmpV3> obterCredenciais,
    int porta = 161, int timeoutMs = 2500) : IAdaptadorDeDescoberta
{
    private const string OidDescricao = "1.3.6.1.2.1.1.1.0";
    private const string OidIdentificador = "1.3.6.1.2.1.1.2.0";
    private const string OidNome = "1.3.6.1.2.1.1.5.0";
    private const string OidTempoAtividade = "1.3.6.1.2.1.1.3.0";

    public async Task<ResultadoDeDescoberta> ConsultarAsync(AlvoDeDescoberta alvo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(alvo);
        ArgumentNullException.ThrowIfNull(alvo.Endereco);
        if (alvo.Simulado) throw new InvalidOperationException("O adaptador SNMPv3 real não aceita alvos marcados como simulados.");
        if (IPAddress.Any.Equals(alvo.Endereco) || IPAddress.IPv6Any.Equals(alvo.Endereco)
            || IPAddress.IsLoopback(alvo.Endereco) || alvo.Endereco.IsIPv6Multicast
            || alvo.Endereco.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                && alvo.Endereco.GetAddressBytes()[0] is >= 224)
            throw new ArgumentException("Endereço de gerenciamento não pode ser endereço não unicast.", nameof(alvo));
        if (string.IsNullOrWhiteSpace(alvo.Perfil) || alvo.Perfil.Length > 128)
            throw new ArgumentException("Perfil de credenciais SNMPv3 inválido.", nameof(alvo));
        if (porta is < 1 or > 65535 || timeoutMs is < 250 or > 30000)
            throw new ArgumentOutOfRangeException(nameof(porta));

        var credenciais = obterCredenciais(alvo.Perfil)
            ?? throw new InvalidOperationException("Perfil de credenciais não encontrado no cofre configurado.");
        var endpoint = new IPEndPoint(alvo.Endereco, porta);
        var variaveis = await cliente.ConsultarAsync(endpoint, credenciais,
            [OidDescricao, OidIdentificador, OidNome, OidTempoAtividade], cancellationToken, timeoutMs)
            .ConfigureAwait(false);
        var valores = variaveis.ToDictionary(x => x.Oid, x => x.Value, StringComparer.Ordinal);
        string descricao = Texto(valores, OidDescricao);
        string objectId = Texto(valores, OidIdentificador);
        string nome = Texto(valores, OidNome);
        string uptime = Texto(valores, OidTempoAtividade);
        if (string.IsNullOrWhiteSpace(descricao) || string.IsNullOrWhiteSpace(objectId))
            throw new InvalidDataException("Agente não retornou sysDescr/sysObjectID válidos.");

        var capacidades = new List<string> { "snmpv3-authpriv", "mib-ii-system", $"sysobjectid:{objectId}" };
        if (!string.IsNullOrWhiteSpace(uptime)) capacidades.Add("sysuptime-available");
        var fabricante = CatalogoDeFabricantesSnmp.Identificar(objectId);
        if (fabricante is not null) capacidades.AddRange(fabricante.PerfisMibCandidatos.Select(x => "mib-candidato:" + x));
        return new ResultadoDeDescoberta(alvo.Endereco, true,
            string.IsNullOrWhiteSpace(nome) ? alvo.Endereco.ToString() : nome,
            fabricante?.Nome ?? "Fabricante não catalogado", descricao, capacidades, DateTimeOffset.UtcNow, false);
    }

    private static string Texto(IReadOnlyDictionary<string, ValorSnmp> valores, string oid) =>
        valores.TryGetValue(oid, out var valor) && !valor.IsMissing ? valor.ComoTexto().Trim() : string.Empty;
}
