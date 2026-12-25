using System.Globalization;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Campo;

internal readonly record struct PosicaoDoCursor(DateTimeOffset AtualizadaEmUtc, Guid Id);

public static class CursorDeOrdensDeServico
{
    public static string Criar(OrdemDeServicoDeCampo ultima)
    {
        ArgumentNullException.ThrowIfNull(ultima);
        if (ultima.Id == Guid.Empty) throw new ArgumentException("A ordem não possui identificador válido.", nameof(ultima));
        var conteudo = string.Create(CultureInfo.InvariantCulture, $"{ultima.AtualizadaEmUtc.UtcDateTime.Ticks}:{ultima.Id:N}");
        return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(conteudo));
    }

    internal static PosicaoDoCursor? Interpretar(string? cursor)
    {
        if (cursor is null) return null;
        if (cursor.Length is < 1 or > 128) throw new ArgumentException("Cursor inválido.", nameof(cursor));

        try
        {
            var texto = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var partes = texto.Split(':', StringSplitOptions.None);
            if (partes.Length != 2 ||
                !long.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
                ticks < DateTimeOffset.MinValue.UtcDateTime.Ticks || ticks > DateTimeOffset.MaxValue.UtcDateTime.Ticks ||
                !Guid.TryParseExact(partes[1], "N", out var id) || id == Guid.Empty)
            {
                throw new ArgumentException("Cursor inválido.", nameof(cursor));
            }

            return new PosicaoDoCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        }
        catch (FormatException ex)
        {
            throw new ArgumentException("Cursor inválido.", nameof(cursor), ex);
        }
    }

    internal static bool EstaDepois(OrdemDeServicoDeCampo ordem, PosicaoDoCursor? posicao)
    {
        if (posicao is null) return true;
        var comparacaoDeData = ordem.AtualizadaEmUtc.CompareTo(posicao.Value.AtualizadaEmUtc);
        return comparacaoDeData < 0 || (comparacaoDeData == 0 && ordem.Id.CompareTo(posicao.Value.Id) > 0);
    }
}
