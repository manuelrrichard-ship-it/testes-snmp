using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Security;
using Netgatewaysaver.Services;
using Netgatewaysaver.Services.Armazenamento;
using Netgatewaysaver.Services.Eventos;
using Netgatewaysaver.Services.Sensores;
using Npgsql;

namespace Netgatewaysaver.Noc;

public sealed class DadosNoc : IAsyncDisposable
{
    private static readonly Lazy<string?> Conexao = new(() =>
    {
        var valor = Environment.GetEnvironmentVariable("NGS_POSTGRES_CONNECTION_STRING");
        Environment.SetEnvironmentVariable("NGS_POSTGRES_CONNECTION_STRING", null);
        return valor;
    });
    private readonly NpgsqlDataSource? fonte;
    private readonly RepositorioPostgreSqlDeCadastro? banco;
    private volatile IReadOnlyList<DispositivoInventariado> equipamentos;
    private long versao;
    public IReadOnlyList<DispositivoInventariado> Equipamentos => equipamentos;
    public CadastroNoc Cadastro { get; }
    public IRepositorioDeIncidentes Incidentes { get; }
    internal RepositorioDeSondas? Sondas { get; }
    internal IHistoricoDeFluxos Fluxos { get; }
    internal IRepositorioDeHistoricoDeSensores Historico { get; }
    internal string Pasta { get; }
    public string? Aviso { get; }
    public string Origem => fonte is null ? "Arquivos locais" : banco is null
        ? "Cadastro local · incidentes e histórico no PostgreSQL" : "Cadastro, incidentes e histórico no PostgreSQL";
    internal bool CentralExterna => banco!=null && Environment.GetEnvironmentVariable("NGS_CENTRAL_EXTERNA")=="1";
    internal Task<object> ResumoRemotoAsync(string? ip,CancellationToken ct)=>FluxosDaCentral.LerAsync(fonte!,ip,ct);
    internal Task<EstadoDaCentral?> LerCentralAsync(CancellationToken ct) => EstadoDaCentral.LerAsync(fonte!,ct);
    public long Versao => Interlocked.Read(ref versao);

    private DadosNoc(string pasta, NpgsqlDataSource? fonte, RepositorioPostgreSqlDeCadastro? banco,
        long versao, IReadOnlyList<DispositivoInventariado> itens, Cadastro mapa, string? aviso)
    {
        Pasta = pasta;
        this.fonte = fonte;
        this.banco = banco;
        this.versao = versao;
        equipamentos = itens;
        Aviso = aviso;
        Cadastro = new(pasta, () => Equipamentos, mapa, banco is null ? null : SalvarMapaAsync);
        Incidentes = fonte is null ? new RepositorioJsonDeIncidentes(Path.Combine(pasta, "incidentes.json"))
            : new RepositorioPostgreSqlDeIncidentes(fonte);
        Sondas = fonte == null ? null : new(fonte);
        Fluxos = fonte is null ? new ArquivoDeFluxos(Path.Combine(pasta, "fluxos"))
            : new RepositorioPostgreSqlDeFluxos(fonte);
        Historico = fonte is null ? new HistoricoDiario(Path.Combine(pasta, "series"))
            : new RepositorioPostgreSqlDeHistoricoDeSensores(fonte);
    }

    public static Task<DadosNoc> AbrirAsync(CancellationToken ct = default)
    {
        var modo = Environment.GetEnvironmentVariable("NGS_CADASTRO")?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(modo)) modo = "json";
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario, "inventario");
        if (modo == "importar" && SessaoAplicacao.UsuarioAtual.Cargo is not (CargoUsuario.AdministradorDeRedes or CargoUsuario.Noc))
            throw new UnauthorizedAccessException("A importação exige perfil NOC ou Administrador de Redes.");
        string? conexao = Conexao.Value;
        bool podeInicializar = SessaoAplicacao.UsuarioAtual.Cargo is CargoUsuario.AdministradorDeRedes or CargoUsuario.Noc;
        return Task.Run(() => AbrirAsync(CaminhosDeDadosDaPlataforma.DiretorioDeDados,
            ArmazenamentoDoInventario.CaminhoLocal, conexao, modo, ct, podeInicializar), ct);
    }

    internal static async Task<DadosNoc> AbrirAsync(string pasta, string arquivo, string? conexao, string modo, CancellationToken ct, bool podeInicializar = true)
    {
        if (modo is not ("json" or "postgresql" or "importar"))
            throw new InvalidDataException("Use json, postgresql ou importar em NGS_CADASTRO.");
        NpgsqlDataSource? fonte = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(conexao))
            {
                var config = new NpgsqlConnectionStringBuilder(conexao)
                {
                    Pooling = true, MaxPoolSize = 20, Timeout = 5, CommandTimeout = 15,
                    IncludeErrorDetail = false, PersistSecurityInfo = false
                };
                if (config.Host is not ("127.0.0.1" or "::1" or "localhost") && config.SslMode != SslMode.VerifyFull)
                    throw new InvalidDataException("Use SSL Mode=VerifyFull para um banco remoto.");
                fonte = NpgsqlDataSource.Create(config.ConnectionString);
                await using var teste = fonte.CreateCommand("""
                    SELECT i.id, h.sensor_id FROM ngs.incidentes_aplicacao i, ngs.leituras_sensores h LIMIT 0
                    """);
                await teste.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            if (modo == "json")
            {
                var local = ArmazenamentoDoInventario.Carregar(out var aviso);
                return new(pasta, fonte, null, 0, local, CadastroNoc.LerLocal(pasta), aviso);
            }
            if (fonte is null) throw new InvalidDataException("Defina a conexão PostgreSQL antes de ativar o cadastro.");
            var banco = new RepositorioPostgreSqlDeCadastro(fonte);
            var gravado = await banco.LerAsync(ct).ConfigureAwait(false);
            if (gravado is not null)
            {
                if (modo == "importar") throw new InvalidDataException("Já existe cadastro no banco. Use NGS_CADASTRO=postgresql.");
                var itens = ArmazenamentoDoInventario.LerProtegido(gravado.InventarioProtegido);
                var mapa = JsonSerializer.Deserialize<Cadastro>(gravado.Topologia) ?? throw new InvalidDataException("Topologia inválida.");
                CadastroNoc.ValidarReferencias(mapa, itens);
                return new(pasta, fonte, banco, gravado.Versao, itens, mapa, null);
            }
            if (!podeInicializar) throw new UnauthorizedAccessException("A inicialização do banco exige perfil NOC ou administrador.");
            bool temInventario = File.Exists(arquivo);
            bool temMapa = File.Exists(Path.Combine(pasta, "noc.json"));
            if (modo == "postgresql" && (temInventario || temMapa))
                throw new InvalidDataException("Banco sem cadastro. Use o modo importar para copiar o cadastro local.");
            if (modo == "importar" && !temInventario && !temMapa)
                throw new InvalidDataException("Nenhum cadastro local encontrado para importar.");
            if (temInventario && new FileInfo(arquivo).Length > 5 * 1024 * 1024)
                throw new InvalidDataException("O inventário excede 5 MB.");
            var json = temInventario ? await File.ReadAllTextAsync(arquivo, ct).ConfigureAwait(false) : "[]";
            var dispositivos = ArmazenamentoDoInventario.LerProtegido(json);
            var cadastro = CadastroNoc.LerLocal(pasta, true);
            CadastroNoc.ValidarReferencias(cadastro, dispositivos);
            string protegido = ArmazenamentoDoInventario.SerializarProtegido(dispositivos);
            string topologia = JsonSerializer.Serialize(cadastro);
            if (Encoding.UTF8.GetByteCount(topologia) > 8_388_608) throw new InvalidDataException("Cadastro grande demais.");
            var revisao = await banco.CriarAsync(protegido, topologia, ct).ConfigureAwait(false);
            return new(pasta, fonte, banco, revisao, dispositivos, cadastro, null);
        }
        catch
        {
            if (fonte is not null) await fonte.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    internal Task SincronizarDescobertasAsync(CancellationToken ct) => Cadastro.ComTravaAsync(async ()=>
    {
        var gravado=await banco!.LerAsync(ct);
        if (gravado==null || gravado.Versao<=Versao) return;
        var novo=JsonSerializer.Deserialize<Cadastro>(gravado.Topologia)??throw new InvalidDataException();
        var antes=Cadastro.Atual;
        if (novo.Sondas.Length<=antes.Sondas.Length ||
            !novo.Sondas.Take(antes.Sondas.Length).SequenceEqual(antes.Sondas) ||
            JsonSerializer.Serialize(novo with {Sondas=antes.Sondas})!=JsonSerializer.Serialize(antes)) return;
        using var doc=JsonDocument.Parse(gravado.InventarioProtegido);
        var ids=doc.RootElement.EnumerateArray().ToDictionary(x=>x.GetProperty("Id").GetGuid(),x=>x.GetProperty("Address").GetString());
        if (ids.Count!=Equipamentos.Count || Equipamentos.Any(x=>!ids.TryGetValue(x.Id,out var endereco) || endereco!=x.Address)) return;
        if (gravado.Versao!=Versao+1) return;
        Cadastro.Incorporar(novo);
        Interlocked.Exchange(ref versao,gravado.Versao);
    },ct);

    private async Task SalvarMapaAsync(string mapa, CancellationToken ct)
    {
        versao = await banco!.AtualizarAsync(versao, null, mapa, ct).ConfigureAwait(false);
    }

    public Task SalvarInventarioAsync(IReadOnlyList<DispositivoInventariado> anterior,
        IReadOnlyList<DispositivoInventariado> novos, CancellationToken ct = default) => Cadastro.ComTravaAsync(async () =>
    {
        if (Aviso is not null) throw new InvalidDataException("Corrija a leitura do inventário antes de salvar.");
        if (!ReferenceEquals(anterior, equipamentos)) throw new ConflitoDeCadastroException();
        var copia = novos.ToArray();
        CadastroNoc.ValidarReferencias(Cadastro.Atual, copia);
        if (banco is null)
            await Task.Run(() => ArmazenamentoDoInventario.Salvar(copia), ct).ConfigureAwait(false);
        else
        {
            string protegido = await Task.Run(() => ArmazenamentoDoInventario.SerializarProtegido(copia), ct).ConfigureAwait(false);
            versao = await banco.AtualizarAsync(versao, protegido, null, ct).ConfigureAwait(false);
        }
        equipamentos = copia;
    }, ct);

    public static string ExplicarFalha(Exception erro) => erro switch
    {
        ConflitoDeCadastroException or InvalidDataException => erro.Message,
        PostgresException { SqlState: "42P01" or "3F000" } => "Banco sem as tabelas do NOC. Aplique os scripts SQL 003 a 008.",
        PostgresException { SqlState: "42501" } => "A conta do banco não tem permissão para a operação.",
        NpgsqlException or TimeoutException => "Falha de acesso ao PostgreSQL. Confira o serviço e as credenciais e reabra o aplicativo.",
        JsonException => "Há dados inválidos no cadastro. Revise os arquivos antes de importar.",
        _ => "Confira as permissões, os dados e o cofre do usuário. Detalhe técnico: " + erro.GetType().Name
    };

    public async ValueTask DisposeAsync()
    {
        if (fonte is not null) await fonte.DisposeAsync().ConfigureAwait(false);
    }
}
