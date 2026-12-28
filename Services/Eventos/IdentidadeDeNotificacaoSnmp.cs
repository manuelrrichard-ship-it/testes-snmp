using System.Security.Cryptography;
using System.Text;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public static class IdentidadeDeNotificacaoSnmp
{
    public static Guid Criar(ReadOnlySpan<byte> datagrama)
    {
        if (datagrama.IsEmpty) throw new ArgumentException("Datagrama vazio não possui identidade.", nameof(datagrama));
        byte[] hash = SHA256.HashData(datagrama);
        return ConverterHash(hash);
    }

    public static Guid Criar(string origem, string engineIdHex, string contextEngineIdHex,
        string contextName, string usuarioSnmp, string tipoPdu, int requestId, int engineBoots, string oidDaNotificacao,
        IReadOnlyList<VariavelDeNotificacaoSnmp> variaveis)
    {
        if (string.IsNullOrWhiteSpace(origem) || string.IsNullOrWhiteSpace(engineIdHex)
            || string.IsNullOrWhiteSpace(tipoPdu) || string.IsNullOrWhiteSpace(oidDaNotificacao)
            || variaveis is null || variaveis.Count > 256)
            throw new ArgumentException("Campos semânticos insuficientes para identidade SNMP.");
        using var fluxo = new MemoryStream(512);
        using (var escritor = new BinaryWriter(fluxo, Encoding.UTF8, true))
        {
            escritor.Write(origem);
            escritor.Write(engineIdHex);
            escritor.Write(contextEngineIdHex ?? string.Empty);
            escritor.Write(contextName ?? string.Empty);
            escritor.Write(usuarioSnmp ?? string.Empty);
            escritor.Write(tipoPdu);
            escritor.Write(requestId);
            escritor.Write(engineBoots);
            escritor.Write(oidDaNotificacao);
            escritor.Write(variaveis.Count);
            foreach (var variavel in variaveis)
            {
                escritor.Write(variavel.Oid ?? string.Empty);
                escritor.Write(variavel.Tipo ?? string.Empty);
                escritor.Write(variavel.Valor ?? string.Empty);
            }
            escritor.Flush();
        }
        byte[] hash = SHA256.HashData(fluxo.GetBuffer().AsSpan(0, checked((int)fluxo.Length)));
        return ConverterHash(hash);
    }

    private static Guid ConverterHash(byte[] hash)
    {
        try
        {
            var identificador = new Guid(hash.AsSpan(0, 16));
            return identificador == Guid.Empty ? new Guid("00000000-0000-0000-0000-000000000001") : identificador;
        }
        finally { CryptographicOperations.ZeroMemory(hash); }
    }
}
