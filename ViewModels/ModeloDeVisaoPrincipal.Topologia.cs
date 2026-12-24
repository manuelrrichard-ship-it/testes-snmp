using System.Diagnostics;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal
{
    private readonly Dictionary<(uint Src, uint Dst), long> _flowBytes = new();
    private long _flowTimestamp;
    private int _topologyTick;

    [ObservableProperty] private GrafoDeTopologia? _topology;
    [ObservableProperty] private string _topologyStatus = "Montando o diagrama…";

    private void AtualizarCicloDeTopologia()
    {
        if (++_topologyTick % 3 != 0) return;

        long now = Stopwatch.GetTimestamp();
        double dt = _flowTimestamp == 0 ? 0 : Stopwatch.GetElapsedTime(_flowTimestamp, now).TotalSeconds;
        _flowTimestamp = now;

        var flows = new List<ConstrutorDeTopologia.TaxaDeFluxo>();
        if (_capture.EstaExecutando)
        {
            foreach (var flow in _capture.ObterFluxos())
            {
                var key = (UtilitarioIp.ConverterParaInteiro(flow.Src), UtilitarioIp.ConverterParaInteiro(flow.Dst));
                _flowBytes.TryGetValue(key, out long previous);
                _flowBytes[key] = flow.Bytes;

                double bps = dt > 0 && flow.Bytes >= previous ? (flow.Bytes - previous) * 8 / dt : 0;
                flows.Add(new ConstrutorDeTopologia.TaxaDeFluxo(flow.Src, flow.Dst, flow.Bytes, bps));
            }
        }
        else
        {
            _flowBytes.Clear();
        }

        var graph = ConstrutorDeTopologia.Construir(
            Devices.ToList(), _lastAdapter?.Info, _capture.ObterVizinhos(), flows, ip => _resolver.TentarObterDoCache(ip));
        Topology = graph;

        foreach (var node in graph.Nodes.Where(n => n.Kind == TipoDeNoTopologico.Host).Take(10))
        {
            if (IPAddress.TryParse(node.Id, out var ip) && _resolver.TentarObterDoCache(ip) is null)
                _ = _resolver.ResolverAsync(ip);
        }

        int flowEdges = graph.Edges.Count(e => !e.IsLink);
        TopologyStatus = $"{graph.Nodes.Count} dispositivos, {graph.Edges.Count - flowEdges} ligações físicas, {flowEdges} fluxos de tráfego."
                         + (_capture.EstaExecutando ? "" : " Ligue a escuta em Protocolos ou Interfaces para ver o tráfego entre os dispositivos.");
    }
}
