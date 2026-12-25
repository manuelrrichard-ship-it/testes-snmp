using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class CorrelacionadorDeTopologiaFisica
{
    public ResultadoDeValidacaoDePortas Validar(
        IEnumerable<PontoFisicoDeRede> pontos,
        IEnumerable<PortaFisicaInventariada> portas,
        IEnumerable<ConexaoFisicaInventariada> conexoes)
    {
        ArgumentNullException.ThrowIfNull(pontos);
        ArgumentNullException.ThrowIfNull(portas);
        ArgumentNullException.ThrowIfNull(conexoes);
        var pontosLista = pontos.ToArray();
        var portasLista = portas.ToArray();
        var conexoesLista = conexoes.ToArray();
        var erros = new List<string>();
        var avisos = new List<string>();
        if (pontosLista.Select(p => p.Id).Distinct().Count() != pontosLista.Length)
            erros.Add("Há identificadores de ponto físico duplicados.");
        if (portasLista.Select(p => p.Id).Distinct().Count() != portasLista.Length)
            erros.Add("Há identificadores de porta duplicados.");
        var pontosPorId = pontosLista.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
        var portasPorId = portasLista.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());

        if (portasLista.Select(p => (p.PontoFisicoPaiId, p.Nome)).Distinct().Count() != portasLista.Length)
            erros.Add("Há portas com o mesmo nome no mesmo ponto físico.");

        foreach (var porta in portasLista)
        {
            if (!pontosPorId.ContainsKey(porta.PontoFisicoPaiId))
                erros.Add($"A porta '{porta.Nome}' referencia um ponto físico inexistente.");
            if (string.IsNullOrWhiteSpace(porta.Nome))
                erros.Add("Existe uma porta sem nome.");
            if (porta.IfIndex is <= 0)
                erros.Add($"A porta '{porta.Nome}' possui ifIndex inválido.");
            if (porta.VelocidadeBitsPorSegundo is < 0)
                erros.Add($"A porta '{porta.Nome}' possui velocidade negativa.");
            if (porta.AtualizadoEmUtc != default && porta.AtualizadoEmUtc.Kind != DateTimeKind.Utc)
                erros.Add($"A data de atualização da porta '{porta.Nome}' não está em UTC.");
        }

        foreach (var conexao in conexoesLista)
        {
            if (!portasPorId.ContainsKey(conexao.PortaOrigemId) || !portasPorId.ContainsKey(conexao.PortaDestinoId))
                erros.Add($"A conexão '{conexao.Id}' referencia uma porta inexistente.");
            if (conexao.PortaOrigemId == conexao.PortaDestinoId)
                erros.Add($"A conexão '{conexao.Id}' liga uma porta a ela própria.");
            if (!double.IsFinite(conexao.Confianca) || conexao.Confianca is < 0 or > 1)
                erros.Add($"A conexão '{conexao.Id}' possui confiança fora do intervalo de 0 a 1.");
            if (conexao.DistanciaKm is { } distancia && (!double.IsFinite(distancia) || distancia < 0) ||
                conexao.AtenuacaoDb is { } atenuacao && (!double.IsFinite(atenuacao) || atenuacao < 0))
                erros.Add($"A conexão '{conexao.Id}' possui distância ou atenuação inválida.");
            if (conexao.AtualizadoEmUtc.Kind != DateTimeKind.Utc)
                erros.Add($"A conexão '{conexao.Id}' não possui data UTC.");
            if (!conexao.Confirmada)
                avisos.Add($"A conexão '{conexao.Id}' é uma descoberta ou inferência ainda não confirmada.");
            if (conexao.Sentido == SentidoDaConexaoFisica.Desconhecido)
                avisos.Add($"O sentido da conexão '{conexao.Id}' não foi determinado.");
        }

        return new ResultadoDeValidacaoDePortas(erros.Count == 0, erros, avisos.Distinct().ToArray());
    }

    public ResultadoDeCaminhoFisico EncontrarCaminho(
        Guid portaOrigemId,
        Guid portaDestinoId,
        IEnumerable<PortaFisicaInventariada> portas,
        IEnumerable<ConexaoFisicaInventariada> conexoes,
        bool exigirSomenteConexoesConfirmadas = false)
    {
        ArgumentNullException.ThrowIfNull(portas);
        ArgumentNullException.ThrowIfNull(conexoes);
        var portasLista = portas.ToArray();
        var conexoesLista = conexoes.ToArray();
        if (portasLista.Select(p => p.Id).Distinct().Count() != portasLista.Length)
            return Falha("O inventário contém identificadores de porta duplicados.");
        var portasPorId = portasLista.ToDictionary(p => p.Id);
        if (!portasPorId.ContainsKey(portaOrigemId) || !portasPorId.ContainsKey(portaDestinoId))
            return Falha("A porta de origem ou destino não existe no inventário.");
        if (portaOrigemId == portaDestinoId)
            return new ResultadoDeCaminhoFisico(true, [], true, 1, []);

        var adjacencias = new Dictionary<Guid, List<ConexaoFisicaInventariada>>();
        foreach (var conexao in conexoesLista)
        {
            if (conexao.Sentido == SentidoDaConexaoFisica.Desconhecido ||
                !double.IsFinite(conexao.Confianca) || conexao.Confianca is < 0 or > 1)
                continue;
            if (exigirSomenteConexoesConfirmadas && !conexao.Confirmada)
                continue;
            if (!portasPorId.ContainsKey(conexao.PortaOrigemId) || !portasPorId.ContainsKey(conexao.PortaDestinoId))
                continue;
            Adicionar(conexao.PortaOrigemId, conexao);
            if (conexao.Sentido == SentidoDaConexaoFisica.Bidirecional)
                Adicionar(conexao.PortaDestinoId, conexao);
        }

        var fila = new Queue<Guid>();
        var anterior = new Dictionary<Guid, (Guid Porta, ConexaoFisicaInventariada Conexao)>();
        var visitadas = new HashSet<Guid> { portaOrigemId };
        fila.Enqueue(portaOrigemId);
        while (fila.Count > 0 && !visitadas.Contains(portaDestinoId))
        {
            var atual = fila.Dequeue();
            if (!adjacencias.TryGetValue(atual, out var saidas))
                continue;
            foreach (var conexao in saidas)
            {
                var proxima = conexao.PortaOrigemId == atual ? conexao.PortaDestinoId : conexao.PortaOrigemId;
                if (!visitadas.Add(proxima))
                    continue;
                anterior[proxima] = (atual, conexao);
                fila.Enqueue(proxima);
            }
        }

        if (!visitadas.Contains(portaDestinoId))
            return Falha(exigirSomenteConexoesConfirmadas
                ? "Não existe caminho composto exclusivamente por conexões confirmadas."
                : "Não foi encontrado caminho físico com as conexões e sentidos cadastrados.");

        var trechos = new List<TrechoDoCaminhoFisico>();
        var cursor = portaDestinoId;
        while (cursor != portaOrigemId)
        {
            var passo = anterior[cursor];
            var conexao = passo.Conexao;
            trechos.Add(new TrechoDoCaminhoFisico(
                conexao.Id,
                passo.Porta,
                cursor,
                conexao.Tipo,
                conexao.Evidencia,
                conexao.Confianca,
                conexao.Confirmada));
            cursor = passo.Porta;
        }
        trechos.Reverse();
        var avisos = trechos.Where(t => !t.Confirmada)
            .Select(t => $"A conexão '{t.ConexaoId}' ainda não foi confirmada.").ToList();
        var sentidosDesconhecidos = conexoesLista.Any(c => c.Sentido == SentidoDaConexaoFisica.Desconhecido);
        if (sentidosDesconhecidos)
            avisos.Add("Há conexões com sentido desconhecido; elas não foram tratadas como bidirecionais.");

        return new ResultadoDeCaminhoFisico(
            true,
            trechos,
            trechos.All(t => t.Confirmada),
            trechos.Min(t => t.Confianca),
            avisos);

        void Adicionar(Guid origem, ConexaoFisicaInventariada conexao)
        {
            if (!adjacencias.TryGetValue(origem, out var lista))
                adjacencias[origem] = lista = [];
            lista.Add(conexao);
        }

        static ResultadoDeCaminhoFisico Falha(string aviso) =>
            new(false, [], false, 0, [aviso]);
    }
}
