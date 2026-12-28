using System.Globalization;
using Microsoft.AspNetCore.Http;
using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Security;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal static class ConsultasNocV1
{
    internal static async Task ResponderAsync(HttpContext contexto, DadosNoc dados, ReceptorDeFluxos fluxos, CentralNoc central, CancellationToken ct)
    {
        var req = contexto.Request;
        var res = contexto.Response;
        if (req.Method != "GET")
        {
            res.StatusCode = StatusCodes.Status405MethodNotAllowed;
            res.Headers.Allow = "GET";
            return;
        }
        string rota = req.Path.Value!["/api/v1/".Length..];
        int limite = Inteiro(req.Query, "limite", 100, 1, 500);
        int deslocamento = Inteiro(req.Query, "deslocamento", 0, 0, 100000);
        var mapa = dados.Cadastro.Atual;
        switch (rota)
        {
            case "sondas":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, rota);
                var ciclos = dados.Sondas == null ? Array.Empty<CicloDePop>() : await dados.Sondas.ConsultarAsync(null,default,default,ct);
                await res.WriteAsJsonAsync(new { configurado = dados.Sondas != null,
                    itens = ciclos.Select(x => new { x.Pop,x.No,x.Intervalo,x.Instante,atual = x.Atual(DateTimeOffset.UtcNow),x.Leituras }) },ct);
                return;
            case "sondas/politicas":
            case "sondas/arquivo":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento,rota);
                if (dados.Sondas==null) throw new InvalidDataException("Ative o PostgreSQL.");
                var local=req.Query["pop"].ToString();
                if (rota=="sondas/politicas")
                    await res.WriteAsJsonAsync(await dados.Sondas.PoliticasAsync(local,ct),ct);
                else
                {
                    int dias=Inteiro(req.Query,"dias",30,7,365);
                    var ate=new DateTimeOffset(DateTime.UtcNow.Date);
                    await res.WriteAsJsonAsync(new {pop=local,inicio=ate.AddDays(-dias),fim=ate,
                        itens=await dados.Sondas.ResumirAsync(local,dias,ct)},ct);
                }
                return;
            case "sondas/sla":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, rota);
                if (dados.Sondas == null) throw new InvalidDataException("Ative o PostgreSQL para consultar as sondas.");
                var fim = DateTimeOffset.UtcNow;
                var inicio = fim.AddHours(-Inteiro(req.Query,"horas",24,1,24));
                string pop = req.Query["pop"].ToString();
                var serie = await dados.Sondas.ConsultarAsync(pop,inicio,fim,ct);
                await res.WriteAsJsonAsync(new { inicio,fim,pop,itens = AnaliseDeSerieDePop.Calcular(serie,inicio,fim) },ct);
                return;
            case "impacto":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, rota);
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarTopologia, rota);
                if (!Guid.TryParse(req.Query["origem"],out var origem) || !Guid.TryParse(req.Query["destino"],out var destino) ||
                    !double.TryParse(req.Query["demanda"],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var demanda) ||
                    req.Query.ContainsKey("queda") && !Guid.TryParse(req.Query["queda"],out _) ||
                    req.Query.ContainsKey("falha") && !Guid.TryParse(req.Query["falha"],out _))
                    throw new InvalidDataException("Confira os parâmetros de impacto.");
                var analise = await central.ImpactoAsync(req.Query["rede"].ToString(),origem,destino,
                    Guid.TryParse(req.Query["falha"],out var falha) ? falha : null,demanda,ct,Guid.TryParse(req.Query["queda"],out var queda)?queda:null);
                await res.WriteAsJsonAsync(analise,ct);
                return;
            case "fluxos":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, rota);
                string? exportador = req.Query.TryGetValue("exportador", out var filtro) ? filtro.ToString() : null;
                await res.WriteAsJsonAsync(dados.CentralExterna?await dados.ResumoRemotoAsync(exportador,ct):fluxos.Resumo(exportador), ct);
                return;
            case "fluxos/historico":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, rota);
                int minutos = Inteiro(req.Query, "minutos", 60, 60, 1440);
                if(dados.CentralExterna) await fluxos.Serie.AtualizarLeituraAsync(ct);
                await res.WriteAsJsonAsync(fluxos.Serie.Consultar(minutos, DateTimeOffset.UtcNow), ct);
                return;
            case "equipamentos":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario, rota);
                await PaginaAsync(dados.Equipamentos.OrderBy(d => d.Id).Select(d => new
                {
                    d.Id, nome = d.Name, endereco = d.Address, tipo = d.Type, fabricante = d.Vendor,
                    local = d.Location, snmpAtivo = d.SnmpEnabled
                }));
                return;
            case "topologia/pontos":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarTopologia, rota);
                await PaginaAsync(mapa.Pontos.OrderBy(p => p.Id));
                return;
            case "topologia/conexoes":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarTopologia, rota);
                await PaginaAsync(mapa.Enlaces.OrderBy(e => e.Id));
                return;
            case "sensores":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, rota);
                await PaginaAsync(mapa.Sondas.OrderBy(s => s.Id).Select(s => new
                {
                    s.Id, equipamentoId = s.Alvo, s.PontoMedido, s.Tipo, s.Rotulo, intervaloSegundos = s.Intervalo
                }));
                return;
            case "incidentes":
                SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, rota);
                IEnumerable<IncidenteDeRede> pagina = dados.Incidentes is RepositorioPostgreSqlDeIncidentes banco
                    ? await banco.ListarOperacionaisAsync(deslocamento, limite + 1, ct)
                    : (await dados.Incidentes.ListarAsync(ct)).Where(i => !i.DadosSimulados)
                        .OrderByDescending(i => i.AtualizadoEmUtc).ThenBy(i => i.Id).Skip(deslocamento);
                await PaginaAsync(pagina.Select(i => new
                {
                    i.Id, i.Titulo, i.AtualizadoEmUtc, severidade = i.Severidade.ToString(), estado = i.Estado.ToString()
                }), true);
                return;
        }
        if (rota.Split('/') is ["sensores", var valor, "leituras"] && Guid.TryParseExact(valor, "D", out var id)
            && mapa.Sondas.Any(s => s.Id == id))
        {
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, rota);
            if (deslocamento != 0) throw new InvalidDataException("Consulte as últimas leituras apenas com limite.");
            var agora = DateTimeOffset.UtcNow;
            var leituras = await dados.Historico.ConsultarAsync(id, agora.AddDays(-30), agora, limite, ct);
            await res.WriteAsJsonAsync(new
            {
                sensorId = id, limite,
                itens = leituras.Select(a => new { a.ColetadoEmUtc, a.Valor, unidade = a.Unidade.ToString(), a.Origem })
            }, ct);
            return;
        }
        res.StatusCode = StatusCodes.Status404NotFound;
        await res.WriteAsJsonAsync(new { erro = "Recurso não encontrado." }, ct);

        Task PaginaAsync<T>(IEnumerable<T> registros, bool paginado = false)
        {
            var itens = (paginado ? registros : registros.Skip(deslocamento)).Take(limite + 1).ToArray();
            return res.WriteAsJsonAsync(new
            {
                deslocamento, limite, haMais = itens.Length > limite, itens = itens.Take(limite)
            }, ct);
        }
    }

    private static int Inteiro(IQueryCollection query, string nome, int padrao, int min, int max)
    {
        if (!query.TryGetValue(nome, out var valor)) return padrao;
        if (valor.Count != 1 || !int.TryParse(valor[0], NumberStyles.None, CultureInfo.InvariantCulture, out int n)
            || n < min || n > max) throw new InvalidDataException($"Use {nome} de {min} a {max}.");
        return n;
    }
}
