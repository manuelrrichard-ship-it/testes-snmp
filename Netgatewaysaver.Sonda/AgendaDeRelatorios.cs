using System.Globalization;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Services.Notificacoes;

namespace Netgatewaysaver.Sonda;

internal sealed class AgendaDeRelatorios(PlanoDeColeta plano,string pasta)
{
    private DateTimeOffset proxima;

    internal static byte[] Csv(IReadOnlyList<IndicadorDePop> itens)
    {
        var cultura=CultureInfo.GetCultureInfo("pt-BR");
        string Numero(double? valor)=>valor?.ToString("0.######",cultura)??"";
        string Texto(string v)
        {
            var s=v.Replace("\r"," ").Replace("\n"," ").Replace("\t"," ").Trim();
            if (s.Length>0 && "=+-@".Contains(s[0])) s="'"+s;
            return "\""+s.Replace("\"","\"\"")+"\"";
        }
        var texto=new StringBuilder("Sensor;Amostras;Disponibilidade (%);Cobertura (%);Último valor;Unidade\r\n");
        foreach (var x in itens)
            texto.AppendLine(string.Join(";",Texto(x.Id),x.Amostras.ToString(cultura),Numero(x.Disponibilidade),Numero(x.Cobertura),Numero(x.Ultimo),Texto(x.Unidade)));
        return Encoding.UTF8.GetBytes("\uFEFF"+texto);
    }

    public async Task ExecutarAsync(RepositorioDeSondas banco,CanaisOperacionais canais,DateTimeOffset agora,CancellationToken ct)
    {
        if (plano.Relatorios is not {Length:>0} || agora<proxima || agora.UtcDateTime.Hour<plano.HoraRelatorioUtc) return;
        proxima=agora.AddMinutes(10);
        var hoje=DateOnly.FromDateTime(agora.UtcDateTime);
        foreach (var periodo in plano.Relatorios)
        {
            var fim=periodo switch {
                "semana"=>hoje.AddDays(-(((int)hoje.DayOfWeek+6)%7)),
                "mes"=>new DateOnly(hoje.Year,hoje.Month,1),
                _=>hoje
            };
            var inicio=periodo switch {"semana"=>fim.AddDays(-7),"mes"=>fim.AddMonths(-1),_=>fim.AddDays(-1)};
            string raiz=Path.Combine(pasta,$"relatorio-{plano.Pop}-{periodo}-{inicio:yyyyMMdd}");
            if (File.Exists(raiz+".pronto")) continue;
            var todos=await banco.ResumirPeriodoAsync(plano.Pop,inicio,fim,ct);
            if(todos.Count==0) continue;
            var itens=todos.Where(x=>x.Id.StartsWith(plano.PrefixoRelatorio,StringComparison.Ordinal) &&
                (plano.MetaSla==null && plano.CoberturaMinima==0 || x.Disponibilidade==null ||
                 x.Disponibilidade<plano.MetaSla || x.Cobertura<plano.CoberturaMinima)).OrderBy(x=>x.Disponibilidade).ToList();
            var data=new DateTimeOffset(inicio.ToDateTime(TimeOnly.MinValue),TimeSpan.Zero);
            await RelatorioDeSla.GravarAsync(raiz+".pdf",RelatorioDeSla.Pdf(plano.Pop,data,itens,fim.AddDays(-1)),ct);
            await RelatorioDeSla.GravarAsync(raiz+".csv",Csv(itens),ct);
            await RelatorioDeSla.GravarAsync(raiz+".json",JsonSerializer.SerializeToUtf8Bytes(new {plano.Pop,inicio,fimExclusivo=fim,plano.MetaSla,plano.PrefixoRelatorio,plano.CoberturaMinima,itens},PlanoDeColeta.Json),ct);
            if (canais.TemCorreio)
            {
                var titulo=$"SLA · {plano.Pop} · {inicio:dd/MM/yyyy} a {fim.AddDays(-1):dd/MM/yyyy} UTC";
                if(itens.Count==0)
                    await canais.RelatarAsync(new NotificacaoOperacional(Guid.NewGuid(),agora,plano.Pop,
                        SeveridadeDeNotificacao.Informativa,titulo,"Nenhum indicador corresponde ao filtro.",new Dictionary<string,string>()),ct);
                var lotes=itens.OrderBy(i=>i.Disponibilidade).ThenBy(i=>i.Cobertura).Chunk(20).ToArray();
                for (int i=0;i<lotes.Length;i++)
                {
                    var mensagem=string.Join("\n",lotes[i].Select(x=>x.Id+" · SLA "+
                        (x.Disponibilidade?.ToString("0.00",CultureInfo.InvariantCulture)??"n/d")+
                        " · cobertura "+x.Cobertura.ToString("0.00",CultureInfo.InvariantCulture)+"%"));
                    await canais.RelatarAsync(new NotificacaoOperacional(Guid.NewGuid(),agora,plano.Pop,
                        SeveridadeDeNotificacao.Informativa,$"{titulo} · {i+1}/{lotes.Length}",mensagem,new Dictionary<string,string>()),ct);
                }
            }
            await RelatorioDeSla.GravarAsync(raiz+".pronto",Encoding.UTF8.GetBytes(agora.ToString("O",CultureInfo.InvariantCulture)),ct);
        }
    }
}
