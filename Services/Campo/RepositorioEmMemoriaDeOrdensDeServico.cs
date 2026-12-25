using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Campo;

public sealed class RepositorioEmMemoriaDeOrdensDeServico : IRepositorioDeOrdensDeServico
{
    private sealed class Agregado
    {
        public required OrdemDeServicoDeCampo Ordem { get; set; }
        public List<EventoDaOrdemDeServico> Historico { get; } = [];
        public List<RegistroDeExecucaoDeCampo> Execucoes { get; } = [];
        public List<EvidenciaDeCampo> Evidencias { get; } = [];
        public List<MedicaoDeCampo> Medicoes { get; } = [];
        public List<PendenciaDeCampo> Pendencias { get; } = [];
    }

    private readonly object _gate = new();
    private readonly Dictionary<Guid, Agregado> _ordens = [];

    public OrdemDeServicoDeCampo? Obter(Guid id)
    {
        lock (_gate) return _ordens.TryGetValue(id, out var item) ? item.Ordem : null;
    }

    public IReadOnlyList<OrdemDeServicoDeCampo> Listar(int quantidade, string? cursor)
    {
        if (quantidade is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(quantidade));
        lock (_gate)
        {
            var posicao = CursorDeOrdensDeServico.Interpretar(cursor);
            return _ordens.Values.Select(x => x.Ordem)
                .Where(x => CursorDeOrdensDeServico.EstaDepois(x, posicao))
                .OrderByDescending(x => x.AtualizadaEmUtc)
                .ThenBy(x => x.Id)
                .Take(quantidade)
                .ToArray();
        }
    }

    public void Criar(OrdemDeServicoDeCampo ordem, EventoDaOrdemDeServico eventoInicial)
    {
        lock (_gate)
        {
            if (_ordens.ContainsKey(ordem.Id)) throw new InvalidOperationException("A ordem já existe.");
            var agregado = new Agregado { Ordem = ordem };
            agregado.Historico.Add(eventoInicial with { Sequencia = 1 });
            _ordens.Add(ordem.Id, agregado);
        }
    }

    public void Atualizar(OrdemDeServicoDeCampo ordem, EventoDaOrdemDeServico evento) =>
        Alterar(ordem.Id, agregado =>
        {
            if (ordem.Versao <= agregado.Ordem.Versao) throw new InvalidOperationException("Conflito de versão: a ordem foi alterada por outra operação.");
            agregado.Ordem = ordem;
            agregado.Historico.Add(evento with { Sequencia = agregado.Historico.Count + 1 });
        });

    public void AdicionarExecucao(RegistroDeExecucaoDeCampo registro, EventoDaOrdemDeServico evento) =>
        Alterar(registro.OrdemDeServicoId, agregado => { agregado.Execucoes.Add(registro); agregado.Ordem = agregado.Ordem with { AtualizadaEmUtc = DateTimeOffset.UtcNow, Versao = agregado.Ordem.Versao + 1 }; agregado.Historico.Add(evento with { Sequencia = agregado.Historico.Count + 1 }); });

    public void AdicionarEvidencia(EvidenciaDeCampo evidencia, EventoDaOrdemDeServico evento) =>
        Alterar(evidencia.OrdemDeServicoId, agregado => { agregado.Evidencias.Add(evidencia); agregado.Ordem = agregado.Ordem with { AtualizadaEmUtc = DateTimeOffset.UtcNow, Versao = agregado.Ordem.Versao + 1 }; agregado.Historico.Add(evento with { Sequencia = agregado.Historico.Count + 1 }); });

    public void AdicionarMedicao(MedicaoDeCampo medicao, EventoDaOrdemDeServico evento) =>
        Alterar(medicao.OrdemDeServicoId, agregado => { agregado.Medicoes.Add(medicao); agregado.Ordem = agregado.Ordem with { AtualizadaEmUtc = DateTimeOffset.UtcNow, Versao = agregado.Ordem.Versao + 1 }; agregado.Historico.Add(evento with { Sequencia = agregado.Historico.Count + 1 }); });

    public void AdicionarPendencia(PendenciaDeCampo pendencia, EventoDaOrdemDeServico evento) =>
        Alterar(pendencia.OrdemDeServicoId, agregado => { agregado.Pendencias.Add(pendencia); agregado.Ordem = agregado.Ordem with { AtualizadaEmUtc = DateTimeOffset.UtcNow, Versao = agregado.Ordem.Versao + 1 }; agregado.Historico.Add(evento with { Sequencia = agregado.Historico.Count + 1 }); });

    public void AtualizarPendencia(PendenciaDeCampo pendencia, EventoDaOrdemDeServico evento) =>
        Alterar(pendencia.OrdemDeServicoId, agregado =>
        {
            var indice = agregado.Pendencias.FindIndex(x => x.Id == pendencia.Id);
            if (indice < 0) throw new KeyNotFoundException("Pendência não encontrada.");
            agregado.Pendencias[indice] = pendencia;
            agregado.Ordem = agregado.Ordem with { AtualizadaEmUtc = DateTimeOffset.UtcNow, Versao = agregado.Ordem.Versao + 1 };
            agregado.Historico.Add(evento with { Sequencia = agregado.Historico.Count + 1 });
        });

    public ResumoDeAtividadeDeCampo? ObterResumo(Guid id)
    {
        lock (_gate)
        {
            if (!_ordens.TryGetValue(id, out var a)) return null;
            return new(a.Ordem, a.Historico.ToArray(), a.Execucoes.ToArray(), a.Evidencias.ToArray(), a.Medicoes.ToArray(), a.Pendencias.ToArray());
        }
    }

    private void Alterar(Guid id, Action<Agregado> alteracao)
    {
        lock (_gate)
        {
            if (!_ordens.TryGetValue(id, out var agregado)) throw new KeyNotFoundException("Ordem de serviço não encontrada.");
            alteracao(agregado);
        }
    }
}
