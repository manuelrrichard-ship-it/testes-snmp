using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class MetricasDeApi
{
    private static double Numero(JsonElement dado) => dado.ValueKind==JsonValueKind.Number?dado.GetDouble():
        double.Parse(dado.GetString()??"",NumberStyles.Float,CultureInfo.InvariantCulture);

    private static JsonElement Unico(JsonElement lista) => lista.GetArrayLength()==1?lista[0]:
        throw new InvalidDataException("Filtre a consulta para uma única série.");

    private static DateTimeOffset Hora(JsonElement t)
    {
        if (t.ValueKind==JsonValueKind.String && t.TryGetDateTimeOffset(out var iso)) return iso;
        return DateTimeOffset.FromUnixTimeSeconds(checked((long)Numero(t)));
    }

    private static double Recente(DateTimeOffset quando,double valor,int minutos=20)
    {
        if (quando<DateTimeOffset.UtcNow.AddMinutes(-minutos) || quando>DateTimeOffset.UtcNow.AddMinutes(1))
            throw new InvalidDataException("Amostra fora da janela de atualização.");
        return valor;
    }

    internal static double Azure(JsonElement raiz,string campo,int minutos=20,string? metrica=null,string? entidade=null,string? dimensao="EntityName")
    {
        var item=Unico(raiz.GetProperty("value"));
        if(metrica!=null && !string.Equals(item.GetProperty("name").GetProperty("value").GetString(),metrica,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Métrica Azure divergente.");
        var serie=Unico(item.GetProperty("timeseries"));
        if(entidade!=null && (!serie.TryGetProperty("metadatavalues",out var metadata) ||
            !metadata.EnumerateArray().Any(v=>string.Equals(v.GetProperty("name").GetProperty("value").GetString(),dimensao,StringComparison.OrdinalIgnoreCase)
                && string.Equals(v.GetProperty("value").GetString(),entidade,StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Dimensão Azure divergente.");
        var dados=serie.GetProperty("data");
        var ponto=dados.EnumerateArray().Where(x=>x.TryGetProperty(campo,out var valor) && valor.ValueKind==JsonValueKind.Number)
            .OrderByDescending(x=>Hora(x.GetProperty("timeStamp"))).First();
        return Recente(Hora(ponto.GetProperty("timeStamp")),Numero(ponto.GetProperty(campo)),minutos);
    }

    internal static double Google(JsonElement raiz,bool estado=false)
    {
        if (raiz.TryGetProperty("nextPageToken",out var pag) && !string.IsNullOrEmpty(pag.GetString())) throw new InvalidDataException();
        var p=Unico(raiz.GetProperty("timeSeries")).GetProperty("points").EnumerateArray()
            .OrderByDescending(x=>Hora(x.GetProperty("interval").GetProperty("endTime"))).First();
        var valor=p.GetProperty("value");
        return Recente(Hora(p.GetProperty("interval").GetProperty("endTime")),
            estado?(valor.GetProperty("boolValue").GetBoolean()?1d:0d):
            Numero(valor.TryGetProperty("doubleValue",out var n)?n:valor.GetProperty("int64Value")));
    }

    internal static double EstadoVmAzure(JsonElement raiz)
    {
        string codigo=raiz.GetProperty("statuses").EnumerateArray().Select(x=>x.GetProperty("code").GetString())
            .Single(x=>x!=null && x.StartsWith("PowerState/",StringComparison.OrdinalIgnoreCase))!;
        return codigo.ToLowerInvariant() switch
        {
            "powerstate/running"=>1,
            "powerstate/starting" or "powerstate/stopping" or "powerstate/stopped" or
            "powerstate/deallocating" or "powerstate/deallocated"=>0,
            _=>throw new InvalidDataException("Estado de energia desconhecido.")
        };
    }

    internal static double CloudWatch(JsonElement raiz,string serie)
    {
        var item=raiz.GetProperty("MetricDataResults").EnumerateArray().Single(v=>v.GetProperty("Id").GetString()==serie);
        if (item.GetProperty("StatusCode").GetString()!="Complete") throw new InvalidDataException();
        var instantes=item.GetProperty("Timestamps");
        var valores=item.GetProperty("Values");
        if (instantes.GetArrayLength()!=valores.GetArrayLength()) throw new InvalidDataException();
        int index=Enumerable.Range(0,instantes.GetArrayLength()).OrderByDescending(i=>Hora(instantes[i])).First();
        return Recente(Hora(instantes[index]),Numero(valores[index]));
    }

    internal static double AlarmeAws(JsonElement raiz,string nome)
    {
        if(raiz.TryGetProperty("NextToken",out var token) && token.ValueKind==JsonValueKind.String && !string.IsNullOrEmpty(token.GetString()))
            throw new InvalidDataException("Resposta AWS paginada.");
        var alarmes=new List<JsonElement>();
        foreach(string grupo in new[]{"MetricAlarms","CompositeAlarms"})
            if(raiz.TryGetProperty(grupo,out var lista))
                alarmes.AddRange(lista.EnumerateArray().Where(x=>x.GetProperty("AlarmName").GetString()==nome));
        if(alarmes.Count!=1) throw new InvalidDataException("Alarme ausente ou ambíguo.");
        return alarmes[0].GetProperty("StateValue").GetString() switch
        {
            "OK"=>0,"ALARM"=>1,"INSUFFICIENT_DATA"=>2,
            _=>throw new InvalidDataException("Estado desconhecido.")
        };
    }

    private static double Prometheus(JsonElement raiz)
    {
        if (raiz.GetProperty("status").GetString()!="success") throw new InvalidDataException();
        var dados=raiz.GetProperty("data");
        var par=dados.GetProperty("resultType").GetString() switch {
            "vector"=>Unico(dados.GetProperty("result")).GetProperty("value"),
            "scalar"=>dados.GetProperty("result"),
            _=>throw new InvalidDataException()};
        return Recente(Hora(par[0]),Numero(par[1]));
    }

    internal static async Task<(double,string)> MedirAsync(HttpClient http,Medicao m,CancellationToken ct)
    {
        using var pedido=new HttpRequestMessage(HttpMethod.Get,new Uri(m.Alvo,UriKind.Absolute));
        if (!string.IsNullOrEmpty(m.Segredo)) pedido.Headers.Authorization=new AuthenticationHeaderValue("Bearer",m.Credencial());
        using var res=await http.SendAsync(pedido,ct);
        if (m.Tipo=="web.status") return ((int)res.StatusCode,"HTTP");
        res.EnsureSuccessStatusCode();
        if (m.Tipo=="web.bytes") return ((await res.Content.ReadAsByteArrayAsync(ct)).LongLength,"bytes");
        if (m.Tipo=="web.expressao")
        {
            var texto=await res.Content.ReadAsStringAsync(ct);
            return (Regex.IsMatch(texto,m.Campo,RegexOptions.NonBacktracking|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(250))?1:0,"presente");
        }
        using var doc=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
        var raiz=doc.RootElement;
        switch (m.Tipo)
        {
            case "azure.metrica":return (Azure(raiz,m.Campo),m.Unidade);
            case "google.metrica":return (Google(raiz),m.Unidade);
            case "aws.gateway":return (CloudWatch(raiz,m.Campo),m.Unidade);
            case "prometheus":return (Prometheus(raiz),m.Unidade);
            case "kubernetes.node":
                if (raiz.GetProperty("kind").GetString()!="Node") throw new InvalidDataException();
                return (raiz.GetProperty("status").GetProperty("conditions").EnumerateArray()
                    .Single(x=>x.GetProperty("type").GetString()=="Ready").GetProperty("status").GetString()=="True"?1:0,"pronto");
            case "kubernetes.pendentes": case "kubernetes.falhos":
                if (raiz.GetProperty("kind").GetString()!="PodList" ||
                    raiz.GetProperty("metadata").TryGetProperty("continue",out var resto) && !string.IsNullOrEmpty(resto.GetString()))
                    throw new InvalidDataException();
                string fase=m.Tipo=="kubernetes.pendentes"?"Pending":"Failed";
                return (raiz.GetProperty("items").EnumerateArray().Count(x=>x.GetProperty("status").GetProperty("phase").GetString()==fase),"pods");
            case "kubernetes.jobs":
                if(raiz.GetProperty("kind").GetString()!="Job") throw new InvalidDataException();
                return (raiz.GetProperty("status").TryGetProperty("failed",out var falhas)?falhas.GetInt32():0,"falhas");
            case "kubernetes.pod":
                if (raiz.GetProperty("kind").GetString()!="Pod") throw new InvalidDataException();
                return (raiz.GetProperty("status").GetProperty("conditions").EnumerateArray()
                    .Single(x=>x.GetProperty("type").GetString()=="Ready").GetProperty("status").GetString()=="True"?1:0,"pronto");
            case "kubernetes.reinicios":
                if (raiz.GetProperty("kind").GetString()!="Pod") throw new InvalidDataException();
                return (raiz.GetProperty("status").GetProperty("containerStatuses").EnumerateArray().Sum(x=>x.GetProperty("restartCount").GetInt64()),"reinícios");
            case "nuvem.json":
                var dado=raiz;
                foreach (string campo in m.Campo.Split('.',StringSplitOptions.RemoveEmptyEntries))
                    dado=dado.ValueKind==JsonValueKind.Array?dado[int.Parse(campo,CultureInfo.InvariantCulture)]:dado.GetProperty(campo);
                return (Numero(dado),m.Unidade);
            default:throw new InvalidDataException();
        }
    }
}
