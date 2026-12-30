using Netgatewaysaver.Models;

namespace Netgatewaysaver.Noc;

public sealed record CanalOpticoNoc(Guid Id, Guid Alvo, string Nome, string PortaLinha, string PortaCliente, string Sentido,
    long FrequenciaMHz, int LarguraMHz, double? CapacidadeGbps, string Circuito, Guid[] Sensores);

public sealed partial class CadastroNoc
{
    internal static void ValidarCanaisOpticos(Cadastro c, IReadOnlyList<DispositivoInventariado>? inventario = null)
    {
        var canais = c.CanaisOpticos ?? [];
        if (canais.Length > 4096 || canais.Any(x => x is null) || canais.Select(x => x.Id).Distinct().Count() != canais.Length)
            throw new InvalidDataException("Cadastro óptico inválido.");
        var ativos = inventario?.Select(x => x.Id).ToHashSet();
        var sensores = c.Sondas.ToDictionary(s => s.Id);
        HashSet<Guid> usados = [];
        HashSet<(Guid, string, string, long)> slots = [];
        foreach (var canal in canais)
        {
            Texto(canal.Nome); Texto(canal.PortaLinha); Texto(canal.PortaCliente,true); Texto(canal.Circuito,true);
            if (canal.Id == Guid.Empty || canal.Alvo == Guid.Empty || ativos is not null && !ativos.Contains(canal.Alvo)
                || canal.Sentido is not ("TX" or "RX" or "Bidirecional")
                || canal.FrequenciaMHz is < 100_000_000 or > 500_000_000
                || (canal.FrequenciaMHz - 193_100_000) % 6250 != 0
                || canal.LarguraMHz is < 12500 or > 1_000_000 || canal.LarguraMHz % 12500 != 0
                || canal.CapacidadeGbps is double cap && (!double.IsFinite(cap) || cap <= 0 || cap > 100000)
                || canal.Sensores is null || canal.Sensores.Length > 24
                || !slots.Add((canal.Alvo,canal.PortaLinha.Trim().ToUpperInvariant(),canal.Sentido,canal.FrequenciaMHz)))
                throw new InvalidDataException("Canal inválido ou frequência/slot fora da grade.");
            foreach (Guid id in canal.Sensores)
                if (!usados.Add(id) || !sensores.TryGetValue(id,out var sensor) || sensor.Alvo != canal.Alvo ||
                    !sensor.Tipo.StartsWith("optical.", StringComparison.Ordinal))
                    throw new InvalidDataException("Sensor óptico deve pertencer ao próprio equipamento e a apenas um canal.");
        }
    }

    internal Task SalvarCanalOpticoAsync(CanalOpticoNoc canal,CancellationToken ct) => AlterarAsync(ct,c =>
    {
        if (canal.Id == Guid.Empty) canal=canal with {Id=Guid.NewGuid()};
        else if (!(c.CanaisOpticos??[]).Any(x=>x.Id==canal.Id)) throw new InvalidDataException("Canal inexistente.");
        var novo=c with {CanaisOpticos=[..(c.CanaisOpticos??[]).Where(x=>x.Id!=canal.Id),canal]};
        ValidarCanaisOpticos(novo,inventario());
        return novo;
    });

    internal Task ExcluirCanalOpticoAsync(Guid id,CancellationToken ct) => AlterarAsync(ct,c =>
    {
        if (!(c.CanaisOpticos??[]).Any(x=>x.Id==id)) throw new InvalidDataException("Canal inexistente.");
        return c with {CanaisOpticos=(c.CanaisOpticos??[]).Where(x=>x.Id!=id).ToArray()};
    });
}

internal static class PainelOptico
{
    internal static bool Sobrepostos(CanalOpticoNoc a, CanalOpticoNoc b) =>
        a.Id != b.Id && a.Alvo == b.Alvo && string.Equals(a.PortaLinha.Trim(),b.PortaLinha.Trim(),StringComparison.OrdinalIgnoreCase)
        && (a.Sentido == b.Sentido || a.Sentido == "Bidirecional" || b.Sentido == "Bidirecional")
        && 2 * Math.Abs(a.FrequenciaMHz-b.FrequenciaMHz) < (long)a.LarguraMHz+b.LarguraMHz;

    internal static object Consultar(CadastroNoc cadastro,Guid alvo,IReadOnlyList<EstadoAtualDeSensor> medidas,DateTimeOffset agora)
    {
        var c = cadastro.Atual;
        var leituras = medidas.Where(x => !x.DadosSimulados).DistinctBy(x=>x.SensorId).ToDictionary(x=>x.SensorId);
        var regras = cadastro.Resolver(c,leituras);
        var sensores = c.Sondas.Where(s=>s.Alvo==alvo && s.Tipo.StartsWith("optical.",StringComparison.Ordinal)).ToDictionary(s=>s.Id);
        var canais = (c.CanaisOpticos??[]).Where(x=>x.Alvo==alvo).OrderBy(x=>x.PortaLinha).ThenBy(x=>x.FrequenciaMHz).ToArray();
        var vinculados = canais.SelectMany(x=>x.Sensores).ToHashSet();

        object Medida(Sonda s)
        {
            var leitura=leituras.GetValueOrDefault(s.Id);
            var regra=regras[s.Id];
            bool recente = !regra.Pausado && !regra.Dependente && leitura?.UltimaColetaUtc is DateTimeOffset quando &&
                quando <= agora && quando >= agora.AddSeconds(-Math.Max(30,2*regra.Intervalo)) &&
                leitura.Estado is (EstadoDeSensor.Saudavel or EstadoDeSensor.Aviso or EstadoDeSensor.Critico) &&
                leitura.ValorAtual is double v && double.IsFinite(v);
            return new
            {
                s.Id, s.Tipo, s.Rotulo, s.Oid, s.UnidadeCanal,
                unidade=Netgatewaysaver.Services.Sensores.CatalogoDeSensores.Obter(s.Tipo)?.Unidade.ToString(),
                valor=recente ? leitura!.ValorAtual : null,
                estado=regra.Pausado?"Pausado":regra.Dependente?"Dependente":recente?leitura!.Estado.ToString():"SemDados",
                instante=leitura?.UltimaColetaUtc
            };
        }
        return new
        {
            alvo, instante=agora,
            canais=canais.Select(canal => new
            {
                canal,
                comprimentoNm=299792458000d/canal.FrequenciaMHz,
                sobreposicoes=canais.Where(outro=>Sobrepostos(canal,outro)).Select(x=>x.Id).ToArray(),
                medicoes=canal.Sensores.Where(sensores.ContainsKey).Select(id=>Medida(sensores[id])),
                enlaces=c.Enlaces.Where(e=> (e.A==alvo || e.B==alvo) &&
                    !string.IsNullOrWhiteSpace(canal.Circuito) && string.Equals(e.Circuito,canal.Circuito,StringComparison.OrdinalIgnoreCase))
                    .Select(e=>new { e.Id,e.A,e.B,e.PortaA,e.PortaB,e.Camada,e.Circuito })
            }),
            semCanal=sensores.Values.Where(s=>!vinculados.Contains(s.Id)).Select(Medida)
        };
    }
}
