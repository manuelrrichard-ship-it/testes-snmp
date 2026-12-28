using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed class SerieDeFluxos(IHistoricoDeFluxos repositorio)
{
    private readonly Guid sessao = Guid.NewGuid();
    private readonly Lock trava = new();
    private readonly Dictionary<DateTimeOffset, MinutoDeFluxos> anteriores = [];
    private readonly Dictionary<DateTimeOffset, MinutoDeFluxos> atuais = [];
    private readonly HashSet<DateTimeOffset> pendentes = [];
    private DateTimeOffset proximaLeitura;
    private DateTimeOffset proximaLimpeza;
    private DateTimeOffset? ultimaGravacao;
    private bool carregado, falhaLeitura, falhaGravacao, falhaExpurgo;

    internal void Registrar(IReadOnlyList<Fluxo> dados, DateTimeOffset agora)
    {
        if (dados.Count == 0) return;
        decimal bytes = 0, tcp = 0, udp = 0, ipv6 = 0;
        long amostrados = 0;
        foreach (var f in dados)
        {
            bytes += f.Bytes;
            if (f.Protocolo == 6) tcp += f.Bytes;
            if (f.Protocolo == 17) udp += f.Bytes;
            if (f.Origem.Contains(':')) ipv6 += f.Bytes;
            if (f.Formato == "sFlow v5" || f.Amostragem > 1) amostrados++;
        }
        var minuto = MinutoDeFluxos.Inicio(agora);
        var item = new MinutoDeFluxos(minuto, dados.Count, bytes, tcp, udp, ipv6, amostrados);
        lock (trava)
        {
            if (atuais.TryGetValue(minuto, out var anterior)) item = anterior.Somar(item);
            else Limpar(atuais, minuto.AddMinutes(-1439));
            atuais[minuto] = item;
            pendentes.Add(minuto);
        }
    }

    private void Limpar(Dictionary<DateTimeOffset, MinutoDeFluxos> minutos, DateTimeOffset corte)
    {
        foreach (var chave in minutos.Keys)
        {
            if (chave >= corte) continue;
            minutos.Remove(chave);
            if (minutos == atuais) pendentes.Remove(chave);
        }
    }

    internal object Consultar(int minutos, DateTimeOffset agora)
    {
        if (minutos is not (60 or 360 or 1440)) throw new InvalidDataException("Use 60, 360 ou 1440 minutos.");
        var fim = MinutoDeFluxos.Inicio(agora);
        var inicio = fim.AddMinutes(1 - minutos);
        List<MinutoDeFluxos> itens = [];
        object armazenamento;
        lock (trava)
        {
            for (var t = inicio; t <= fim; t = t.AddMinutes(1))
            {
                anteriores.TryGetValue(t, out var valor);
                if (atuais.TryGetValue(t, out var atual)) valor = valor?.Somar(atual) ?? atual;
                if (valor is not null) itens.Add(valor);
            }
            armazenamento = new
            {
                tipo = repositorio is ArquivoDeFluxos ? "JSON" : "PostgreSQL",
                carregado, falhaLeitura, falhaGravacao, falhaExpurgo, ultimaGravacao, pendentes = pendentes.Count
            };
        }
        return new
        {
            minutos, inicio, ate = agora, comDados = itens.Count, armazenamento,
            registros = itens.Sum(m => m.Registros), bytes = itens.Sum(m => m.Bytes), tcp = itens.Sum(m => m.Tcp),
            udp = itens.Sum(m => m.Udp), ipv6 = itens.Sum(m => m.Ipv6), amostrados = itens.Sum(m => m.Amostrados), itens
        };
    }

    internal async Task AtualizarLeituraAsync(CancellationToken ct)
    {
        var agora=DateTimeOffset.UtcNow;
        lock(trava) if(agora<proximaLeitura) return;
        var salvos=await repositorio.LerAsync(MinutoDeFluxos.Inicio(agora).AddMinutes(-1439),sessao,ct);
        lock(trava)
        {
            anteriores.Clear();
            foreach(var m in salvos) anteriores[m.Minuto]=m;
            carregado=true;
            proximaLeitura=agora.AddSeconds(20);
        }
    }
    internal async Task SincronizarAsync(DateTimeOffset agora, CancellationToken ct, bool encerrando = false)
    {
        var fim = MinutoDeFluxos.Inicio(agora);
        var corte = fim.AddMinutes(-1439);
        MinutoDeFluxos[] lote;
        lock (trava)
        {
            Limpar(atuais, corte);
            Limpar(anteriores, corte);
            lote = pendentes.Select(m => atuais[m]).ToArray();
        }
        if (lote.Length != 0)
        {
            try
            {
                await repositorio.GravarAsync(sessao, lote, ct);
                lock (trava)
                {
                    foreach (var item in lote)
                        if (atuais.GetValueOrDefault(item.Minuto) == item) pendentes.Remove(item.Minuto);
                    ultimaGravacao = agora;
                    falhaGravacao = false;
                }
            }
            catch (Exception) when (!ct.IsCancellationRequested) { lock (trava) falhaGravacao = true; }
        }
        if (encerrando) return;
        if (agora >= proximaLeitura)
        {
            try
            {
                var salvos = await repositorio.LerAsync(corte, sessao, ct);
                lock (trava)
                {
                    anteriores.Clear();
                    foreach (var m in salvos)
                        if (m.Minuto >= corte && m.Minuto <= fim) anteriores[m.Minuto] = m;
                    carregado = true;
                    falhaLeitura = false;
                }
                proximaLeitura = agora.AddMinutes(repositorio is ArquivoDeFluxos ? 60 : 1);
            }
            catch (Exception) when (!ct.IsCancellationRequested) { lock (trava) falhaLeitura = true; }
        }
        if (agora >= proximaLimpeza)
        {
            try
            {
                await repositorio.ExpurgarAsync(corte, ct);
                proximaLimpeza = agora.AddHours(1);
                lock (trava) falhaExpurgo = false;
            }
            catch (Exception) when (!ct.IsCancellationRequested) { lock (trava) falhaExpurgo = true; }
        }
    }
}
