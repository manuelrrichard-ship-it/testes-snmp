using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Services.Notificacoes;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.Sonda;

internal static class EnvioDeRelatorios
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static string Config(string chave)=>Environment.GetEnvironmentVariable("NGS_RELATORIOS_SMTP_"+chave)??"";
    private sealed record Trabalho(Guid Agenda,long Revisao,DateTimeOffset Instante,string Resultado,int Tentativas);

    internal static byte[] Csv(ResultadoEntrePops r)
    {
        static string Texto(string? v)
        {
            string s=(v??"").Replace("\r"," ").Replace("\n"," ").Replace("\t"," ");
            if(s.TrimStart().Length>0&&"=+-@".Contains(s.TrimStart()[0]))s="'"+s;
            return "\""+s.Replace("\"","\"\"")+"\"";
        }
        var csv=new StringBuilder("\uFEFFPeríodo;Coluna;Unidade;Valor;Motivo\r\n");
        foreach(var l in r.Linhas)
        foreach(var c in l.Celulas)
            csv.Append(Texto(l.Periodo)).Append(';').Append(Texto(c.Nome)).Append(';').Append(Texto(c.Unidade)).Append(';')
                .Append(c.Valor?.ToString("R",CultureInfo.InvariantCulture)).Append(';').Append(Texto(c.Motivo)).Append("\r\n");
        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private static async Task EnviarAsync(Trabalho t,CancellationToken ct)
    {
        string host=Config("HOST"),usuario=Config("USER"),remetente=Config("FROM"),senha=Config("PASSWORD");
        string[] destinatarios=Config("TO").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        if(destinatarios.Length==0)throw new InvalidDataException("Configure destinatários locais de relatórios.");
        int porta=int.TryParse(Config("PORT"),out int p)?p:587;
        OAuthDeEmail? oauth=null;
        if(Config("OAUTH") is {Length:>0} segredo)
        {
            if(segredo.Length>16384||senha.Length>0)throw new InvalidDataException();
            using var doc=JsonDocument.Parse(segredo,new JsonDocumentOptions{MaxDepth=8});
            oauth=new OAuthDeEmail(doc.RootElement);
            if(host.Length==0)host=oauth.Host("smtp");
            if(usuario.Length==0)usuario=oauth.Usuario;
            if(remetente.Length==0)remetente=oauth.Usuario;
            oauth.Vincular("smtp",host,porta,usuario);
            if(remetente!=oauth.Usuario)throw new InvalidDataException();
            senha=await oauth.ObterTokenAsync(ct);
        }
        var r=JsonSerializer.Deserialize<ResultadoEntrePops>(t.Resultado,Json)??throw new InvalidDataException();
        byte[] id=SHA256.HashData(Encoding.UTF8.GetBytes(t.Agenda.ToString("D")+"/"+t.Revisao.ToString(CultureInfo.InvariantCulture)+"/"+t.Instante.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture)));
        var aviso=new NotificacaoOperacional(new Guid(id.AsSpan(0,16)),r.GeradoEmUtc,"relatorio-central",SeveridadeDeNotificacao.Informativa,
            "Relatório agendado","Segue o relatório calculado da central em CSV e JSON"+(r.Layout?.AnexarPdf==true?" e PDF":"")+". Lacunas não foram substituídas por zeros. Título: "+r.Titulo,
            new Dictionary<string,string>());
        var cfg=new ConfiguracaoSmtpSeguro(host,porta,remetente,destinatarios,usuario,senha,Timeout:TimeSpan.FromSeconds(60),UsarOAuth2:oauth!=null);
        var anexos=new List<AnexoSmtp>{new("relatorio.csv","text/csv",Csv(r)),new("relatorio.json","application/json",Encoding.UTF8.GetBytes(t.Resultado))};
        if(r.Layout?.AnexarPdf==true)anexos.Add(new("relatorio.pdf","application/pdf",ExportacaoDeRelatorio.Pdf(r)));
        await new CanalSmtpSeguro(cfg).EnviarComAnexosAsync(aviso,anexos,ct);
    }

    internal static async Task RodarAsync(string conexao,CancellationToken ct)
    {
        await using var bancos=new BancosDaSonda(conexao);
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var conn=await bancos.SessaoAsync(ct);
                await using var trava=new NpgsqlCommand("SELECT pg_try_advisory_lock(728194,18)",conn);
                if(await trava.ExecuteScalarAsync(ct) is not true)continue;
                await using(var cancelar=new NpgsqlCommand("""
                    UPDATE ngs.execucoes_relatorios e SET envio_estado='cancelado',envio_concluido=clock_timestamp()
                    FROM ngs.agendas_relatorios a WHERE e.agenda=a.id AND e.envio_estado='pendente'
                    AND (NOT a.ativo OR NOT a.enviar_email OR a.revisao<>e.revisao)
                    """,conn))
                    await cancelar.ExecuteNonQueryAsync(ct);
                var lista=new List<Trabalho>();
                await using(var cmd=new NpgsqlCommand("""
                    SELECT e.agenda,e.revisao,e.instante,e.resultado,e.envio_tentativas FROM ngs.execucoes_relatorios e
                    JOIN ngs.agendas_relatorios a ON a.id=e.agenda AND a.revisao=e.revisao
                    WHERE a.ativo AND a.enviar_email AND e.envio_estado='pendente' AND e.envio_proxima<=now()
                    AND e.resultado IS NOT NULL ORDER BY e.envio_proxima LIMIT 3
                    """,conn))
                await using(var r=await cmd.ExecuteReaderAsync(ct))
                    while(await r.ReadAsync(ct))lista.Add(new(r.GetGuid(0),r.GetInt64(1),r.GetFieldValue<DateTimeOffset>(2),r.GetString(3),r.GetInt32(4)));
                foreach(var t in lista)
                {
                    string? erro=null;
                    await using(var conferir=new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM ngs.agendas_relatorios WHERE id=$1 AND revisao=$2 AND ativo AND enviar_email)",conn))
                    {
                        conferir.Parameters.AddWithValue(t.Agenda);conferir.Parameters.AddWithValue(t.Revisao);
                        if(await conferir.ExecuteScalarAsync(ct) is not true)continue;
                    }
                    try
                    {
                        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);prazo.CancelAfter(TimeSpan.FromSeconds(90));
                        await EnviarAsync(t,prazo.Token);
                    }
                    catch(Exception e) when(!ct.IsCancellationRequested&&e is not OutOfMemoryException){erro=e.GetType().Name;}
                    string estado=erro==null?"entregue":t.Tentativas>=2?"erro":"pendente";
                    await using var salvar=new NpgsqlCommand("""
                        UPDATE ngs.execucoes_relatorios SET envio_estado=$1,envio_tentativas=envio_tentativas+1,envio_erro=$2,
                            envio_proxima=clock_timestamp()+interval '10 minutes',envio_concluido=CASE WHEN $1='pendente' THEN NULL ELSE clock_timestamp() END
                        WHERE agenda=$3 AND revisao=$4 AND instante=$5 AND envio_estado='pendente'
                        """,conn);
                    salvar.Parameters.AddWithValue(estado);salvar.Parameters.AddWithValue(NpgsqlDbType.Text,(object?)erro??DBNull.Value);
                    salvar.Parameters.AddWithValue(t.Agenda);salvar.Parameters.AddWithValue(t.Revisao);salvar.Parameters.AddWithValue(t.Instante);
                    await salvar.ExecuteNonQueryAsync(ct);
                }
            }
            catch(Exception e) when(!ct.IsCancellationRequested&&e is not OutOfMemoryException)
            {Console.Error.WriteLine("Envio de relatórios: "+e.GetType().Name);}
        }while(await timer.WaitForNextTickAsync(ct));
    }
}
