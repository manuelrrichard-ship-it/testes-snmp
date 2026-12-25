using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.Services.Campo;

public sealed record AtorOperacional(Guid Id, string Nome, string Perfil);

public sealed class ServicoDeOrdensDeServico
{
    private static readonly IReadOnlyDictionary<EstadoDaOrdemDeServico, EstadoDaOrdemDeServico[]> Transicoes =
        new Dictionary<EstadoDaOrdemDeServico, EstadoDaOrdemDeServico[]>
        {
            [EstadoDaOrdemDeServico.Aberta] = [EstadoDaOrdemDeServico.Atribuida, EstadoDaOrdemDeServico.Cancelada],
            [EstadoDaOrdemDeServico.Atribuida] = [EstadoDaOrdemDeServico.EmDeslocamento, EstadoDaOrdemDeServico.EmExecucao, EstadoDaOrdemDeServico.Cancelada],
            [EstadoDaOrdemDeServico.EmDeslocamento] = [EstadoDaOrdemDeServico.EmExecucao, EstadoDaOrdemDeServico.AguardandoNoc, EstadoDaOrdemDeServico.Cancelada],
            [EstadoDaOrdemDeServico.EmExecucao] = [EstadoDaOrdemDeServico.AguardandoMaterial, EstadoDaOrdemDeServico.AguardandoTerceiro, EstadoDaOrdemDeServico.AguardandoNoc, EstadoDaOrdemDeServico.Concluida],
            [EstadoDaOrdemDeServico.AguardandoMaterial] = [EstadoDaOrdemDeServico.EmExecucao, EstadoDaOrdemDeServico.AguardandoNoc, EstadoDaOrdemDeServico.Cancelada],
            [EstadoDaOrdemDeServico.AguardandoTerceiro] = [EstadoDaOrdemDeServico.EmExecucao, EstadoDaOrdemDeServico.AguardandoNoc, EstadoDaOrdemDeServico.Cancelada],
            [EstadoDaOrdemDeServico.AguardandoNoc] = [EstadoDaOrdemDeServico.EmExecucao, EstadoDaOrdemDeServico.Concluida, EstadoDaOrdemDeServico.Rejeitada],
            [EstadoDaOrdemDeServico.Concluida] = [EstadoDaOrdemDeServico.Validada, EstadoDaOrdemDeServico.Rejeitada],
            [EstadoDaOrdemDeServico.Rejeitada] = [EstadoDaOrdemDeServico.EmExecucao, EstadoDaOrdemDeServico.Cancelada],
            [EstadoDaOrdemDeServico.Validada] = [],
            [EstadoDaOrdemDeServico.Cancelada] = []
        };

    private readonly IRepositorioDeOrdensDeServico _repositorio;
    private readonly Action<string, string> _autorizar;
    private readonly Action<AtorOperacional> _validarIdentidade;
    private readonly TimeProvider _relogio;

    public ServicoDeOrdensDeServico(IRepositorioDeOrdensDeServico repositorio, TimeProvider? relogio = null)
        : this(repositorio,
            (permissao, escopo) => SessaoAplicacao.Exigir(Enum.Parse<PermissaoAplicacao>(permissao, ignoreCase: false), escopo),
            ator =>
            {
                var usuario = SessaoAplicacao.UsuarioAtual;
                if (usuario.Id != ator.Id || !string.Equals(usuario.NomeDeUsuario, ator.Nome, StringComparison.Ordinal) ||
                    !string.Equals(usuario.Cargo.ToString(), ator.Perfil, StringComparison.Ordinal))
                    throw new UnauthorizedAccessException("O ator informado não corresponde à sessão autenticada.");
            }, relogio)
    {
    }

    internal ServicoDeOrdensDeServico(IRepositorioDeOrdensDeServico repositorio,
        Action<string, string> autorizar, TimeProvider? relogio = null)
        : this(repositorio, autorizar, _ => { }, relogio)
    {
    }

    private ServicoDeOrdensDeServico(IRepositorioDeOrdensDeServico repositorio,
        Action<string, string> autorizar, Action<AtorOperacional> validarIdentidade, TimeProvider? relogio)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _autorizar = autorizar ?? throw new ArgumentNullException(nameof(autorizar));
        _validarIdentidade = validarIdentidade ?? throw new ArgumentNullException(nameof(validarIdentidade));
        _relogio = relogio ?? TimeProvider.System;
    }

    public OrdemDeServicoDeCampo Abrir(string titulo, string descricao, TipoDeAtividadeDeCampo tipo,
        AtorOperacional ator, string prioridade = "Normal", DateTimeOffset? prazoUtc = null,
        string? clienteId = null, string? circuitoId = null, string? equipamentoId = null,
        string? portaId = null, string? oltId = null, string? ctoId = null, string? enlaceId = null)
    {
        Autorizar("AbrirOrdemDeServico", "ordem:criar");
        ValidarTexto(titulo, 4, 160, nameof(titulo));
        ValidarTexto(descricao, 8, 4000, nameof(descricao));
        ValidarAtor(ator);
        if (!Enum.IsDefined(tipo)) throw new ArgumentOutOfRangeException(nameof(tipo));
        if (prazoUtc is { } prazo && prazo <= Agora) throw new ArgumentException("O prazo deve estar no futuro.", nameof(prazoUtc));
        ValidarTexto(prioridade, 3, 30, nameof(prioridade));

        var agora = Agora;
        var id = Guid.NewGuid();
        var numero = $"OS-{agora:yyyyMMdd}-{id.ToString("N")[..8].ToUpperInvariant()}";
        var ordem = new OrdemDeServicoDeCampo(id, numero, titulo.Trim(), descricao.Trim(), tipo,
            EstadoDaOrdemDeServico.Aberta, clienteId, circuitoId, equipamentoId, portaId, oltId, ctoId,
            enlaceId, ator.Id, ator.Nome, null, null, agora, agora, prazoUtc, prioridade.Trim(), 1);
        _repositorio.Criar(ordem, CriarEvento(ordem, ator, "OrdemAberta", "Ordem de serviço criada.", null, ordem.Estado));
        return ordem;
    }

    public OrdemDeServicoDeCampo Atribuir(Guid ordemId, Guid tecnicoId, string nomeTecnico, AtorOperacional ator)
    {
        Autorizar("AtribuirOrdemDeServico", $"ordem:{ordemId}:atribuir");
        ValidarAtor(ator);
        if (tecnicoId == Guid.Empty) throw new ArgumentException("Identidade do técnico inválida.", nameof(tecnicoId));
        ValidarTexto(nomeTecnico, 2, 120, nameof(nomeTecnico));
        var atual = ObterObrigatoria(ordemId);
        if (atual.Estado is not (EstadoDaOrdemDeServico.Aberta or EstadoDaOrdemDeServico.Atribuida))
            throw new InvalidOperationException("A ordem não está disponível para atribuição.");
        var nova = atual with { Estado = EstadoDaOrdemDeServico.Atribuida, TecnicoResponsavelId = tecnicoId,
            TecnicoResponsavel = nomeTecnico.Trim(), AtualizadaEmUtc = Agora, Versao = atual.Versao + 1 };
        _repositorio.Atualizar(nova, CriarEvento(nova, ator, "TecnicoAtribuido", $"Responsável atribuído: {nomeTecnico.Trim()}.", atual.Estado, nova.Estado));
        return nova;
    }

    public OrdemDeServicoDeCampo AlterarEstado(Guid ordemId, EstadoDaOrdemDeServico novoEstado,
        string justificativa, AtorOperacional ator)
    {
        ValidarAtor(ator);
        ValidarTexto(justificativa, 8, 1000, nameof(justificativa));
        var atual = ObterObrigatoria(ordemId);
        var permissao = novoEstado == EstadoDaOrdemDeServico.Validada ? "ValidarOrdemDeServico" :
            atual.TecnicoResponsavelId == ator.Id ? "AtualizarPropriaOrdemDeServico" : "AtualizarOrdemDeServico";
        Autorizar(permissao, $"ordem:{ordemId}:estado:{novoEstado}");
        if (!Enum.IsDefined(novoEstado) || !Transicoes[atual.Estado].Contains(novoEstado))
            throw new InvalidOperationException($"Transição inválida: {atual.Estado} -> {novoEstado}.");
        if (novoEstado == EstadoDaOrdemDeServico.Validada && atual.TecnicoResponsavelId == ator.Id)
            throw new UnauthorizedAccessException("O técnico responsável não pode validar a própria ordem.");
        if (novoEstado == EstadoDaOrdemDeServico.Concluida)
        {
            var resumo = _repositorio.ObterResumo(ordemId)!;
            if (resumo.Execucoes.Count == 0) throw new InvalidOperationException("Registre ao menos uma execução antes de concluir.");
            if (resumo.Pendencias.Any(p => p.ResolvidaEmUtc is null && p.Severidade is SeveridadeDaPendencia.Alta or SeveridadeDaPendencia.Critica))
                throw new InvalidOperationException("Resolva ou justifique formalmente as pendências altas/críticas antes de concluir.");
        }
        var nova = atual with { Estado = novoEstado, AtualizadaEmUtc = Agora, Versao = atual.Versao + 1 };
        _repositorio.Atualizar(nova, CriarEvento(nova, ator, "EstadoAlterado", justificativa.Trim(), atual.Estado, novoEstado));
        return nova;
    }

    public RegistroDeExecucaoDeCampo RegistrarExecucao(Guid ordemId, string atividade, string resultado,
        AtorOperacional tecnico, string? diagnostico = null, string? solucao = null,
        string? equipamentoId = null, string? portaId = null, string? circuitoId = null,
        string? ctoId = null, double? latitude = null, double? longitude = null,
        DateTimeOffset? inicioUtc = null, DateTimeOffset? fimUtc = null)
    {
        Autorizar("RegistrarExecucaoDeCampo", $"ordem:{ordemId}:execucao");
        ValidarAtor(tecnico);
        ValidarTexto(atividade, 8, 3000, nameof(atividade));
        ValidarTexto(resultado, 3, 2000, nameof(resultado));
        ValidarOpcional(diagnostico, 4000, nameof(diagnostico));
        ValidarOpcional(solucao, 4000, nameof(solucao));
        var ordem = ObterObrigatoria(ordemId);
        if (ordem.Estado is not (EstadoDaOrdemDeServico.EmExecucao or EstadoDaOrdemDeServico.AguardandoNoc or EstadoDaOrdemDeServico.AguardandoMaterial or EstadoDaOrdemDeServico.AguardandoTerceiro))
            throw new InvalidOperationException("A ordem precisa estar em execução ou aguardando uma resolução.");
        if (ordem.TecnicoResponsavelId != tecnico.Id) throw new UnauthorizedAccessException("Somente o técnico atribuído pode registrar a execução.");
        ValidarCoordenadas(latitude, longitude);
        var inicio = inicioUtc ?? Agora;
        if (inicio > Agora.AddMinutes(5) || (fimUtc.HasValue && (fimUtc.Value < inicio || fimUtc.Value > Agora.AddMinutes(5))))
            throw new ArgumentException("Intervalo de execução inválido.");
        var registro = new RegistroDeExecucaoDeCampo(Guid.NewGuid(), ordemId, tecnico.Id, tecnico.Nome,
            inicio, fimUtc, atividade.Trim(), resultado.Trim(), diagnostico?.Trim(), solucao?.Trim(),
            equipamentoId ?? ordem.EquipamentoId, portaId ?? ordem.PortaId, circuitoId ?? ordem.CircuitoId,
            ctoId ?? ordem.CtoId, latitude, longitude, null);
        _repositorio.AdicionarExecucao(registro, CriarEvento(ordem, tecnico, "ExecucaoRegistrada", atividade.Trim(), ordem.Estado, ordem.Estado));
        return registro;
    }

    public MedicaoDeCampo RegistrarMedicao(Guid ordemId, string grandeza, double valor, string unidade,
        string instrumento, string ponto, AtorOperacional ator, string? identificacaoInstrumento = null,
        string? observacao = null, Guid? execucaoId = null)
    {
        Autorizar("RegistrarMedicaoDeCampo", $"ordem:{ordemId}:medicao");
        ValidarAtor(ator);
        ValidarTexto(grandeza, 2, 100, nameof(grandeza));
        ValidarTexto(unidade, 1, 30, nameof(unidade));
        ValidarTexto(instrumento, 2, 120, nameof(instrumento));
        ValidarTexto(ponto, 2, 200, nameof(ponto));
        if (!double.IsFinite(valor)) throw new ArgumentOutOfRangeException(nameof(valor));
        var ordem = ObterObrigatoria(ordemId);
        ExigirResponsavelOuSupervisor(ordem, ator);
        ValidarExecucaoVinculada(ordemId, execucaoId);
        ValidarOpcional(identificacaoInstrumento, 160, nameof(identificacaoInstrumento));
        ValidarOpcional(observacao, 2000, nameof(observacao));
        var medicao = new MedicaoDeCampo(Guid.NewGuid(), ordemId, execucaoId, grandeza.Trim(), valor,
            unidade.Trim(), instrumento.Trim(), identificacaoInstrumento, Agora, ponto.Trim(), observacao?.Trim());
        _repositorio.AdicionarMedicao(medicao, CriarEvento(ordem, ator, "MedicaoRegistrada", $"{grandeza}: {valor} {unidade} em {ponto}.", ordem.Estado, ordem.Estado));
        return medicao;
    }

    public PendenciaDeCampo RegistrarPendencia(Guid ordemId, string descricao, SeveridadeDaPendencia severidade,
        string responsavel, AtorOperacional ator)
    {
        Autorizar("RegistrarPendenciaDeCampo", $"ordem:{ordemId}:pendencia");
        ValidarAtor(ator);
        ValidarTexto(descricao, 8, 2000, nameof(descricao));
        ValidarTexto(responsavel, 2, 120, nameof(responsavel));
        if (!Enum.IsDefined(severidade)) throw new ArgumentOutOfRangeException(nameof(severidade));
        var ordem = ObterObrigatoria(ordemId);
        ExigirResponsavelOuSupervisor(ordem, ator);
        var pendencia = new PendenciaDeCampo(Guid.NewGuid(), ordemId, descricao.Trim(), severidade,
            responsavel.Trim(), Agora, null, null, ator.Id);
        _repositorio.AdicionarPendencia(pendencia, CriarEvento(ordem, ator, "PendenciaRegistrada", descricao.Trim(), ordem.Estado, ordem.Estado));
        return pendencia;
    }

    public PendenciaDeCampo ResolverPendencia(Guid ordemId, Guid pendenciaId, string resolucao, AtorOperacional ator)
    {
        Autorizar("ResolverPendenciaDeCampo", $"ordem:{ordemId}:pendencia:{pendenciaId}:resolver");
        ValidarAtor(ator);
        ValidarTexto(resolucao, 8, 2000, nameof(resolucao));
        var ordem = ObterObrigatoria(ordemId);
        ExigirResponsavelOuSupervisor(ordem, ator);
        var resumo = _repositorio.ObterResumo(ordemId)!;
        var atual = resumo.Pendencias.FirstOrDefault(x => x.Id == pendenciaId)
            ?? throw new KeyNotFoundException("Pendência não encontrada.");
        if (atual.ResolvidaEmUtc.HasValue) throw new InvalidOperationException("A pendência já foi resolvida.");
        var resolvida = atual with { ResolvidaEmUtc = Agora, Resolucao = resolucao.Trim() };
        _repositorio.AtualizarPendencia(resolvida, CriarEvento(ordem, ator, "PendenciaResolvida", resolucao.Trim(), ordem.Estado, ordem.Estado));
        return resolvida;
    }

    internal EvidenciaDeCampo RegistrarEvidencia(Guid ordemId, TipoDeEvidenciaDeCampo tipo,
        string nomeOriginal, string nomeArmazenado, string contentType, long tamanhoBytes,
        string sha256, AtorOperacional ator, Guid? execucaoId = null, string classificacao = "Operacional")
    {
        Autorizar("RegistrarEvidenciaDeCampo", $"ordem:{ordemId}:evidencia");
        ValidarAtor(ator);
        return RegistrarEvidenciaInterno(ordemId, tipo, nomeOriginal, nomeArmazenado, contentType,
            tamanhoBytes, sha256, ator, execucaoId, classificacao);
    }

    private EvidenciaDeCampo RegistrarEvidenciaInterno(Guid ordemId, TipoDeEvidenciaDeCampo tipo,
        string nomeOriginal, string nomeArmazenado, string contentType, long tamanhoBytes,
        string sha256, AtorOperacional ator, Guid? execucaoId, string classificacao)
    {
        ValidarTexto(nomeOriginal, 1, 255, nameof(nomeOriginal));
        ValidarTexto(nomeArmazenado, 1, 255, nameof(nomeArmazenado));
        ValidarTexto(contentType, 3, 120, nameof(contentType));
        ValidarTexto(classificacao, 3, 40, nameof(classificacao));
        if (!Enum.IsDefined(tipo) || tamanhoBytes is < 1 or > 50 * 1024 * 1024 ||
            sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
            throw new ArgumentException("Metadados de evidência inválidos.");
        var ordem = ObterObrigatoria(ordemId);
        ExigirResponsavelOuSupervisor(ordem, ator);
        ValidarExecucaoVinculada(ordemId, execucaoId);
        var evidencia = new EvidenciaDeCampo(Guid.NewGuid(), ordemId, execucaoId, tipo,
            nomeOriginal.Trim(), nomeArmazenado.Trim(), contentType.Trim(), tamanhoBytes,
            sha256.ToLowerInvariant(), ator.Id, Agora, classificacao.Trim());
        _repositorio.AdicionarEvidencia(evidencia, CriarEvento(ordem, ator, "EvidenciaRegistrada", $"Evidência registrada: {nomeOriginal.Trim()}.", ordem.Estado, ordem.Estado));
        return evidencia;
    }

    public async Task<EvidenciaDeCampo> RegistrarEvidenciaAsync(Guid ordemId, TipoDeEvidenciaDeCampo tipo,
        string nomeOriginal, string contentType, Stream conteudo, IArmazenadorDeEvidenciasDeCampo armazenamento,
        AtorOperacional ator, Guid? execucaoId = null, string classificacao = "Operacional",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(armazenamento);
        Autorizar("RegistrarEvidenciaDeCampo", $"ordem:{ordemId}:evidencia");
        ValidarAtor(ator);
        var ordem = ObterObrigatoria(ordemId);
        ExigirResponsavelOuSupervisor(ordem, ator);
        var arquivo = await armazenamento.ArmazenarAsync(nomeOriginal, contentType, conteudo, cancellationToken).ConfigureAwait(false);
        return RegistrarEvidenciaInterno(ordemId, tipo, arquivo.NomeOriginal, arquivo.NomeArmazenado,
            arquivo.ContentType, arquivo.TamanhoBytes, arquivo.Sha256, ator, execucaoId, classificacao);
    }

    public async Task<Stream> AbrirEvidenciaAsync(Guid ordemId, Guid evidenciaId,
        IArmazenadorDeEvidenciasDeCampo armazenamento, AtorOperacional ator,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(armazenamento);
        Autorizar("ConsultarOrdensDeServico", $"ordem:{ordemId}:evidencia:{evidenciaId}:ler");
        ValidarAtor(ator);
        var resumo = _repositorio.ObterResumo(ordemId) ?? throw new KeyNotFoundException("Ordem de serviço não encontrada.");
        ExigirResponsavelOuSupervisor(resumo.Ordem, ator);
        var evidencia = resumo.Evidencias.FirstOrDefault(x => x.Id == evidenciaId)
            ?? throw new KeyNotFoundException("Evidência não encontrada nesta ordem.");
        return await armazenamento.AbrirLeituraAsync(evidencia.NomeArmazenado, cancellationToken).ConfigureAwait(false);
    }

    public ResumoDeAtividadeDeCampo Consultar(Guid ordemId, AtorOperacional ator)
    {
        Autorizar("ConsultarOrdensDeServico", $"ordem:{ordemId}:consultar");
        ValidarAtor(ator);
        var resumo = _repositorio.ObterResumo(ordemId) ?? throw new KeyNotFoundException("Ordem de serviço não encontrada.");
        ExigirResponsavelOuSupervisor(resumo.Ordem, ator);
        return resumo;
    }

    private void ValidarExecucaoVinculada(Guid ordemId, Guid? execucaoId)
    {
        if (!execucaoId.HasValue) return;
        var resumo = _repositorio.ObterResumo(ordemId) ?? throw new KeyNotFoundException("Ordem de serviço não encontrada.");
        if (!resumo.Execucoes.Any(x => x.Id == execucaoId.Value && x.OrdemDeServicoId == ordemId))
            throw new ArgumentException("A execução informada não pertence a esta ordem de serviço.", nameof(execucaoId));
    }

    private OrdemDeServicoDeCampo ObterObrigatoria(Guid id) => _repositorio.Obter(id) ?? throw new KeyNotFoundException("Ordem de serviço não encontrada.");
    private DateTimeOffset Agora => _relogio.GetUtcNow();
    private void Autorizar(string permissao, string escopo) => _autorizar(permissao, escopo);
    private EventoDaOrdemDeServico CriarEvento(OrdemDeServicoDeCampo ordem, AtorOperacional ator,
        string tipo, string descricao, EstadoDaOrdemDeServico? anterior, EstadoDaOrdemDeServico? novo) =>
        new(Guid.NewGuid(), ordem.Id, ordem.Versao, tipo, descricao, ator.Id, ator.Nome, ator.Perfil,
            Agora, anterior?.ToString(), novo?.ToString(), null);
    private static void ExigirResponsavelOuSupervisor(OrdemDeServicoDeCampo ordem, AtorOperacional ator)
    {
        if (ator.Perfil is "Noc" or "AdministradorDeRedes" or "NOC") return;
        if (ordem.TecnicoResponsavelId != ator.Id)
            throw new UnauthorizedAccessException("A ordem está atribuída a outro técnico.");
    }

    private void ValidarAtor(AtorOperacional ator)
    {
        ArgumentNullException.ThrowIfNull(ator);
        if (ator.Id == Guid.Empty) throw new ArgumentException("Identidade do ator inválida.", nameof(ator));
        ValidarTexto(ator.Nome, 2, 120, nameof(ator.Nome));
        ValidarTexto(ator.Perfil, 2, 80, nameof(ator.Perfil));
        _validarIdentidade(ator);
    }
    private static void ValidarTexto(string? valor, int minimo, int maximo, string parametro)
    {
        if (string.IsNullOrWhiteSpace(valor) || valor.Trim().Length < minimo || valor.Length > maximo || valor.Any(char.IsControl))
            throw new ArgumentException($"O campo deve conter entre {minimo} e {maximo} caracteres válidos.", parametro);
    }
    private static void ValidarOpcional(string? valor, int maximo, string parametro)
    {
        if (valor is not null && (valor.Length > maximo || valor.Any(char.IsControl)))
            throw new ArgumentException("O campo opcional excede o limite ou contém caracteres de controle.", parametro);
    }
    private static void ValidarCoordenadas(double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue ||
            (latitude.HasValue && (!double.IsFinite(latitude.Value) || latitude.Value < -90 || latitude.Value > 90 ||
                !double.IsFinite(longitude!.Value) || longitude.Value < -180 || longitude.Value > 180)))
            throw new ArgumentException("Informe coordenadas WGS84 válidas em conjunto.");
    }
}
