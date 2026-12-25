using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.Services;

public sealed class ExportadorOperacionalCompleto
{
    private static readonly JsonSerializerOptions OpcoesJson = new(JsonSerializerDefaults.Web);

    public LoteDeDadosCorporativos CriarLote(IEnumerable<RegistroOperacionalExportavel> registros,
        string nomeDoConjunto = "inventario-operacional-integrado")
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExportarDados, "integracao:exportar-operacao-integrada");
        ArgumentNullException.ThrowIfNull(registros);
        var validos = registros.Where(r => r.Id != Guid.Empty && !string.IsNullOrWhiteSpace(r.ChaveTecnica) &&
            !string.IsNullOrWhiteSpace(r.Origem) && r.AtualizadoEmUtc.Kind == DateTimeKind.Utc)
            .OrderBy(r => r.Tipo).ThenBy(r => r.ChaveTecnica, StringComparer.Ordinal).ToArray();
        var sb = new StringBuilder("Id;Tipo;ChaveTecnica;DadosJson;AtualizadoEmUTC;Origem;ClassificacaoDeDados\r\n");
        foreach (var registro in validos)
        {
            using var documento = JsonDocument.Parse(registro.DadosJson);
            var dadosNormalizados = JsonSerializer.Serialize(documento.RootElement, OpcoesJson);
            sb.AppendJoin(';', new[] { registro.Id.ToString("D"), registro.Tipo.ToString(), registro.ChaveTecnica,
                dadosNormalizados, registro.AtualizadoEmUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                registro.Origem, registro.ClassificacaoDeDados }.Select(Escapar));
            sb.Append("\r\n");
        }
        var bytes = new UTF8Encoding(true).GetBytes(sb.ToString());
        return new LoteDeDadosCorporativos(nomeDoConjunto, "2.0.0", DateTime.UtcNow,
            FormatoDeIntercambioDeDados.Csv, "text/csv; charset=utf-8", bytes,
            Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static string Escapar(string valor)
    {
        var inicio = valor.AsSpan().TrimStart();
        if (!inicio.IsEmpty && "=+-@".Contains(inicio[0])) valor = "'" + valor;
        return valor.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? $"\"{valor.Replace("\"", "\"\"")}\"" : valor;
    }
}
