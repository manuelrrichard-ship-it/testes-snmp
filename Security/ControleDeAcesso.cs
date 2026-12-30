using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;


namespace Netgatewaysaver.Security;

public enum CargoUsuario
{
    SuporteDeCampo,
    SuporteTecnico,
    Noc,
    AdministradorDeRedes
}

public enum PermissaoAplicacao
{
    ConsultarMonitoramento,
    ConsultarInventario,
    ConsultarTopologia,
    ConsultarCapturas,
    ExecutarDiagnostico,
    ExportarDados,
    CadastrarEquipamento,
    AlterarConfiguracao,
    GerenciarCredenciais,
    ExecutarComandoRemoto,
    AlterarConfiguracaoDeRede,
    GerenciarUsuarios,
    AprovarSolicitacoes,
    AbrirOrdemDeServico,
    ConsultarOrdensDeServico,
    AtribuirOrdemDeServico,
    AtualizarOrdemDeServico,
    RegistrarExecucaoDeCampo,
    RegistrarMedicaoDeCampo,
    RegistrarPendenciaDeCampo,
    RegistrarEvidenciaDeCampo,
    ValidarOrdemDeServico,
    AtualizarPropriaOrdemDeServico,
    ResolverPendenciaDeCampo
}

public sealed class UsuarioAutenticado
{
    internal UsuarioAutenticado(Guid id, string nomeDeUsuario, CargoUsuario cargo,
        DateTimeOffset autenticadoEm, DateTimeOffset expiraEm)
    {
        Id = id;
        NomeDeUsuario = nomeDeUsuario;
        Cargo = cargo;
        AutenticadoEm = autenticadoEm;
        ExpiraEm = expiraEm;
    }

    public Guid Id { get; }
    public string NomeDeUsuario { get; }
    public CargoUsuario Cargo { get; }
    public DateTimeOffset AutenticadoEm { get; }
    public DateTimeOffset ExpiraEm { get; }
}

public sealed record DecisaoDeAcesso(bool Permitido, bool ExigeAprovacao, string Motivo);

public sealed class ControleDeAcesso
{
    private static readonly IReadOnlyDictionary<CargoUsuario, HashSet<PermissaoAplicacao>> Permissoes =
        new Dictionary<CargoUsuario, HashSet<PermissaoAplicacao>>
        {
            [CargoUsuario.AdministradorDeRedes] = Enum.GetValues<PermissaoAplicacao>().ToHashSet(),
            [CargoUsuario.Noc] = Enum.GetValues<PermissaoAplicacao>().ToHashSet(),
            [CargoUsuario.SuporteTecnico] =
            [
                PermissaoAplicacao.ConsultarMonitoramento,
                PermissaoAplicacao.ConsultarInventario,
                PermissaoAplicacao.ConsultarTopologia,
                PermissaoAplicacao.ExecutarDiagnostico,
                PermissaoAplicacao.ConsultarOrdensDeServico,
                PermissaoAplicacao.AtualizarPropriaOrdemDeServico,
                PermissaoAplicacao.RegistrarExecucaoDeCampo,
                PermissaoAplicacao.RegistrarMedicaoDeCampo,
                PermissaoAplicacao.RegistrarPendenciaDeCampo,
                PermissaoAplicacao.ResolverPendenciaDeCampo,
                PermissaoAplicacao.RegistrarEvidenciaDeCampo
            ],
            [CargoUsuario.SuporteDeCampo] =
            [
                PermissaoAplicacao.ConsultarMonitoramento,
                PermissaoAplicacao.ConsultarInventario,
                PermissaoAplicacao.ExecutarDiagnostico,
                PermissaoAplicacao.ConsultarOrdensDeServico,
                PermissaoAplicacao.AtualizarPropriaOrdemDeServico,
                PermissaoAplicacao.RegistrarExecucaoDeCampo,
                PermissaoAplicacao.RegistrarMedicaoDeCampo,
                PermissaoAplicacao.RegistrarPendenciaDeCampo,
                PermissaoAplicacao.ResolverPendenciaDeCampo,
                PermissaoAplicacao.RegistrarEvidenciaDeCampo
            ]
        };

    private readonly GerenciadorDeAprovacoes _aprovacoes;
    private readonly AutenticadorLocal? _autenticador;

    public ControleDeAcesso(GerenciadorDeAprovacoes aprovacoes, AutenticadorLocal? autenticador = null)
    {
        _aprovacoes = aprovacoes ?? throw new ArgumentNullException(nameof(aprovacoes));
        _autenticador = autenticador;
    }

    public DecisaoDeAcesso Avaliar(UsuarioAutenticado usuario, PermissaoAplicacao permissao)
    {
        if (usuario is null) return new(false, false, "Sessão não autenticada.");
        if (_autenticador is not null)
        {
            try { usuario = _autenticador.RevalidarSessao(usuario); }
            catch (UnauthorizedAccessException ex) { return new(false, false, ex.Message); }
        }
        if (usuario.ExpiraEm <= DateTimeOffset.UtcNow) return new(false, false, "Sessão expirada.");
        if (!Enum.IsDefined(usuario.Cargo)) return new(false, false, "Cargo inválido.");
        if (!Enum.IsDefined(permissao)) return new(false, false, "Permissão inválida.");
        if (Permissoes[usuario.Cargo].Contains(permissao)) return new(true, false, "Permissão concedida pelo cargo.");

        if (usuario.Cargo is CargoUsuario.SuporteTecnico or CargoUsuario.SuporteDeCampo)
            return new(false, true, "Esta operação exige aprovação do NOC ou de um administrador de redes.");

        return new(false, false, "O cargo não possui esta permissão.");
    }

    public bool PodeAprovar(UsuarioAutenticado usuario) =>
        usuario is not null
        && usuario.ExpiraEm > DateTimeOffset.UtcNow
        && usuario.Cargo is CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes;

    public bool PodeExecutarComAprovacao(UsuarioAutenticado solicitante, PermissaoAplicacao permissao, Guid aprovacaoId, string escopoOperacao)
    {
        var decisao = Avaliar(solicitante, permissao);
        if (decisao.Permitido) return true;
        return decisao.ExigeAprovacao && _aprovacoes.ConsumirAprovacao(aprovacaoId, solicitante, permissao, escopoOperacao);
    }

    public bool PodeExecutarComAprovacao(UsuarioAutenticado solicitante, PermissaoAplicacao permissao, string escopoOperacao)
    {
        var decisao = Avaliar(solicitante, permissao);
        if (decisao.Permitido) return true;
        return decisao.ExigeAprovacao && _aprovacoes.ConsumirAprovacaoPorEscopo(solicitante, permissao, escopoOperacao);
    }

    public static bool CargoPodeTerPermissao(CargoUsuario cargo, PermissaoAplicacao permissao) =>
        Permissoes.TryGetValue(cargo, out var permissoes) && permissoes.Contains(permissao);
}

public enum EstadoAprovacao { Pendente, Aprovada, Rejeitada, Expirada, Consumida }

public sealed record SolicitacaoAprovacao(
    Guid Id,
    Guid SolicitanteId,
    string Solicitante,
    CargoUsuario CargoSolicitante,
    PermissaoAplicacao Permissao,
    string Justificativa,
    string EscopoOperacao,
    DateTimeOffset CriadaEm,
    DateTimeOffset ExpiraEm,
    EstadoAprovacao Estado,
    Guid? AprovadorId,
    string? Aprovador,
    string? ObservacaoDoAprovador);

public sealed record RegistroAuditoriaAcesso(DateTimeOffset Quando, string Evento, Guid SolicitacaoId,
    Guid AtorId, string Ator, string Cargo, string Permissao, string Escopo, string Resultado);

public sealed class GerenciadorDeAprovacoes
{
    private readonly ConcurrentDictionary<Guid, SolicitacaoAprovacao> _solicitacoes = new();
    private readonly List<RegistroAuditoriaAcesso> _auditoria = [];
    private readonly object _persistenciaGate = new();
    private readonly AutenticadorLocal? _autenticador;
    private readonly string Pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netgatewaysaver", "Security");
    private readonly string Caminho;
    private const int LimiteArquivo = 5 * 1024 * 1024;
    private const int LimiteAuditoria = 20000;
    private sealed class EstadoPersistido
    {
        public EstadoPersistido() { }
        public List<SolicitacaoAprovacao> Solicitacoes { get; set; } = [];
        public List<RegistroAuditoriaAcesso> Auditoria { get; set; } = [];
    }

    public GerenciadorDeAprovacoes(AutenticadorLocal? autenticador = null) : this(autenticador, null) { }

    internal GerenciadorDeAprovacoes(AutenticadorLocal? autenticador, string? pastaDeTestes)
    {
        Pasta = pastaDeTestes ?? Pasta;
        Caminho = Path.Combine(Pasta, "approvals.dat");
        _autenticador = autenticador;
        CarregarEstado();
    }

    private static readonly HashSet<PermissaoAplicacao> PermissoesAprovaveis =
    [
        PermissaoAplicacao.ConsultarCapturas,
        PermissaoAplicacao.ExportarDados,
        PermissaoAplicacao.CadastrarEquipamento,
        PermissaoAplicacao.AlterarConfiguracao,
        PermissaoAplicacao.ExecutarComandoRemoto,
        PermissaoAplicacao.AlterarConfiguracaoDeRede,
        PermissaoAplicacao.GerenciarCredenciais
    ];

    public SolicitacaoAprovacao Solicitar(UsuarioAutenticado solicitante, PermissaoAplicacao permissao, string justificativa, string escopoOperacao)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        if (_autenticador is not null) solicitante = _autenticador.RevalidarSessao(solicitante);
        if (solicitante.ExpiraEm <= DateTimeOffset.UtcNow) throw new UnauthorizedAccessException("A sessão do solicitante expirou.");
        if (solicitante.Cargo is not (CargoUsuario.SuporteTecnico or CargoUsuario.SuporteDeCampo))
            throw new UnauthorizedAccessException("Somente cargos de suporte utilizam este fluxo de aprovação.");
        if (ControleDeAcesso.CargoPodeTerPermissao(solicitante.Cargo, permissao))
            throw new InvalidOperationException("A permissão já está incluída no cargo; aprovação adicional não é necessária.");
        if (!PermissoesAprovaveis.Contains(permissao))
            throw new UnauthorizedAccessException("Esta permissão não pode ser concedida por aprovação temporária.");
        if (string.IsNullOrWhiteSpace(justificativa) || justificativa.Trim().Length < 12 || justificativa.Length > 500)
            throw new ArgumentException("Informe uma justificativa operacional entre 12 e 500 caracteres.", nameof(justificativa));
        if (string.IsNullOrWhiteSpace(escopoOperacao) || escopoOperacao.Trim().Length < 3 || escopoOperacao.Length > 300)
            throw new ArgumentException("Informe o alvo e o escopo exato da operação.", nameof(escopoOperacao));

        var agora = DateTimeOffset.UtcNow;
        var item = new SolicitacaoAprovacao(Guid.NewGuid(), solicitante.Id, solicitante.NomeDeUsuario,
            solicitante.Cargo, permissao, justificativa.Trim(), escopoOperacao.Trim(), agora, agora.AddMinutes(15),
            EstadoAprovacao.Pendente, null, null, null);
        _solicitacoes[item.Id] = item;
        Registrar("SolicitacaoCriada", solicitante.Id, solicitante.NomeDeUsuario, solicitante.Cargo.ToString(), item, "Pendente");
        return item;
    }

    public SolicitacaoAprovacao Aprovar(Guid id, UsuarioAutenticado aprovador, string observacao)
    {
        ValidarAprovador(aprovador);
        if (string.IsNullOrWhiteSpace(observacao) || observacao.Trim().Length < 8 || observacao.Length > 500)
            throw new ArgumentException("Registre uma justificativa de aprovação/rejeição entre 8 e 500 caracteres.", nameof(observacao));

        while (true)
        {
            if (!_solicitacoes.TryGetValue(id, out var atual)) throw new KeyNotFoundException("Solicitação não encontrada.");
            if (atual.SolicitanteId == aprovador.Id) throw new UnauthorizedAccessException("O solicitante não pode aprovar a própria solicitação.");
            if (atual.Estado != EstadoAprovacao.Pendente) throw new InvalidOperationException("A solicitação não está pendente.");
            if (atual.ExpiraEm <= DateTimeOffset.UtcNow) throw new InvalidOperationException("A solicitação expirou.");
            var nova = atual with { Estado = EstadoAprovacao.Aprovada, AprovadorId = aprovador.Id,
                Aprovador = aprovador.NomeDeUsuario, ObservacaoDoAprovador = observacao.Trim() };
            if (_solicitacoes.TryUpdate(id, nova, atual))
            {
                Registrar("SolicitacaoAprovada", aprovador.Id, aprovador.NomeDeUsuario, aprovador.Cargo.ToString(), nova, "Aprovada");
                return nova;
            }
        }
    }

    public SolicitacaoAprovacao Rejeitar(Guid id, UsuarioAutenticado aprovador, string observacao)
    {
        ValidarAprovador(aprovador);
        if (string.IsNullOrWhiteSpace(observacao) || observacao.Trim().Length < 8 || observacao.Length > 500)
            throw new ArgumentException("Registre o motivo da rejeição.", nameof(observacao));
        while (true)
        {
            if (!_solicitacoes.TryGetValue(id, out var atual)) throw new KeyNotFoundException("Solicitação não encontrada.");
            if (atual.SolicitanteId == aprovador.Id) throw new UnauthorizedAccessException("O solicitante não pode decidir a própria solicitação.");
            if (atual.Estado != EstadoAprovacao.Pendente) throw new InvalidOperationException("A solicitação não está pendente.");
            if (atual.ExpiraEm <= DateTimeOffset.UtcNow) throw new InvalidOperationException("A solicitação expirou.");
            var nova = atual with { Estado = EstadoAprovacao.Rejeitada, AprovadorId = aprovador.Id,
                Aprovador = aprovador.NomeDeUsuario, ObservacaoDoAprovador = observacao.Trim() };
            if (_solicitacoes.TryUpdate(id, nova, atual))
            {
                Registrar("SolicitacaoRejeitada", aprovador.Id, aprovador.NomeDeUsuario, aprovador.Cargo.ToString(), nova, "Rejeitada");
                return nova;
            }
        }
    }

    internal bool ConsumirAprovacao(Guid id, UsuarioAutenticado solicitante, PermissaoAplicacao permissao, string escopoOperacao)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        if (_autenticador is not null) solicitante = _autenticador.RevalidarSessao(solicitante);
        while (true)
        {
            if (!_solicitacoes.TryGetValue(id, out var atual)) return false;
            if (atual.Estado != EstadoAprovacao.Aprovada || atual.SolicitanteId != solicitante.Id
                || atual.Permissao != permissao || atual.EscopoOperacao != escopoOperacao
                || atual.ExpiraEm <= DateTimeOffset.UtcNow) return false;
            var nova = atual with { Estado = EstadoAprovacao.Consumida };
            if (_solicitacoes.TryUpdate(id, nova, atual))
            {
                Registrar("AprovacaoConsumida", solicitante.Id, atual.Solicitante, atual.CargoSolicitante.ToString(), nova, "Consumida");
                return true;
            }
        }
    }

    internal bool ConsumirAprovacaoPorEscopo(UsuarioAutenticado solicitante, PermissaoAplicacao permissao, string escopoOperacao)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        if (_autenticador is not null) solicitante = _autenticador.RevalidarSessao(solicitante);
        foreach (var atual in _solicitacoes.Values.Where(x => x.SolicitanteId == solicitante.Id
            && x.Permissao == permissao && x.EscopoOperacao == escopoOperacao
            && x.Estado == EstadoAprovacao.Aprovada && x.ExpiraEm > DateTimeOffset.UtcNow)
            .OrderBy(x => x.CriadaEm))
        {
            var nova = atual with { Estado = EstadoAprovacao.Consumida };
            if (_solicitacoes.TryUpdate(atual.Id, nova, atual))
            {
                Registrar("AprovacaoConsumida", solicitante.Id, atual.Solicitante, atual.CargoSolicitante.ToString(), nova, "Consumida");
                return true;
            }
        }
        return false;
    }

    public IReadOnlyList<SolicitacaoAprovacao> ListarPendentes(UsuarioAutenticado aprovador)
    {
        ValidarAprovador(aprovador);
        return _solicitacoes.Values.Where(x => x.Estado == EstadoAprovacao.Pendente && x.ExpiraEm > DateTimeOffset.UtcNow)
            .OrderBy(x => x.CriadaEm).ToArray();
    }

    public IReadOnlyList<RegistroAuditoriaAcesso> ListarAuditoria(UsuarioAutenticado ator)
    {
        ValidarAprovador(ator);
        lock (_persistenciaGate) return _auditoria.ToArray();
    }

    private void Registrar(string evento, Guid atorId, string ator, string cargo, SolicitacaoAprovacao item, string resultado)
    {
        lock (_persistenciaGate)
        {
            _auditoria.Add(new RegistroAuditoriaAcesso(DateTimeOffset.UtcNow, evento, item.Id, atorId,
                ator, cargo, item.Permissao.ToString(), item.EscopoOperacao, resultado));
            if (_auditoria.Count > LimiteAuditoria) _auditoria.RemoveRange(0, _auditoria.Count - LimiteAuditoria);
            SalvarEstado();
        }
    }

    private void CarregarEstado()
    {
        if (!File.Exists(Caminho)) return;
        var info = new FileInfo(Caminho);
        if (info.Length is < 1 or > LimiteArquivo) throw new InvalidDataException("O arquivo de aprovações excede o limite ou está inválido.");
        byte[] protegido = File.ReadAllBytes(Caminho);
        byte[] claro = ProtecaoSegredosAplicacao.Provedor.Desproteger(protegido);
        try
        {
            var estado = JsonSerializer.Deserialize<EstadoPersistido>(claro) ?? throw new InvalidDataException("Estado de aprovações vazio.");
            estado.Solicitacoes ??= [];
            estado.Auditoria ??= [];
            if (estado.Solicitacoes.Count > 5000 || estado.Auditoria.Count > LimiteAuditoria
                || estado.Solicitacoes.Any(x => x is null || x.Id == Guid.Empty || x.SolicitanteId == Guid.Empty
                    || string.IsNullOrWhiteSpace(x.Solicitante) || string.IsNullOrWhiteSpace(x.EscopoOperacao)
                    || string.IsNullOrWhiteSpace(x.Justificativa) || !Enum.IsDefined(x.CargoSolicitante)
                    || !Enum.IsDefined(x.Permissao) || !Enum.IsDefined(x.Estado)
                    || x.EscopoOperacao.Length > 300 || x.Justificativa.Length > 500))
                throw new InvalidDataException("O arquivo de aprovações contém registros inválidos.");
            foreach (var item in estado.Solicitacoes) _solicitacoes[item.Id] = item;
            _auditoria.AddRange(estado.Auditoria);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(claro);
            CryptographicOperations.ZeroMemory(protegido);
        }
    }

    private void SalvarEstado()
    {
        Directory.CreateDirectory(Pasta);
        var estado = new EstadoPersistido
        {
            Solicitacoes = _solicitacoes.Values.OrderBy(x => x.CriadaEm).ToList(),
            Auditoria = _auditoria.ToList()
        };
        byte[] claro = JsonSerializer.SerializeToUtf8Bytes(estado);
        byte[] protegido = ProtecaoSegredosAplicacao.Provedor.Proteger(claro);
        string temporario = Caminho + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (protegido.Length > LimiteArquivo) throw new InvalidOperationException("O histórico de aprovações excedeu o limite de armazenamento.");
            File.WriteAllBytes(temporario, protegido);
            File.Move(temporario, Caminho, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(claro);
            CryptographicOperations.ZeroMemory(protegido);
            if (File.Exists(temporario)) File.Delete(temporario);
        }
    }

    private void ValidarAprovador(UsuarioAutenticado aprovador)
    {
        ArgumentNullException.ThrowIfNull(aprovador);
        if (_autenticador is not null) aprovador = _autenticador.RevalidarSessao(aprovador);
        if (aprovador.ExpiraEm <= DateTimeOffset.UtcNow
            || aprovador.Cargo is not (CargoUsuario.Noc or CargoUsuario.AdministradorDeRedes))
            throw new UnauthorizedAccessException("Somente NOC ou administrador de redes com sessão válida pode aprovar operações.");
    }
}
