using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;


namespace Netgatewaysaver.Security;

internal sealed class UsuarioLocal
{
    public UsuarioLocal() { }
    public Guid Id { get; set; }
    public string NomeDeUsuario { get; set; } = "";
    public CargoUsuario Cargo { get; set; }
    public byte[] Salt { get; set; } = [];
    public byte[] HashDaSenha { get; set; } = [];
    public int Iteracoes { get; set; }
    public bool Desativado { get; set; }
    public int TentativasFalhas { get; set; }
    public DateTimeOffset? BloqueadoAte { get; set; }
}

public sealed class AutenticadorLocal
{
    private const int Iteracoes = 600_000;
    private const int TamanhoSalt = 16;
    private const int TamanhoHash = 32;
    private const int MaximoUsuarios = 500;
    private const int MaximoBytesArquivo = 2 * 1024 * 1024;
    private static readonly TimeSpan DuracaoSessao = TimeSpan.FromHours(8);
    private static readonly TimeSpan DuracaoBloqueio = TimeSpan.FromMinutes(15);
    private static readonly JsonSerializerOptions JsonOptions = new() { MaxDepth = 8 };
    private readonly string Pasta;
    private readonly string Caminho;
    private readonly object _gate = new();
    private List<UsuarioLocal> _usuarios;

    public AutenticadorLocal() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Netgatewaysaver", "Security")) { }

    internal AutenticadorLocal(string pasta)
    {
        Pasta = pasta;
        Caminho = Path.Combine(pasta, "users.dat");
        _usuarios = Carregar();
    }

    public bool PrecisaCriarAdministradorInicial { get { lock (_gate) return _usuarios.Count == 0; } }

    public void CriarAdministradorInicial(string nomeDeUsuario, string senha)
    {
        ValidarNomeESenha(nomeDeUsuario, senha);
        lock (_gate)
        {
            if (_usuarios.Count != 0) throw new InvalidOperationException("O administrador inicial já foi configurado.");
            _usuarios.Add(CriarRegistro(nomeDeUsuario, senha, CargoUsuario.AdministradorDeRedes));
            Salvar();
        }
    }

    public void CriarUsuario(UsuarioAutenticado ator, string nomeDeUsuario, string senha, CargoUsuario cargo)
    {
        ExigirAdministrador(ator);
        ValidarNomeESenha(nomeDeUsuario, senha);
        if (!Enum.IsDefined(cargo)) throw new ArgumentOutOfRangeException(nameof(cargo));
        lock (_gate)
        {
            if (_usuarios.Count >= MaximoUsuarios) throw new InvalidOperationException("Limite de usuários atingido.");
            if (_usuarios.Any(u => u.NomeDeUsuario.Equals(nomeDeUsuario.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Já existe uma conta com esse nome.");
            _usuarios.Add(CriarRegistro(nomeDeUsuario, senha, cargo));
            Salvar();
        }
    }

    public UsuarioAutenticado Autenticar(string nomeDeUsuario, string senha)
    {
        if (string.IsNullOrWhiteSpace(nomeDeUsuario) || nomeDeUsuario.Length > 128 || nomeDeUsuario.Any(char.IsControl) || senha is null || senha.Length > 256)
            throw new UnauthorizedAccessException("Usuário ou senha inválidos.");
        lock (_gate)
        {
            var usuario = _usuarios.FirstOrDefault(u => u.NomeDeUsuario.Equals(nomeDeUsuario.Trim(), StringComparison.OrdinalIgnoreCase));
            if (usuario is null)
            {
                byte[] dummy = Rfc2898DeriveBytes.Pbkdf2(senha, new byte[TamanhoSalt], Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
                CryptographicOperations.ZeroMemory(dummy);
                throw new UnauthorizedAccessException("Usuário ou senha inválidos.");
            }
            if (usuario.Desativado || usuario.BloqueadoAte > DateTimeOffset.UtcNow)
            {
                byte[] dummy = Rfc2898DeriveBytes.Pbkdf2(senha, new byte[TamanhoSalt], Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
                CryptographicOperations.ZeroMemory(dummy);
                throw new UnauthorizedAccessException("Usuário ou senha inválidos.");
            }

            byte[] tentativa = Rfc2898DeriveBytes.Pbkdf2(senha, usuario.Salt, usuario.Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
            bool valida = CryptographicOperations.FixedTimeEquals(tentativa, usuario.HashDaSenha);
            CryptographicOperations.ZeroMemory(tentativa);
            if (!valida)
            {
                usuario.TentativasFalhas++;
                if (usuario.TentativasFalhas >= 5)
                {
                    usuario.TentativasFalhas = 0;
                    usuario.BloqueadoAte = DateTimeOffset.UtcNow.Add(DuracaoBloqueio);
                }
                Salvar();
                throw new UnauthorizedAccessException("Usuário ou senha inválidos.");
            }

            if (usuario.Iteracoes < Iteracoes)
            {
                byte[] salt = RandomNumberGenerator.GetBytes(TamanhoSalt);
                byte[] hash = Rfc2898DeriveBytes.Pbkdf2(senha, salt, Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
                CryptographicOperations.ZeroMemory(usuario.HashDaSenha);
                usuario.Salt = salt;
                usuario.HashDaSenha = hash;
                usuario.Iteracoes = Iteracoes;
            }
            usuario.TentativasFalhas = 0;
            usuario.BloqueadoAte = null;
            Salvar();
            var agora = DateTimeOffset.UtcNow;
            return new UsuarioAutenticado(usuario.Id, usuario.NomeDeUsuario, usuario.Cargo, agora, agora.Add(DuracaoSessao));
        }
    }

    public UsuarioAutenticado RevalidarSessao(UsuarioAutenticado sessao)
    {
        ArgumentNullException.ThrowIfNull(sessao);
        lock (_gate)
        {
            if (sessao.ExpiraEm <= DateTimeOffset.UtcNow)
                throw new UnauthorizedAccessException("A sessão expirou. Entre novamente.");
            var usuario = _usuarios.FirstOrDefault(u => u.Id == sessao.Id);
            if (usuario is null || usuario.Desativado || usuario.Cargo != sessao.Cargo)
                throw new UnauthorizedAccessException("A conta foi desativada ou suas permissões foram alteradas. Entre novamente.");
            return new UsuarioAutenticado(usuario.Id, usuario.NomeDeUsuario, usuario.Cargo, sessao.AutenticadoEm, sessao.ExpiraEm);
        }
    }

    public void DesativarUsuario(UsuarioAutenticado ator, Guid usuarioId)
    {
        ExigirAdministrador(ator);
        if (ator.Id == usuarioId) throw new InvalidOperationException("Não é permitido desativar a própria conta.");
        lock (_gate)
        {
            var usuario = _usuarios.FirstOrDefault(u => u.Id == usuarioId) ?? throw new KeyNotFoundException("Usuário não encontrado.");
            if (usuario.Cargo == CargoUsuario.AdministradorDeRedes
                && _usuarios.Count(u => !u.Desativado && u.Cargo == CargoUsuario.AdministradorDeRedes) <= 1)
                throw new InvalidOperationException("Não é permitido desativar o último administrador ativo.");
            usuario.Desativado = true;
            Salvar();
        }
    }

    public IReadOnlyList<(Guid Id, string NomeDeUsuario, CargoUsuario Cargo, bool Desativado)> ListarUsuarios(UsuarioAutenticado ator)
    {
        ExigirAdministrador(ator);
        lock (_gate) return _usuarios.Select(u => (u.Id, u.NomeDeUsuario, u.Cargo, u.Desativado)).ToArray();
    }

    private static UsuarioLocal CriarRegistro(string nome, string senha, CargoUsuario cargo)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(TamanhoSalt);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(senha, salt, Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
        return new UsuarioLocal { Id = Guid.NewGuid(), NomeDeUsuario = nome.Trim(), Cargo = cargo, Salt = salt, HashDaSenha = hash, Iteracoes = Iteracoes };
    }

    private static void ValidarNomeESenha(string nome, string senha)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length is < 3 or > 64 || nome.Any(char.IsControl))
            throw new ArgumentException("Nome de usuário inválido.");
        if (senha is null || Encoding.UTF8.GetByteCount(senha) < 14 || senha.Length > 256)
            throw new ArgumentException("A senha deve ter no mínimo 14 bytes e no máximo 256 caracteres.");
    }

    private void ExigirAdministrador(UsuarioAutenticado ator)
    {
        var sessao = RevalidarSessao(ator);
        if (sessao.Cargo is not (CargoUsuario.AdministradorDeRedes or CargoUsuario.Noc))
            throw new UnauthorizedAccessException("Somente NOC ou administrador de redes com sessão válida pode gerenciar usuários.");
    }

    private List<UsuarioLocal> Carregar()
    {
        if (!File.Exists(Caminho)) return [];
        var info = new FileInfo(Caminho);
        if (info.Length is < 1 or > MaximoBytesArquivo) throw new InvalidDataException("O arquivo de usuários está vazio ou excede o limite permitido.");
        byte[] protegido = File.ReadAllBytes(Caminho);
        byte[] claro = ProtecaoSegredosAplicacao.Provedor.Desproteger(protegido);
        try
        {
            var usuarios = JsonSerializer.Deserialize<List<UsuarioLocal>>(claro, JsonOptions) ?? throw new InvalidDataException("Cadastro local inválido.");
            if (usuarios.Count is 0 or > MaximoUsuarios || usuarios.Any(u => u is null || u.Id == Guid.Empty || string.IsNullOrWhiteSpace(u.NomeDeUsuario)
                || u.NomeDeUsuario.Trim().Length is < 3 or > 64 || u.NomeDeUsuario.Any(char.IsControl)
                || u.TentativasFalhas is < 0 or > 4 || !Enum.IsDefined(u.Cargo) || u.Salt is null || u.HashDaSenha is null
                || u.Salt.Length != TamanhoSalt || u.HashDaSenha.Length != TamanhoHash || u.Iteracoes is < 100_000 or > 2_000_000)
                || usuarios.Select(u=>u.Id).Distinct().Count()!=usuarios.Count
                || usuarios.Select(u=>u.NomeDeUsuario.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=usuarios.Count
                || !usuarios.Any(u=>!u.Desativado && u.Cargo==CargoUsuario.AdministradorDeRedes))
                throw new InvalidDataException("O cadastro local de usuários contém dados inválidos.");
            return usuarios;
        }
        finally { CryptographicOperations.ZeroMemory(claro); CryptographicOperations.ZeroMemory(protegido); }
    }

    private void Salvar()
    {
        Directory.CreateDirectory(Pasta);
        byte[] claro = JsonSerializer.SerializeToUtf8Bytes(_usuarios, JsonOptions);
        byte[] protegido = ProtecaoSegredosAplicacao.Provedor.Proteger(claro);
        string temporario = Caminho + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temporario, protegido); File.Move(temporario, Caminho, overwrite: true); }
        finally
        {
            CryptographicOperations.ZeroMemory(claro);
            CryptographicOperations.ZeroMemory(protegido);
            if (File.Exists(temporario)) File.Delete(temporario);
        }
    }
}
