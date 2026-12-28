using System.Net;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Snmp;

namespace Netgatewaysaver.Services.Descoberta;

public sealed record VizinhoLldpSnmp(string IndiceDaLinha, string PortaLocal, string IdentificadorDoChassi, string IdentificadorDaPorta, string NomeDoSistema, string DescricaoDoSistema, string DescricaoDaPorta, int? TipoDoIdentificadorDoChassi = null, int? TipoDoIdentificadorDaPorta = null);
public sealed record ResultadoDeInventarioSnmp(IReadOnlyList<InterfaceNormalizada> Interfaces,
    IReadOnlyList<VizinhoLldpSnmp> VizinhosLldp, IReadOnlyList<string> Avisos,
    DateTimeOffset ColetadoEmUtc, bool Simulado = false,
    IReadOnlyList<AmostraDeMetricaNormalizada>? TaxasDeInterface = null);

public sealed class ColetorDeInterfacesEVizinhosSnmpV3(ClienteSnmpV3 cliente,
    int maximoDeInterfaces = 400, int maximoDeVizinhos = 500,
    CalculadorDeTaxaDeInterface? calculadorDeTaxa = null)
{
    public async Task<ResultadoDeInventarioSnmp> ColetarAsync(IPEndPoint endpoint,
        CredenciaisSnmpV3 credenciais, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(credenciais);
        if (maximoDeInterfaces is < 1 or > 450 || maximoDeVizinhos is < 1 or > 800)
            throw new ArgumentOutOfRangeException(nameof(maximoDeInterfaces));
        DateTimeOffset agora = DateTimeOffset.UtcNow;
        var avisos = new List<string>();
        int limiteIf = maximoDeInterfaces * 22;
        int limiteIfX = maximoDeInterfaces * 19;
        int limiteLldp = maximoDeVizinhos * 12;
        var baseIf = await cliente.PercorrerAsync(endpoint, credenciais, OidsDeGerenciamentoPadrao.IfTable,
            cancellationToken, limiteIf).ConfigureAwait(false);
        var extIf = await cliente.PercorrerAsync(endpoint, credenciais, OidsDeGerenciamentoPadrao.IfXTable,
            cancellationToken, limiteIfX).ConfigureAwait(false);
        var vizinhos = await cliente.PercorrerAsync(endpoint, credenciais, OidsDeGerenciamentoPadrao.LldpRemTable,
            cancellationToken, limiteLldp).ConfigureAwait(false);
        if (baseIf.Count >= limiteIf || extIf.Count >= limiteIfX || vizinhos.Count >= limiteLldp)
            avisos.Add("Um ou mais limites de WALK foram atingidos; o inventário pode estar parcial. Aumente o limite de forma controlada ou colete por subárvore.");
        var mapa = new Dictionary<int, Dictionary<string, ValorSnmp>>();
        foreach (var variavel in baseIf.Concat(extIf))
        {
            bool tabelaEstendida = variavel.Oid.StartsWith(OidsDeGerenciamentoPadrao.IfXTable + ".", StringComparison.Ordinal);
            if (!TentarLerColunaEIndice(variavel.Oid, out string coluna, out int indice)) continue;
            if (!mapa.TryGetValue(indice, out var campos)) mapa[indice] = campos = new(StringComparer.Ordinal);
            campos[(tabelaEstendida ? "ifx:" : "if:") + coluna] = variavel.Value;
        }
        var interfaces = new List<InterfaceNormalizada>(mapa.Count);
        foreach (var (indice, campos) in mapa.OrderBy(x => x.Key))
        {
            string nome = Texto(campos, "ifx:1") ?? Texto(campos, "if:2") ?? $"ifIndex {indice}";
            string descricao = Texto(campos, "if:2") ?? string.Empty;
            int statusAdministrativo = (int)Numero(campos, "if:7");
            int status = (int)Numero(campos, "if:8");
            EstadoOperacionalDeInterface estado = statusAdministrativo switch
            {
                2 => EstadoOperacionalDeInterface.AdministrativamenteDesativada,
                3 => EstadoOperacionalDeInterface.Teste,
                _ => status switch
                {
                    1 => EstadoOperacionalDeInterface.Up,
                    2 => EstadoOperacionalDeInterface.Down,
                    3 => EstadoOperacionalDeInterface.Teste,
                    5 => EstadoOperacionalDeInterface.Dormant,
                    6 => EstadoOperacionalDeInterface.NotPresent,
                    7 => EstadoOperacionalDeInterface.LowerLayerDown,
                    _ => EstadoOperacionalDeInterface.Desconhecido
                }
            };
            ulong? altaVelocidadeMbps = NumeroNuloUlong(campos, "ifx:15");
            long? velocidadeBase = NumeroNulo(campos, "if:5");
            bool velocidadeSaturada = (!altaVelocidadeMbps.HasValue || altaVelocidadeMbps.Value == 0)
                && velocidadeBase.HasValue && velocidadeBase.Value >= uint.MaxValue;
            if (velocidadeSaturada && !avisos.Contains("ifSpeed atingiu o limite de 32 bits sem ifHighSpeed; taxas baseadas em Counter32 serão omitidas."))
                avisos.Add("ifSpeed atingiu o limite de 32 bits sem ifHighSpeed; taxas baseadas em Counter32 serão omitidas.");
            long? velocidade = altaVelocidadeMbps.HasValue && altaVelocidadeMbps.Value > 0
                && altaVelocidadeMbps.Value <= (ulong)(long.MaxValue / 1_000_000)
                ? (long)(altaVelocidadeMbps.Value * 1_000_000) : velocidadeBase;
            ulong? entrada64 = NumeroNuloUlong(campos, "ifx:6");
            ulong? saida64 = NumeroNuloUlong(campos, "ifx:10");
            ulong? entrada = entrada64 ?? NumeroNuloUlong(campos, "if:10");
            ulong? saida = saida64 ?? NumeroNuloUlong(campos, "if:16");
            ulong? errosEntrada = NumeroNuloUlong(campos, "if:14");
            ulong? errosSaida = NumeroNuloUlong(campos, "if:20");
            long? tipoInterface = NumeroNulo(campos, "if:3");
            long? mtu = NumeroNulo(campos, "if:4");
            ulong? ultimaAlteracao = NumeroNuloUlong(campos, "if:9");
            ulong? descontinuidadeContadores = NumeroNuloUlong(campos, "ifx:19");
            string? alias = Texto(campos, "ifx:18");
            string? enderecoFisico = EnderecoFisico(campos);
            interfaces.Add(new InterfaceNormalizada(indice.ToString(), nome, descricao, estado,
                velocidade, entrada, saida, errosEntrada, errosSaida, agora, "SNMPv3/IF-MIB",
                alias, tipoInterface is >= int.MinValue and <= int.MaxValue ? (int?)tipoInterface : null,
                mtu is >= int.MinValue and <= int.MaxValue ? (int?)mtu : null, enderecoFisico, ultimaAlteracao,
                entrada64.HasValue, saida64.HasValue, velocidadeSaturada, descontinuidadeContadores));
        }
        if (interfaces.Count == 0) avisos.Add("O agente não retornou linhas IF-MIB; confirme ACL, view SNMP e suporte ao IF-MIB.");
        var taxas = calculadorDeTaxa is null
            ? Array.Empty<AmostraDeMetricaNormalizada>()
            : interfaces.SelectMany(x => calculadorDeTaxa.Atualizar(endpoint.ToString(), x)).ToArray();
        if (calculadorDeTaxa is not null) avisos.AddRange(calculadorDeTaxa.DrenarAvisos());
        var mapaLldp = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
        foreach (var variavel in vizinhos)
        {
            string prefixo = OidsDeGerenciamentoPadrao.LldpRemTable + ".";
            if (!variavel.Oid.StartsWith(prefixo, StringComparison.Ordinal)) continue;
            string[] partes = variavel.Oid[prefixo.Length..].Split('.');
            if (partes.Length < 4 || !int.TryParse(partes[0], out int coluna)) continue;
            string indiceLinha = string.Join(".", partes.Skip(1));
            if (!mapaLldp.TryGetValue(indiceLinha, out var campos)) mapaLldp[indiceLinha] = campos = new();
            campos[coluna] = variavel.Value.ComoTexto();
        }
        var lldp = mapaLldp.Select(x => new VizinhoLldpSnmp(x.Key,
            x.Key.Split('.').Length >= 2 ? x.Key.Split('.')[^2] : string.Empty,
            LerCampo(x.Value, 5), LerCampo(x.Value, 7), LerCampo(x.Value, 9),
            LerCampo(x.Value, 10), LerCampo(x.Value, 8), InteiroOpcional(LerCampo(x.Value, 4)),
            InteiroOpcional(LerCampo(x.Value, 6)))).ToArray();
        if (lldp.Length == 0) avisos.Add("Nenhum objeto LLDP remoto foi retornado; LLDP pode estar desativado ou filtrado.");
        return new(interfaces, lldp, avisos, agora, false, taxas);
    }

    private static bool TentarLerColunaEIndice(string oid, out string coluna, out int indice)
    {
        coluna = string.Empty; indice = 0;
        string[] partes = oid.Split('.');
        if (partes.Length < 2 || !int.TryParse(partes[^2], out int c) || !int.TryParse(partes[^1], out indice)) return false;
        coluna = c.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return indice > 0;
    }

    private static string? Texto(IReadOnlyDictionary<string, ValorSnmp> campos, string coluna) =>
        campos.TryGetValue(coluna, out var valor) && !valor.IsMissing ? valor.ComoTexto() : null;
    private static ulong Numero(IReadOnlyDictionary<string, ValorSnmp> campos, string coluna) =>
        campos.TryGetValue(coluna, out var valor) ? valor.ComoUInt64() : 0;
    private static string? EnderecoFisico(IReadOnlyDictionary<string, ValorSnmp> campos)
    {
        if (!campos.TryGetValue("if:6", out var valor) || valor.Bytes is null || valor.Bytes.Length == 0) return null;
        return string.Join(":", valor.Bytes.Select(x => x.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static string LerCampo(IReadOnlyDictionary<int, string> campos, int coluna) =>
        campos.TryGetValue(coluna, out var valor) ? valor : string.Empty;
    private static int? InteiroOpcional(string valor) =>
        int.TryParse(valor, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int numero) ? numero : null;
    private static long? NumeroNulo(IReadOnlyDictionary<string, ValorSnmp> campos, string coluna) =>
        campos.TryGetValue(coluna, out var valor) && !valor.IsMissing ? valor.ComoInt64() : null;
    private static ulong? NumeroNuloUlong(IReadOnlyDictionary<string, ValorSnmp> campos, string coluna) =>
        campos.TryGetValue(coluna, out var valor) && !valor.IsMissing ? valor.ComoUInt64() : null;
}
