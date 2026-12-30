namespace Netgatewaysaver.Services.Notificacoes;

public enum CanalDeNotificacao { Webhook, Smtp }
public enum SeveridadeDeNotificacao { Informativa, Aviso, Critica }

public sealed record NotificacaoOperacional(Guid Id, DateTimeOffset CriadaEmUtc, string Origem,
    SeveridadeDeNotificacao Severidade, string Titulo, string Mensagem,
    IReadOnlyDictionary<string, string> Atributos, bool Simulada = false, string? EquipeDestino = null);

public sealed record DestinoWebhook(string Nome, Uri Endereco, IReadOnlySet<string> HostsPermitidos,
    IReadOnlySet<SeveridadeDeNotificacao> Severidades, bool Ativo = true)
{
    public void Validar()
    {
        ArgumentNullException.ThrowIfNull(Endereco);
        ArgumentNullException.ThrowIfNull(HostsPermitidos);
        ArgumentNullException.ThrowIfNull(Severidades);
        if (string.IsNullOrWhiteSpace(Nome) || Nome.Length > 100 || Endereco.Scheme != Uri.UriSchemeHttps
            || Endereco.Port != 443 || HostsPermitidos.Count == 0 || Severidades.Count == 0 || !HostsPermitidos.Any(host => string.Equals(host, Endereco.IdnHost, StringComparison.OrdinalIgnoreCase))
            || Endereco.UserInfo.Length != 0 || Endereco.Fragment.Length != 0)
            throw new ArgumentException("Destino webhook inválido ou fora da allowlist.");
    }
}

public interface ICanalDeNotificacao
{
    Task EnviarAsync(NotificacaoOperacional notificacao, CancellationToken cancellationToken = default);
}


public sealed record RotaDeNotificacao(string Nome, IReadOnlySet<SeveridadeDeNotificacao> Severidades,
    IReadOnlySet<string> Origens, ICanalDeNotificacao Canal, bool Ativa = true,
    IReadOnlySet<string>? Equipes = null)
{
    public void Validar()
    {
        if (string.IsNullOrWhiteSpace(Nome) || Nome.Length > 100 || Severidades is null || Severidades.Count == 0
            || Origens is null || Origens.Count > 100 || Canal is null
            || Origens.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 256)
            || Equipes is { Count: > 100 } || Equipes?.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 100) == true)
            throw new ArgumentException("Rota de notificação inválida.");
    }
}
