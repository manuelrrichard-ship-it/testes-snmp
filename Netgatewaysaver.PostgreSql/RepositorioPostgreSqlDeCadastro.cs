using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.PostgreSql;

public sealed record CadastroPersistido(long Versao, string InventarioProtegido, string Topologia)
{
    public override string ToString() => $"Cadastro do NOC, revisão {Versao}";
}

public sealed class ConflitoDeCadastroException()
    : InvalidOperationException("O cadastro mudou em outra sessão. Reabra o aplicativo antes de editar.");

public sealed class RepositorioPostgreSqlDeCadastro(NpgsqlDataSource fonte)
{
    public async Task<CadastroPersistido?> LerAsync(CancellationToken ct)
    {
        await using var cmd = fonte.CreateCommand(
            "SELECT versao, inventario, topologia FROM ngs.cadastro_noc WHERE id = 1");
        await using var leitor = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await leitor.ReadAsync(ct).ConfigureAwait(false)) return null;
        return new(leitor.GetInt64(0), leitor.GetString(1), leitor.GetString(2));
    }

    public async Task<long> CriarAsync(string inventarioProtegido, string topologia, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO ngs.cadastro_noc(id, versao, inventario, topologia)
            VALUES (1, 1, @itens, @mapa)
            ON CONFLICT (id) DO NOTHING RETURNING versao
            """;
        await using var cmd = fonte.CreateCommand(sql);
        cmd.Parameters.Add("itens", NpgsqlDbType.Jsonb).Value = inventarioProtegido;
        cmd.Parameters.Add("mapa", NpgsqlDbType.Jsonb).Value = topologia;
        return await ExecutarAsync(cmd, ct).ConfigureAwait(false);
    }

    public async Task<long> AtualizarAsync(long versao, string? inventarioProtegido, string? topologia, CancellationToken ct)
    {
        if (versao < 1 || (inventarioProtegido is null) == (topologia is null))
            throw new ArgumentException("Informe a revisão e uma alteração de cadastro.");
        const string sql = """
            UPDATE ngs.cadastro_noc
            SET inventario = COALESCE(@itens, inventario), topologia = COALESCE(@mapa, topologia),
                versao = versao + 1, atualizado_em = now()
            WHERE id = 1 AND versao = @versao RETURNING versao
            """;
        await using var cmd = fonte.CreateCommand(sql);
        cmd.Parameters.Add("itens", NpgsqlDbType.Jsonb).Value = (object?)inventarioProtegido ?? DBNull.Value;
        cmd.Parameters.Add("mapa", NpgsqlDbType.Jsonb).Value = (object?)topologia ?? DBNull.Value;
        cmd.Parameters.AddWithValue("versao", versao);
        return await ExecutarAsync(cmd, ct).ConfigureAwait(false);
    }

    private static async Task<long> ExecutarAsync(NpgsqlCommand cmd, CancellationToken ct) =>
        await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is long versao ? versao : throw new ConflitoDeCadastroException();
}
