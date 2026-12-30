using System.Collections.ObjectModel;
using System.Net;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal
{
    private const int RoutingPageIndex = 15;
    private const int SearchPageIndex = 16;
    private readonly ColetorDeRotas _routingCollector = new();
    private readonly CalculadorCaminhoMinimo _calculadorCaminho = new();
    private readonly AnalisadorDeContingencia _analisadorDeContingencia = new();
    private readonly List<EntradaDeRota> _routingEntries = [];
    private readonly List<VizinhoDeRoteamento> _routingPeers = [];
    private readonly List<LigacaoDeRoteamento> _ospfLinks = [];
    private readonly List<RotaBgp> _bgpRoutes = [];
    private readonly List<EntradaMac> _macEntries = [];
    private readonly List<EstadoDoOid> _routingOids = [];
    private readonly Dictionary<string, HashSet<ResultadoDaBuscaDeRede>> _searchIndex = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _routingCts;
    private DateTimeOffset? _routingSnapshotCapturedAt;
    private bool _routingSnapshotComplete;
    private bool _routingCollectionInProgress;

    public ObservableCollection<EntradaDeRota> RoutingEntries { get; } = [];
    public ObservableCollection<VizinhoDeRoteamento> RoutingPeers { get; } = [];
    public ObservableCollection<LigacaoDeRoteamento> OspfLinks { get; } = [];
    public ObservableCollection<RotaBgp> BgpRoutes { get; } = [];
    public ObservableCollection<EntradaMac> MacEntries { get; } = [];
    public ObservableCollection<ResultadoDaBuscaDeRede> SearchResults { get; } = [];
    public ObservableCollection<NoOid> OidRoots { get; } = [];

    [ObservableProperty] private string _routingStatus = "Cadastre equipamentos SNMP no Inventário e atualize a coleta.";
    [ObservableProperty] private string _routeOrigin = "";
    [ObservableProperty] private string _routeDestination = "";
    [ObservableProperty] private string _routeResult = "Informe origem e destino para calcular o caminho.";
    [ObservableProperty] private string _contingencyLinkFrom = "";
    [ObservableProperty] private string _contingencyLinkTo = "";
    [ObservableProperty] private string _contingencyResult = "Informe os dois roteadores do enlace a simular. A análise usa somente dados coletados.";
    [ObservableProperty] private CaminhoDeRoteamento? _calculatedPath;
    [ObservableProperty] private string _globalSearch = "";
    [ObservableProperty] private string _searchStatus = "Pesquise por IP, MAC, serial, equipamento, prefixo ou OID.";

    [RelayCommand]
    private async Task AtualizarColetaDeRotasAsync()
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, "roteamento:inventario-monitorado");
        var enabled = Devices.Where(d => d.Device.SnmpEnabled && (d.Device.SnmpVersion == 3
            ? !string.IsNullOrWhiteSpace(d.Device.SnmpV3UserName)
            : !string.IsNullOrWhiteSpace(d.Device.Community))).ToList();
        if (enabled.Count == 0)
        {
            RoutingStatus = "Nenhum equipamento com credenciais SNMP configuradas no Inventário.";
            return;
        }

        _routingCts?.Cancel();
        var coletaAtual = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        _routingCts = coletaAtual;
        _routingCollectionInProgress = true;
        CancellationToken token = coletaAtual.Token;

        try
        {
            RoutingStatus = $"Consultando {enabled.Count} equipamento(s)…";
            var routes = new List<EntradaDeRota>();
            var peers = new List<VizinhoDeRoteamento>();
            var ospfLinks = new List<LigacaoDeRoteamento>();
            var bgpRoutes = new List<RotaBgp>();
            var macEntries = new List<EntradaMac>();
            var oids = new List<EstadoDoOid>();
            var seriais = new Dictionary<DispositivoInventariado, string>();
            int ok = 0, parciais = 0;

            foreach (var row in enabled)
            {
                if (token.IsCancellationRequested) break;
                try
                {
                    var consultado = row.Device;
                    var result = await _routingCollector.ColetarAsync(consultado, token);
                    routes.AddRange(result.Routes);
                    peers.AddRange(result.BgpPeers);
                    ospfLinks.AddRange(result.OspfLinks);
                    bgpRoutes.AddRange(result.BgpRoutes);
                    macEntries.AddRange(result.MacEntries);

                    if (!string.IsNullOrWhiteSpace(result.SerialNumber) && row.Device.SerialNumber != result.SerialNumber)
                    {
                        seriais[consultado] = result.SerialNumber;
                    }

                    oids.AddRange(result.Oids);
                    if (result.Falhas == 0) ok++; else parciais++;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (ex is ExcecaoSnmp or SocketException or FormatException or ArgumentException)
                {

                    RoutingStatus = $"Falha em {row.Name}: {ex.Message}";
                }
            }

            if (token.IsCancellationRequested || !ReferenceEquals(_routingCts, coletaAtual)) return;

            _routingEntries.Clear(); _routingEntries.AddRange(routes);
            _routingPeers.Clear(); _routingPeers.AddRange(peers);
            _ospfLinks.Clear(); _ospfLinks.AddRange(ospfLinks);
            _bgpRoutes.Clear(); _bgpRoutes.AddRange(bgpRoutes);
            _macEntries.Clear(); _macEntries.AddRange(macEntries);
            _routingOids.Clear(); _routingOids.AddRange(oids);
            _routingSnapshotCapturedAt = DateTimeOffset.UtcNow;
            _routingSnapshotComplete = ok == enabled.Count;

            RoutingEntries.Clear(); foreach (var item in routes) RoutingEntries.Add(item);
            RoutingPeers.Clear(); foreach (var item in peers) RoutingPeers.Add(item);
            OspfLinks.Clear(); foreach (var item in ospfLinks) OspfLinks.Add(item);
            BgpRoutes.Clear(); foreach (var item in bgpRoutes) BgpRoutes.Add(item);
            MacEntries.Clear(); foreach (var item in macEntries) MacEntries.Add(item);
            ConstruirArvoreDeOid(oids);
            if (seriais.Count > 0 && SessaoAplicacao.UsuarioAtual.Cargo is CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes)
            {
                var linhas = Devices.ToArray();
                var novos = linhas.Select(d => seriais.TryGetValue(d.Device, out var numero)
                    ? d.Device.ComNumeroDeSerie(numero) : d.Device).ToArray();
                if (!await PersistirInventarioAsync(novos)) { RoutingStatus = FormStatus; return; }
                for (int i = 0; i < linhas.Length; i++)
                    if (linhas[i].Device != novos[i]) linhas[i].Replace(novos[i]);
            }

            int macsComInterface = macEntries.Count(m => m.InterfaceIndex > 0);
            RoutingStatus = $"{ok} consultas sem erro · {parciais} parciais · {enabled.Count - ok - parciais} falhas · {routes.Count} rotas IPv4; {ospfLinks.Count} adjacências OSPF FULL com métrica correlacionada; {peers.Count} peers BGP; {bgpRoutes.Count} rotas BGP; {macEntries.Count} MACs FDB ({macsComInterface} portas físicas mapeadas); {oids.Count} OIDs lidos. A disponibilidade depende das MIBs expostas pelo fabricante.";
        }
        finally
        {
            if (ReferenceEquals(_routingCts, coletaAtual))
            {
                _routingCts = null;
                _routingCollectionInProgress = false;
            }
            coletaAtual.Dispose();
        }
    }

    [RelayCommand]
    private void CalcularRota()
    {
        if (!MotorDeRoteamento.EhIpv4(RouteOrigin) || !MotorDeRoteamento.EhIpv4(RouteDestination))
        { RouteResult = "Origem e destino devem ser endereços IPv4 válidos. Esta versão calcula rotas IPv4."; CalculatedPath = null; return; }
        var links = new List<LigacaoDeRoteamento>(_ospfLinks);
        foreach (var route in _routingEntries)
        {
            if (route.Metric is null or <= 0) continue;
            var nextDevice = Devices.FirstOrDefault(d => d.Address.Equals(route.NextHop, StringComparison.OrdinalIgnoreCase));
            if (nextDevice is null) continue;
            var sourceDevice = Devices.FirstOrDefault(d => d.Address.Equals(route.DeviceIp, StringComparison.OrdinalIgnoreCase));
            double capacity = sourceDevice?.LastSnapshot?.Interfaces
                .FirstOrDefault(i => i.Index == route.IfIndex)?.SpeedBps ?? 0;
            links.Add(new LigacaoDeRoteamento(route.DeviceIp, route.NextHop, route.Metric.Value, capacity, route.Protocol, route.IfIndex));
        }

        var destinationRouter = _routingEntries
            .Where(route => MotorDeRoteamento.EnderecoPertenceAoPrefixo(RouteDestination, route.Destination, route.Mask))
            .OrderByDescending(route => MotorDeRoteamento.ObterPrefixoIpv4(route.Mask))
            .ThenBy(route => route.Metric ?? long.MaxValue)
            .FirstOrDefault()?.NextHop;
        string target = destinationRouter is not null && Devices.Any(d => d.Address.Equals(destinationRouter, StringComparison.OrdinalIgnoreCase)) ? destinationRouter : RouteDestination;
        var path = _calculadorCaminho.Calcular(links, RouteOrigin, target);
        CalculatedPath = path;
        RouteResult = path is null ? "Nenhum caminho foi encontrado com as rotas coletadas. Verifique vizinhanças, permissões SNMP e tabelas anunciadas." :
            $"Caminho: {path.PathText}\nCusto acumulado: {path.TotalCost}\nGargalo de capacidade conhecida: {path.CapacityText}\nOrigem dos dados: {path.Protocol}. O resultado é baseado nas rotas coletadas, não substitui a LSDB completa do OSPF.";
    }

    [RelayCommand]
    private async Task SimularContingenciaAsync()
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, "roteamento:simulacao-contingencia");
        if (_routingCollectionInProgress)
        {
            ContingencyResult = "A coleta SNMP ainda está em andamento. Aguarde a conclusão para simular sobre um snapshot consistente.";
            return;
        }
        try
        {
            var enlaces = _ospfLinks.ToArray();
            var rotas = _routingEntries.ToArray();
            var rotasBgp = _bgpRoutes.ToArray();
            string extremoA = ContingencyLinkFrom;
            string extremoB = ContingencyLinkTo;
            string origem = RouteOrigin;
            string destino = RouteDestination;
            ContingencyResult = "Calculando cenário com o snapshot coletado; nenhuma configuração será alterada nos equipamentos…";
            var resultado = await Task.Run(() => _analisadorDeContingencia.SimularFalhaDeEnlace(
                enlaces, rotas, rotasBgp, extremoA, extremoB, origem, destino));

            var linhas = new List<string> { resultado.Resumo };
            if (_routingSnapshotCapturedAt is { } instanteColeta)
            {
                var idade = DateTimeOffset.UtcNow - instanteColeta;
                linhas.Add($"Snapshot coletado em {instanteColeta.ToLocalTime():dd/MM/yyyy HH:mm:ss}; idade {idade.TotalMinutes:0.#} min.");
                if (idade > TimeSpan.FromMinutes(5))
                    linhas.Add("ATENÇÃO: snapshot com mais de 5 minutos. Atualize a coleta antes de usar o resultado em uma decisão operacional.");
            }
            else
            {
                linhas.Add("ATENÇÃO: ainda não existe snapshot de roteamento coletado nesta sessão.");
            }
            if (!_routingSnapshotComplete)
                linhas.Add("ATENÇÃO: a última coleta foi parcial; nem todos os equipamentos habilitados responderam.");

            linhas.Add(resultado.EnlaceNoCaminhoPrincipal
                ? "O enlace faz parte do caminho principal calculado."
                : "O enlace não foi confirmado como parte do caminho principal informado.");

            if (resultado.CaminhoPrincipal is not null)
                linhas.Add($"Principal antes da falha: {resultado.CaminhoPrincipal.PathText} (custo {resultado.CaminhoPrincipal.TotalCost}).");
            if (resultado.CaminhoAlternativo is not null)
                linhas.Add($"Alternativo após retirar o enlace: {resultado.CaminhoAlternativo.PathText} (custo {resultado.CaminhoAlternativo.TotalCost}; gargalo nominal {resultado.CaminhoAlternativo.CapacityText}).");

            if (resultado.PrefixosRelacionados.Count > 0)
            {
                linhas.Add("Prefixos BGP relacionados aos peers nos extremos:");
                linhas.AddRange(resultado.PrefixosRelacionados.Take(20).Select(p =>
                    $"• {p.Prefixo} · peer {p.PeerAfetado} · peers alternativos observados: {p.QuantidadeDePeersAlternativos} · {p.Avaliacao}"));
                if (resultado.PrefixosRelacionados.Count > 20)
                    linhas.Add($"Mais {resultado.PrefixosRelacionados.Count - 20} prefixo(s) omitido(s) da visualização.");
            }

            linhas.AddRange(resultado.Observacoes.Select(o => $"• {o}"));
            ContingencyResult = string.Join(Environment.NewLine, linhas);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            ContingencyResult = $"Não foi possível simular: {ex.Message}";
        }
    }

    [RelayCommand]
    private void PesquisarRede()
    {
        SearchResults.Clear();
        string q = GlobalSearch.Trim();
        if (q.Length == 0) { SearchStatus = "Digite um termo para pesquisar."; return; }
        ReconstruirIndiceDePesquisa();

        var terms = q.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        HashSet<ResultadoDaBuscaDeRede>? matches = null;
        foreach (string term in terms)
        {
            string key = term.ToLowerInvariant();
            if ((key.Contains(':') || key.Contains('-')) && MotorDeRoteamento.NormalizarMac(key).Length >= 6) key = MotorDeRoteamento.NormalizarMac(key);
            if (!_searchIndex.TryGetValue(key, out var found)) { matches = []; break; }
            if (matches is null) matches = new HashSet<ResultadoDaBuscaDeRede>(found);
            else matches.IntersectWith(found);
        }
        matches ??= [];

        if (MotorDeRoteamento.EhIpv4(q))
            foreach (var route in _routingEntries.Where(r => MotorDeRoteamento.EnderecoPertenceAoPrefixo(q, r.Destination, r.Mask)))
                matches.Add(new ResultadoDaBuscaDeRede("Rota", $"{route.Destination}/{route.Mask}", route.Device, $"Prefixo que cobre {q} · next-hop {route.NextHop} · métrica {route.Metric}"));

        foreach (var item in matches.OrderBy(r => r.Kind).ThenBy(r => r.Value)) SearchResults.Add(item);
        SearchStatus = $"{SearchResults.Count} resultado(s) no índice em memória. O índice é reconstruído a cada pesquisa para incorporar inventário, rotas, FDB, OIDs e quadros recentes.";
    }

    private void ReconstruirIndiceDePesquisa()
    {
        _searchIndex.Clear();
        void Adicionar(ResultadoDaBuscaDeRede result, params string[] terms)
        {
            foreach (string term in terms.Append(result.Kind).Where(t => !string.IsNullOrWhiteSpace(t)))
            {
                string normalized = term.Trim().ToLowerInvariant();
                AdicionarPrefixos(normalized, result);
                string compactMac = MotorDeRoteamento.NormalizarMac(normalized);
                if (compactMac.Length >= 6 && compactMac.Length <= 12) AdicionarPrefixos(compactMac, result);
                foreach (string token in normalized.Split([' ', '/', ',', ';', '(', ')'], StringSplitOptions.RemoveEmptyEntries))
                    AdicionarPrefixos(token, result);
            }
        }
        void AdicionarPrefixos(string term, ResultadoDaBuscaDeRede result)
        {
            if (term.Length < 2) return;
            int max = Math.Min(term.Length, 128);
            for (int length = 2; length <= max; length++)
            {
                string key = term[..length];
                if (!_searchIndex.TryGetValue(key, out var set)) _searchIndex[key] = set = [];
                set.Add(result);
            }
        }

        foreach (var d in Devices)
        {
            Adicionar(new ResultadoDaBuscaDeRede("Equipamento", d.Name, d.Address, $"{d.Vendor} · {d.Device.Type} · {d.Location} · serial {d.SerialNumber}"), d.Name, d.Address, d.Vendor, d.Location, d.SerialNumber, d.Device.Type);
            if (d.LastSnapshot is { } snap)
                foreach (var i in snap.Interfaces)
                    Adicionar(new ResultadoDaBuscaDeRede("Interface", i.Name, d.Address, $"ifIndex {i.Index} · {i.StatusText} · {i.SpeedText}"), i.Name, i.Alias, d.Address);
        }
        foreach (var r in _routingEntries)
            Adicionar(new ResultadoDaBuscaDeRede("Rota", $"{r.Destination}/{r.Mask}", r.Device, $"Next-hop {r.NextHop} · métrica {r.Metric} · ifIndex {r.IfIndex}"), r.Destination, r.Mask, r.NextHop, r.DeviceIp, r.Device);
        foreach (var br in _bgpRoutes)
            Adicionar(new ResultadoDaBuscaDeRede("Rota BGP", br.Prefix, br.Device, $"Peer {br.PeerAddress} · AS_PATH {br.AsPath} · LOCAL_PREF {br.LocalPref} · MED {br.Med}"), br.Prefix, br.PeerAddress, br.NextHop, br.AsPath, br.LocalPref, br.Med);
        foreach (var mac in _macEntries)
            Adicionar(new ResultadoDaBuscaDeRede("MAC FDB", mac.Mac, mac.Device,
                $"Bridge Port {mac.PortIndex} · {mac.InterfaceName} · ifIndex {mac.InterfaceIndex} · status {mac.Status}"),
                mac.Mac, mac.Device, mac.PortIndex, mac.InterfaceName, mac.InterfaceIndex.ToString());
        foreach (var p in _routingPeers)
            Adicionar(new ResultadoDaBuscaDeRede("Peer BGP", p.PeerAddress, p.Device, $"AS {p.AsNumber} · {p.State}"), p.PeerAddress, p.AsNumber, p.State, p.Device);
        foreach (var n in NeighborList)
            Adicionar(new ResultadoDaBuscaDeRede("Vizinho L2", n.Device, n.ManagementIp, $"{n.Protocol} · porta {n.Port} · MAC {n.Mac}"), n.Device, n.ManagementIp, n.Port, n.Mac, n.Protocol);
        foreach (var f in RecentFrames)
            Adicionar(new ResultadoDaBuscaDeRede("Quadro", f.Protocol, $"{f.Source} → {f.Destination}", f.Info), f.Protocol, f.Source, f.Destination, f.Info);
        foreach (var oid in _routingOids)
            Adicionar(new ResultadoDaBuscaDeRede("OID SNMP", oid.Oid, oid.Device, oid.Value), oid.Oid, oid.Value, oid.Device);
    }

    private sealed class ConstrutorNoOid(string nome, string oid)
    {
        public string Nome { get; } = nome;
        public string Oid { get; } = oid;
        public string Valor { get; set; } = "";
        public Dictionary<string, ConstrutorNoOid> Filhos { get; } = new(StringComparer.Ordinal);

        public NoOid Construir()
        {
            var filhos = Filhos.Values
                .OrderBy(filho => ulong.TryParse(filho.Nome, out ulong numero) ? numero : ulong.MaxValue)
                .Select(filho => filho.Construir())
                .ToList();
            return new NoOid(Nome, Oid, Valor, filhos);
        }
    }

    private void ConstruirArvoreDeOid(IEnumerable<EstadoDoOid> values)
    {
        OidRoots.Clear();

        const int limiteVisualizacaoPorEquipamento = 3000;
        foreach (var grupoEquipamento in values.GroupBy(item => item.Device).OrderBy(grupo => grupo.Key))
        {
            var raiz = new ConstrutorNoOid(grupoEquipamento.Key, "")
            {
                Valor = grupoEquipamento.Count() > limiteVisualizacaoPorEquipamento
                    ? $"{grupoEquipamento.Count()} OIDs · exibindo {limiteVisualizacaoPorEquipamento}"
                    : $"{grupoEquipamento.Count()} OIDs"
            };

            foreach (var item in grupoEquipamento.Take(limiteVisualizacaoPorEquipamento))
            {
                string[] partes = item.Oid.Trim('.').Split('.', StringSplitOptions.RemoveEmptyEntries);
                var atual = raiz;
                string prefixo = "";

                foreach (string parte in partes)
                {
                    prefixo = prefixo.Length == 0 ? parte : $"{prefixo}.{parte}";
                    if (!atual.Filhos.TryGetValue(parte, out var proximo))
                    {
                        proximo = new ConstrutorNoOid(parte, prefixo);
                        atual.Filhos[parte] = proximo;
                    }
                    atual = proximo;
                }

                atual.Valor = item.Value;
            }

            OidRoots.Add(raiz.Construir());
        }
    }

    [RelayCommand] private void AbrirPaginaDeRoteamento() => SelectedPage = RoutingPageIndex;
    [RelayCommand] private void AbrirPaginaDePesquisa() => SelectedPage = SearchPageIndex;
}
