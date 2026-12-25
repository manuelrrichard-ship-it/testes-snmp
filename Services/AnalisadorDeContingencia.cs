using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class AnalisadorDeContingencia
{
    public ResultadoDeSimulacaoDeContingencia SimularFalhaDeEnlace(
        IReadOnlyCollection<LigacaoDeRoteamento> enlaces,
        IReadOnlyCollection<EntradaDeRota> rotas,
        IReadOnlyCollection<RotaBgp> rotasBgp,
        string origemDoEnlace,
        string destinoDoEnlace,
        string? origemDoCaminho = null,
        string? destinoDoCaminho = null)
    {
        ArgumentNullException.ThrowIfNull(enlaces);
        ArgumentNullException.ThrowIfNull(rotas);
        ArgumentNullException.ThrowIfNull(rotasBgp);

        if (string.IsNullOrWhiteSpace(origemDoEnlace) || string.IsNullOrWhiteSpace(destinoDoEnlace))
            throw new ArgumentException("Informe os dois extremos do enlace que será simulado.");

        string falhaA = origemDoEnlace.Trim();
        string falhaB = destinoDoEnlace.Trim();
        bool enlaceEncontrado = enlaces.Any(e => MesmoEnlace(e, falhaA, falhaB));
        var observacoes = new List<string>();

        if (!enlaceEncontrado)
        {
            return new ResultadoDeSimulacaoDeContingencia(
                false, false, null, null, [],
                ["O enlace informado não aparece nas adjacências OSPF coletadas. Não é seguro inferir sua existência.",
                 "Confirme os endereços dos roteadores e se ambos expõem a MIB OSPF esperada."],
                "Simulação não executada: enlace não encontrado na topologia coletada.");
        }

        if (enlaces.Any(e => MesmoEnlace(e, falhaA, falhaB) && e.Cost <= 0))
            observacoes.Add("Foi coletada uma métrica OSPF zero ou inválida para este enlace. O RFC 2328 exige custo de saída positivo; a aresta será ignorada no cálculo.");

        CaminhoDeRoteamento? principal = null;
        CaminhoDeRoteamento? alternativo = null;
        bool enlaceNoCaminho = false;

        if (!string.IsNullOrWhiteSpace(origemDoCaminho) && !string.IsNullOrWhiteSpace(destinoDoCaminho))
        {
            principal = CalcularCaminho(enlaces, origemDoCaminho.Trim(), destinoDoCaminho.Trim());
            if (principal is not null)
            {
                enlaceNoCaminho = ContemEnlace(principal.Nodes, falhaA, falhaB);
                var enlacesDisponiveis = enlaces.Where(e => !MesmoEnlace(e, falhaA, falhaB)).ToArray();
                alternativo = CalcularCaminho(enlacesDisponiveis, origemDoCaminho.Trim(), destinoDoCaminho.Trim());
                if (!enlaceNoCaminho)
                    observacoes.Add("O enlace simulado não pertence ao caminho principal calculado para a origem e o destino informados.");
                if (alternativo is null)
                    observacoes.Add("Nenhum caminho alternativo foi encontrado no conjunto de adjacências OSPF coletadas.");
                else
                    observacoes.Add("O caminho alternativo é uma estimativa topológica baseada nas adjacências coletadas; confirme a convergência e a FIB no equipamento.");
            }
            else
            {
                observacoes.Add("Não foi possível calcular o caminho principal antes da falha; a topologia coletada pode estar incompleta ou desconexa.");
            }
        }
        else
        {
            observacoes.Add("Origem e destino do tráfego não foram informados; a análise limita-se à correlação de peers BGP e prefixos.");
        }

        var peersAfetados = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { falhaA, falhaB };
        var prefixos = rotasBgp
            .Where(r => peersAfetados.Contains(r.PeerAddress))
            .GroupBy(r => r.Prefix, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                string peer = string.Join(", ", group.Select(r => r.PeerAddress).Distinct(StringComparer.OrdinalIgnoreCase));
                int peersAlternativos = rotasBgp
                    .Where(r => r.Prefix.Equals(group.Key, StringComparison.OrdinalIgnoreCase)
                        && !peersAfetados.Contains(r.PeerAddress))
                    .Select(r => r.PeerAddress)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
                string avaliacao = peersAlternativos > 0
                    ? "Há anúncio do mesmo prefixo por outro peer; validar política BGP, next-hop e instalação na FIB."
                    : "Não foi observado outro peer anunciando este prefixo na coleta atual.";
                return new ImpactoDePrefixo(group.Key, peer, peersAlternativos, avaliacao);
            })
            .OrderBy(p => p.Prefixo, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (prefixos.Length == 0)
            observacoes.Add("Nenhuma rota BGP foi correlacionada diretamente aos endereços dos extremos. Isso não prova ausência de impacto: o peer pode estar atrás de outro enlace ou não expor a tabela consultada.");

        if (alternativo is not null && alternativo.BottleneckBps <= 0)
            observacoes.Add("A capacidade nominal de pelo menos um enlace alternativo não foi informada; não é possível validar headroom.");
        else if (alternativo is not null)
            observacoes.Add("A capacidade apresentada é nominal. Sem telemetria de utilização, QoS e capacidade reservada, não representa capacidade livre.");

        if (rotas.Count == 0)
            observacoes.Add("Nenhuma rota IPv4 da RIB foi coletada. A análise não confirma encaminhamento efetivo.");
        else
            observacoes.Add("As rotas SNMP coletadas não substituem uma leitura explícita da FIB; não declarar failover operacional sem essa confirmação.");

        string resumo = alternativo is null
            ? "Falha simulada: não foi demonstrado um caminho alternativo com os dados disponíveis."
            : $"Falha simulada: caminho alternativo calculado ({alternativo.PathText}), custo {alternativo.TotalCost}, gargalo nominal {alternativo.CapacityText}.";

        return new ResultadoDeSimulacaoDeContingencia(
            true, enlaceNoCaminho, principal, alternativo, prefixos, observacoes, resumo);
    }

    private static CaminhoDeRoteamento? CalcularCaminho(
        IEnumerable<LigacaoDeRoteamento> enlaces, string origem, string destino)
    {
        if (origem.Equals(destino, StringComparison.OrdinalIgnoreCase))
            return new CaminhoDeRoteamento([origem], 0, 0, "Local");

        var adjacencias = new Dictionary<string, List<LigacaoDeRoteamento>>(StringComparer.OrdinalIgnoreCase);
        foreach (var enlace in enlaces)
        {
            if (enlace.Cost <= 0 || string.IsNullOrWhiteSpace(enlace.From) || string.IsNullOrWhiteSpace(enlace.To)
                || enlace.From.Equals(enlace.To, StringComparison.OrdinalIgnoreCase)) continue;

            Adicionar(enlace.From, enlace);
        }

        var distancias = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { [origem] = 0 };
        var anteriores = new Dictionary<string, LigacaoDeRoteamento>(StringComparer.OrdinalIgnoreCase);
        var fila = new PriorityQueue<string, long>();
        fila.Enqueue(origem, 0);

        while (fila.TryDequeue(out string? atual, out long custoAtual))
        {
            if (atual is null || !distancias.TryGetValue(atual, out long conhecido) || conhecido != custoAtual) continue;
            if (atual.Equals(destino, StringComparison.OrdinalIgnoreCase)) break;
            if (!adjacencias.TryGetValue(atual, out var saidas)) continue;

            foreach (var enlace in saidas)
            {
                if (custoAtual > long.MaxValue - enlace.Cost) continue;
                long novoCusto = custoAtual + enlace.Cost;
                if (distancias.TryGetValue(enlace.To, out long custoAnterior) && novoCusto >= custoAnterior) continue;
                distancias[enlace.To] = novoCusto;
                anteriores[enlace.To] = enlace;
                fila.Enqueue(enlace.To, novoCusto);
            }
        }

        if (!distancias.TryGetValue(destino, out long custoTotal)) return null;
        var caminho = new List<string> { destino };
        var usados = new List<LigacaoDeRoteamento>();
        string cursor = destino;
        while (!cursor.Equals(origem, StringComparison.OrdinalIgnoreCase))
        {
            if (!anteriores.TryGetValue(cursor, out var anterior)) return null;
            usados.Add(anterior);
            cursor = anterior.From;
            caminho.Add(cursor);
        }
        caminho.Reverse();
        usados.Reverse();

        var capacidades = usados.Where(e => e.CapacityBps > 0 && double.IsFinite(e.CapacityBps))
            .Select(e => e.CapacityBps).ToArray();
        string[] protocolos = usados.Select(e => e.Protocol).Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string protocolo = protocolos.Length switch { 0 => "Desconhecido", 1 => protocolos[0], _ => "Misto" };
        return new CaminhoDeRoteamento(caminho, custoTotal, capacidades.Length == 0 ? 0 : capacidades.Min(), protocolo);

        void Adicionar(string chave, LigacaoDeRoteamento enlace)
        {
            if (!adjacencias.TryGetValue(chave, out var lista)) adjacencias[chave] = lista = [];
            lista.Add(enlace);
        }
    }

    private static bool MesmoEnlace(LigacaoDeRoteamento enlace, string a, string b) =>
        (enlace.From.Equals(a, StringComparison.OrdinalIgnoreCase) && enlace.To.Equals(b, StringComparison.OrdinalIgnoreCase))
        || (enlace.From.Equals(b, StringComparison.OrdinalIgnoreCase) && enlace.To.Equals(a, StringComparison.OrdinalIgnoreCase));

    private static bool ContemEnlace(IReadOnlyList<string> caminho, string a, string b)
    {
        for (int i = 1; i < caminho.Count; i++)
            if ((caminho[i - 1].Equals(a, StringComparison.OrdinalIgnoreCase) && caminho[i].Equals(b, StringComparison.OrdinalIgnoreCase))
                || (caminho[i - 1].Equals(b, StringComparison.OrdinalIgnoreCase) && caminho[i].Equals(a, StringComparison.OrdinalIgnoreCase)))
                return true;
        return false;
    }
}
