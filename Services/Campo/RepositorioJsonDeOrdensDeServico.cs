using System.Text.Json;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Campo;

public sealed class RepositorioJsonDeOrdensDeServico : IRepositorioDeOrdensDeServico
{
    private const long TamanhoMaximoDoArquivo = 100L * 1024 * 1024;
    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNameCaseInsensitive = true, MaxDepth = 32 };
    private readonly object _gate = new();
    private readonly string _caminho;
    private readonly Dictionary<Guid, ResumoDeAtividadeDeCampo> _ordens = [];

    public RepositorioJsonDeOrdensDeServico(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho)) throw new ArgumentException("Caminho obrigatório.", nameof(caminho));
        _caminho = Path.GetFullPath(caminho);
        var pasta = Path.GetDirectoryName(_caminho) ?? throw new ArgumentException("Caminho sem diretório.", nameof(caminho));
        Directory.CreateDirectory(pasta);
        Carregar();
    }

    public OrdemDeServicoDeCampo? Obter(Guid id)
    {
        lock (_gate) return _ordens.TryGetValue(id, out var resumo) ? resumo.Ordem : null;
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
            _ordens.Add(ordem.Id, new(ordem, [eventoInicial with { Sequencia = 1 }], [], [], [], []));
            try { Salvar(); }
            catch { _ordens.Remove(ordem.Id); throw; }
        }
    }

    public void Atualizar(OrdemDeServicoDeCampo ordem, EventoDaOrdemDeServico evento) =>
        Alterar(ordem.Id, x =>
        {
            if (ordem.Versao <= x.Ordem.Versao) throw new InvalidOperationException("Conflito de versão: a ordem foi alterada por outra operação.");
            return x with { Ordem = ordem, Historico = Adicionar(x.Historico, evento) };
        });
    public void AdicionarExecucao(RegistroDeExecucaoDeCampo registro, EventoDaOrdemDeServico evento) =>
        Alterar(registro.OrdemDeServicoId, x => x with { Ordem = AtualizarDataVersao(x.Ordem), Execucoes = Adicionar(x.Execucoes, registro), Historico = Adicionar(x.Historico, evento) });
    public void AdicionarEvidencia(EvidenciaDeCampo evidencia, EventoDaOrdemDeServico evento) =>
        Alterar(evidencia.OrdemDeServicoId, x => x with { Ordem = AtualizarDataVersao(x.Ordem), Evidencias = Adicionar(x.Evidencias, evidencia), Historico = Adicionar(x.Historico, evento) });
    public void AdicionarMedicao(MedicaoDeCampo medicao, EventoDaOrdemDeServico evento) =>
        Alterar(medicao.OrdemDeServicoId, x => x with { Ordem = AtualizarDataVersao(x.Ordem), Medicoes = Adicionar(x.Medicoes, medicao), Historico = Adicionar(x.Historico, evento) });
    public void AdicionarPendencia(PendenciaDeCampo pendencia, EventoDaOrdemDeServico evento) =>
        Alterar(pendencia.OrdemDeServicoId, x => x with { Ordem = AtualizarDataVersao(x.Ordem), Pendencias = Adicionar(x.Pendencias, pendencia), Historico = Adicionar(x.Historico, evento) });
    public void AtualizarPendencia(PendenciaDeCampo pendencia, EventoDaOrdemDeServico evento) =>
        Alterar(pendencia.OrdemDeServicoId, x =>
        {
            var lista = x.Pendencias.ToArray();
            var indice = Array.FindIndex(lista, item => item.Id == pendencia.Id);
            if (indice < 0) throw new KeyNotFoundException("Pendência não encontrada.");
            lista[indice] = pendencia;
            return x with { Ordem = AtualizarDataVersao(x.Ordem), Pendencias = lista, Historico = Adicionar(x.Historico, evento) };
        });

    public ResumoDeAtividadeDeCampo? ObterResumo(Guid id)
    {
        lock (_gate) return _ordens.TryGetValue(id, out var resumo) ? resumo : null;
    }

    private void Alterar(Guid id, Func<ResumoDeAtividadeDeCampo, ResumoDeAtividadeDeCampo> alterar)
    {
        lock (_gate)
        {
            if (!_ordens.TryGetValue(id, out var atual)) throw new KeyNotFoundException("Ordem de serviço não encontrada.");
            var atualizado = alterar(atual);
            _ordens[id] = atualizado;
            try { Salvar(); }
            catch { _ordens[id] = atual; throw; }
        }
    }

    private static OrdemDeServicoDeCampo AtualizarDataVersao(OrdemDeServicoDeCampo ordem) => ordem with { AtualizadaEmUtc = DateTimeOffset.UtcNow, Versao = ordem.Versao + 1 };

    private static IReadOnlyList<T> Adicionar<T>(IReadOnlyList<T> origem, T item)
    {
        var nova = new T[origem.Count + 1];
        for (var i = 0; i < origem.Count; i++) nova[i] = origem[i];
        nova[^1] = item is EventoDaOrdemDeServico evento ? (T)(object)(evento with { Sequencia = origem.Count + 1 }) : item;
        return nova;
    }

    private void Carregar()
    {
        if (!File.Exists(_caminho)) return;
        var info = new FileInfo(_caminho);
        if (info.Length > TamanhoMaximoDoArquivo) throw new InvalidDataException("Arquivo de ordens excede 100 MiB.");
        var dados = JsonSerializer.Deserialize<List<ResumoDeAtividadeDeCampo>>(File.ReadAllBytes(_caminho), Opcoes) ?? [];
        if (dados.Count > 250_000 || dados.Any(x => x is null || x.Ordem.Id == Guid.Empty || x.Historico.Count > 100_000))
            throw new InvalidDataException("Arquivo de ordens contém estrutura inválida ou excede os limites.");
        foreach (var item in dados)
        {
            if (!_ordens.TryAdd(item.Ordem.Id, item)) throw new InvalidDataException("Identificador de ordem duplicado no arquivo.");
        }
    }

    private void Salvar()
    {
        var temporario = _caminho + ".tmp-" + Guid.NewGuid().ToString("N");
        var dados = JsonSerializer.SerializeToUtf8Bytes(_ordens.Values.OrderBy(x => x.Ordem.CriadaEmUtc).ToArray(), Opcoes);
        if (dados.LongLength > TamanhoMaximoDoArquivo) throw new InvalidDataException("Limite de armazenamento de ordens atingido.");
        try
        {
            using (var arquivo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
            {
                arquivo.Write(dados);
                arquivo.Flush(true);
            }
            File.Move(temporario, _caminho, true);
        }
        finally
        {
            if (File.Exists(temporario)) File.Delete(temporario);
        }
    }
}
