using System.Security.Cryptography;
using System.Text;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.Services;

public sealed class ExportadorDeInventarioFisico
{
    public LoteDeDadosCorporativos CriarLoteDePortasCsv(
        IEnumerable<PontoFisicoDeRede> pontos,
        IEnumerable<PortaFisicaInventariada> portas)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExportarDados, "integracao:exportar-inventario-portas");
        ArgumentNullException.ThrowIfNull(pontos);
        ArgumentNullException.ThrowIfNull(portas);

        var pontosPorId = pontos.ToDictionary(p => p.Id);
        var construtor = new StringBuilder();
        construtor.Append("Ponto;Localizacao;Porta;Fabricante;Modelo;Slot;Placa;IfName;IfIndex;MeioFisico;Conector;Velocidade_bps;EstadoAdministrativo;EstadoOperacional;CanalDWDM;AtualizadoEmUTC\r\n");

        foreach (var porta in portas.OrderBy(p => p.PontoFisicoPaiId).ThenBy(p => p.Nome, StringComparer.OrdinalIgnoreCase))
        {
            pontosPorId.TryGetValue(porta.PontoFisicoPaiId, out var ponto);
            var campos = new[]
            {
                ponto?.Nome ?? "PONTO_NAO_CADASTRADO",
                ponto?.Localizacao ?? string.Empty,
                porta.Nome,
                porta.Fabricante,
                porta.Modelo,
                porta.Slot ?? string.Empty,
                porta.Placa ?? string.Empty,
                porta.IfName ?? string.Empty,
                porta.IfIndex?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                porta.MeioFisico.ToString(),
                porta.TipoDeConector ?? string.Empty,
                porta.VelocidadeBitsPorSegundo?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                porta.EstadoAdministrativo.ToString(),
                porta.EstadoOperacional.ToString(),
                porta.IdentificadorDoCanalDwdm ?? string.Empty,
                porta.AtualizadoEmUtc == default ? string.Empty : porta.AtualizadoEmUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
            };
            construtor.AppendJoin(';', campos.Select(EscaparCsv));
            construtor.Append("\r\n");
        }

        var conteudo = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(construtor.ToString());
        var hash = Convert.ToHexString(SHA256.HashData(conteudo));
        return new LoteDeDadosCorporativos(
            "inventario-portas-fisicas",
            "1.0.0",
            DateTime.UtcNow,
            FormatoDeIntercambioDeDados.Csv,
            "text/csv; charset=utf-8",
            conteudo,
            hash);
    }

    private static string EscaparCsv(string valor)
    {
        var primeiroConteudo = 0;
        while (primeiroConteudo < valor.Length && char.IsWhiteSpace(valor[primeiroConteudo]))
            primeiroConteudo++;
        if (primeiroConteudo < valor.Length && "=+-@".Contains(valor[primeiroConteudo]))
            valor = "'" + valor;
        if (valor.IndexOfAny([';', '"', '\r', '\n']) >= 0)
            return $"\"{valor.Replace("\"", "\"\"")}\"";
        return valor;
    }
}
