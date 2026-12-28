using Npgsql;
using NpgsqlTypes;
using System.Text.Json;
using System.Net;

namespace Netgatewaysaver.Noc;

internal static class FluxosDaCentral
{
    internal static async Task PublicarAsync(NpgsqlConnection lider,ReceptorDeFluxos fluxos,CancellationToken ct)
    {
        var geral=JsonSerializer.SerializeToElement(fluxos.Resumo(),JsonSerializerOptions.Web);
        var dados=new Dictionary<string,object>{{"geral",geral}};
        foreach(var item in geral.GetProperty("exportadores").EnumerateArray().Take(16))
        {
            var ip=item.GetProperty("ip").GetString()!;
            dados[ip]=fluxos.Resumo(ip);
        }
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO ngs.resumo_fluxos(id,resumo) VALUES(1,$1)
            ON CONFLICT(id) DO UPDATE SET instante=clock_timestamp(),resumo=excluded.resumo
            """,lider);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(dados,JsonSerializerOptions.Web));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<object> LerAsync(NpgsqlDataSource fonte,string? exportador,CancellationToken ct)
    {
        var campo=exportador==null?"geral":IPAddress.TryParse(exportador,out var endereco)?endereco.ToString():
            throw new InvalidDataException("Informe um IP de exportador válido.");
        await using var cmd=fonte.CreateCommand("SELECT resumo -> ($1::text) FROM ngs.resumo_fluxos WHERE id=1 AND instante>now()-interval '45 seconds'");
        cmd.Parameters.AddWithValue(campo);
        if(await cmd.ExecuteScalarAsync(ct) is not string json) throw new InvalidDataException("Resumo expirado ou exportador fora dos 16 principais.");
        return JsonSerializer.Deserialize<JsonElement>(json);
    }
}
