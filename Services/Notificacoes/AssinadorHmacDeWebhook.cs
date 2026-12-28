using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Netgatewaysaver.Services.Notificacoes;

public sealed class AssinadorHmacDeWebhook : IDisposable
{
    private bool descartado;
    private readonly object trava = new();
    private readonly byte[] segredo;
    public string IdentificadorDaChave { get; }

    public AssinadorHmacDeWebhook(string identificadorDaChave, ReadOnlySpan<byte> segredo)
    {
        if (string.IsNullOrWhiteSpace(identificadorDaChave) || identificadorDaChave.Length > 64
            || identificadorDaChave.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_'))
            throw new ArgumentException("Identificador de chave inválido.", nameof(identificadorDaChave));
        if (segredo.Length < 32) throw new ArgumentException("A chave HMAC deve possuir pelo menos 256 bits.", nameof(segredo));
        IdentificadorDaChave = identificadorDaChave;
        this.segredo = segredo.ToArray();
    }

    public CabecalhosAssinadosWebhook Assinar(NotificacaoOperacional notificacao, DateTimeOffset? instante = null)
    {
        lock (trava)
        {
            ObjectDisposedException.ThrowIf(descartado, this);
            ArgumentNullException.ThrowIfNull(notificacao);
            if (notificacao.Id == Guid.Empty || notificacao.CriadaEmUtc.Offset != TimeSpan.Zero
                || !Enum.IsDefined(notificacao.Severidade) || string.IsNullOrWhiteSpace(notificacao.Mensagem) || notificacao.Mensagem.Length > 4096
                || string.IsNullOrWhiteSpace(notificacao.Titulo) || notificacao.Titulo.Length > 256
                || string.IsNullOrWhiteSpace(notificacao.Origem) || notificacao.Origem.Length > 256
                || notificacao.Atributos is null || notificacao.Atributos.Count > 64
                || notificacao.Atributos.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Value is null || x.Key.Length > 128 || x.Value.Length > 1024))
                throw new ArgumentException("Notificação fora dos limites de assinatura.", nameof(notificacao));
            byte[] corpo = JsonSerializer.SerializeToUtf8Bytes(notificacao);
            if (corpo.Length > 65536) throw new ArgumentException("Payload webhook excede 64 KiB.", nameof(notificacao));
            long timestamp = (instante ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
            byte[] prefixo = Encoding.UTF8.GetBytes($"{timestamp}.{notificacao.Id:D}.{IdentificadorDaChave}.");
            byte[] canonico = new byte[prefixo.Length + corpo.Length];
            prefixo.CopyTo(canonico, 0);
            corpo.CopyTo(canonico, prefixo.Length);
            byte[] assinatura = HMACSHA256.HashData(segredo, canonico);
            string assinaturaTexto = "v1=" + Convert.ToBase64String(assinatura);
            CryptographicOperations.ZeroMemory(canonico);
            CryptographicOperations.ZeroMemory(assinatura);
            CryptographicOperations.ZeroMemory(prefixo);
            return new(timestamp, notificacao.Id, IdentificadorDaChave, assinaturaTexto, corpo);
        }
    }

    public bool Validar(ReadOnlySpan<byte> corpo, long timestamp, Guid id, string assinatura,
        TimeSpan tolerancia, DateTimeOffset? agora = null)
    {
        lock (trava)
        {
            if (descartado || corpo.Length > 65536 || assinatura is null || assinatura.Length != 47
                || id == Guid.Empty || tolerancia < TimeSpan.Zero || tolerancia > TimeSpan.FromMinutes(10)
                || !assinatura.StartsWith("v1=", StringComparison.Ordinal)) return false;
            for (int i = 3; i < assinatura.Length; i++)
                if (!(assinatura[i] is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/' or '=')) return false;
            long atual = (agora ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
            if (Math.Abs((double)atual - timestamp) > tolerancia.TotalSeconds) return false;
            byte[] recebido;
            try { recebido = Convert.FromBase64String(assinatura[3..]); }
            catch (FormatException) { return false; }
            if (recebido.Length != 32) { CryptographicOperations.ZeroMemory(recebido); return false; }
            byte[] prefixo = Encoding.UTF8.GetBytes($"{timestamp}.{id:D}.{IdentificadorDaChave}.");
            byte[] canonico = new byte[prefixo.Length + corpo.Length];
            prefixo.CopyTo(canonico, 0);
            corpo.CopyTo(canonico.AsSpan(prefixo.Length));
            byte[] esperado = HMACSHA256.HashData(segredo, canonico);
            bool valido = CryptographicOperations.FixedTimeEquals(recebido, esperado);
            CryptographicOperations.ZeroMemory(prefixo);
            CryptographicOperations.ZeroMemory(canonico);
            CryptographicOperations.ZeroMemory(esperado);
            CryptographicOperations.ZeroMemory(recebido);
            return valido;
        }
    }

    public void Dispose()
    {
        lock (trava)
        {
            if (descartado) return;
            CryptographicOperations.ZeroMemory(segredo);
            descartado = true;
        }
    }
}

public sealed record CabecalhosAssinadosWebhook(long TimestampUnix, Guid IdentificadorDoEvento,
    string IdentificadorDaChave, string Assinatura, byte[] Corpo);
