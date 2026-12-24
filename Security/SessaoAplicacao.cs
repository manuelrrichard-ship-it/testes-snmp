namespace Netgatewaysaver.Security;

public static class SessaoAplicacao
{
    private static readonly object Gate = new();
    private static AutenticadorLocal? _autenticador;
    private static ControleDeAcesso? _controle;
    private static UsuarioAutenticado? _usuario;

    public static UsuarioAutenticado UsuarioAtual
    {
        get
        {
            lock (Gate)
            {
                if (_autenticador is null || _usuario is null) throw new UnauthorizedAccessException("Não há sessão autenticada.");
                _usuario = _autenticador.RevalidarSessao(_usuario);
                return _usuario;
            }
        }
    }

    public static void Iniciar(AutenticadorLocal autenticador, ControleDeAcesso controle, UsuarioAutenticado usuario)
    {
        lock (Gate) { _autenticador = autenticador; _controle = controle; _usuario = usuario; }
        _ = UsuarioAtual;
    }

    public static void Encerrar()
    {
        lock (Gate) { _usuario = null; _controle = null; _autenticador = null; }
    }

    public static void Exigir(PermissaoAplicacao permissao, string escopoOperacao)
    {
        UsuarioAutenticado usuario;
        ControleDeAcesso controle;
        lock (Gate)
        {
            if (_autenticador is null || _controle is null || _usuario is null)
                throw new UnauthorizedAccessException("Ação bloqueada: faça login novamente.");
            _usuario = _autenticador.RevalidarSessao(_usuario);
            usuario = _usuario;
            controle = _controle;
        }
        var decisao = controle.Avaliar(usuario, permissao);
        if (decisao.Permitido) return;
        if (decisao.ExigeAprovacao && controle.PodeExecutarComAprovacao(usuario, permissao, escopoOperacao)) return;
        throw new UnauthorizedAccessException(decisao.ExigeAprovacao
            ? "Esta operação exige aprovação prévia do NOC/Administrador para este alvo e escopo exatos."
            : decisao.Motivo);
    }
}
