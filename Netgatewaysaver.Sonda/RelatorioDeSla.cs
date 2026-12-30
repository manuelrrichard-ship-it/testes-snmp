using System.Globalization;
using System.Text;
using Netgatewaysaver.Models;
using Netgatewaysaver.PostgreSql;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Sonda;

internal static class RelatorioDeSla
{
    public static async Task GerarAsync(RepositorioDeSondas banco,string pop,string pasta,DateTimeOffset fim,CancellationToken ct)
    {
        var inicio = fim.AddDays(-1);
        var indicadores = AnaliseDeSerieDePop.Calcular(await banco.ConsultarAsync(pop,inicio,fim,ct),inicio,fim);
        await banco.ConsolidarAsync(pop,DateOnly.FromDateTime(inicio.UtcDateTime),indicadores,ct);
        string nome = Path.Combine(pasta,$"sla-{pop}-{inicio:yyyy-MM-dd}");
        await GravarAsync(nome+".json",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { pop,inicio,fim,indicadores },PlanoDeColeta.Json),ct);
        await GravarAsync(nome+".csv",AgendaDeRelatorios.Csv(indicadores),ct);
        await GravarAsync(nome+".pdf",Pdf(pop,inicio,indicadores),ct);
    }

    internal static async Task GravarAsync(string arquivo,byte[] dados,CancellationToken ct)
    {
        string tmp = arquivo+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { await File.WriteAllBytesAsync(tmp,dados,ct); File.Move(tmp,arquivo,true); }
        finally { File.Delete(tmp); }
    }

    internal static byte[] Pdf(string pop,DateTimeOffset data,IReadOnlyList<IndicadorDePop> dados,DateOnly? ultimoDia=null)
    {
        using var stream = new MemoryStream();
        List<long> offsets = [];
        void Escrever(string s) => stream.Write(Encoding.Latin1.GetBytes(s));
        void Objeto(string texto)
        {
            offsets.Add(stream.Position);
            Escrever($"{offsets.Count} 0 obj\n{texto}\nendobj\n");
        }
        string Percentual(double? v) => v?.ToString("0.00",CultureInfo.GetCultureInfo("pt-BR"))+(v == null ? "n/d" : "%");
        Escrever("%PDF-1.4\n");
        int paginas = Math.Max(1,(dados.Count+29)/30);
        Objeto("<< /Type /Catalog /Pages 2 0 R >>");
        Objeto($"<< /Type /Pages /Count {paginas} /Kids [{string.Join(" ",Enumerable.Range(0,paginas).Select(i => $"{4+i*2} 0 R"))}] >>");
        Objeto("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>");
        for (int i = 0; i < paginas; i++)
        {
            Objeto($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Resources << /Font << /F1 3 0 R >> >> /Contents {5+i*2} 0 R >>");
            StringBuilder texto = new("BT /F1 16 Tf 0.03 0.21 0.34 rg 32 550 Td\n");
            void Linha(string s) => texto.Append('<').Append(Convert.ToHexString(Encoding.Latin1.GetBytes(s))).Append("> Tj 0 -14 Td\n");
            Linha($"Netgatewaysaver   |   SLA observado   |   {pop}   |   {data:dd/MM/yyyy}"+(ultimoDia is {} ate?$" a {ate:dd/MM/yyyy}":"")+" UTC");
            texto.Append("/F1 9 Tf 0 -12 Td\n");
            if(ultimoDia!=null) Linha("SLA ponderado pela cobertura dos dias. Cobertura do período inclui dias sem dados.");
            else Linha("Disponibilidade = tempo sem estado crítico / tempo medido. Cobertura = tempo medido / 24 h.");
            Linha("Cada amostra vale até a próxima leitura ou por um intervalo. Lacunas e dependências bloqueadas ficam fora do tempo medido.");
            Linha("");
            Linha($"{"Sensor",-96} {"Amostras",9} {"Cobertura",12} {"Disponível",13}");
            foreach (var x in dados.Skip(i*30).Take(30))
                Linha($"{x.Id,-96} {x.Amostras,9} {Percentual(x.Cobertura),12} {Percentual(x.Disponibilidade),13}");
            if (dados.Count == 0) Linha(ultimoDia!=null?"Nenhum indicador corresponde ao filtro.":"Sem leituras no período. Disponibilidade indeterminada.");
            Linha("");
            Linha($"Página {i+1} de {paginas}    |    Conferir limites e cobertura antes de avaliar metas contratuais.");
            texto.Append("ET\n");
            Objeto($"<< /Length {texto.Length} >>\nstream\n{texto}endstream");
        }
        var inicio = stream.Position;
        Escrever($"xref\n0 {offsets.Count+1}\n0000000000 65535 f \n");
        foreach (var o in offsets) Escrever(o.ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Escrever($"trailer\n<< /Size {offsets.Count+1} /Root 1 0 R >>\nstartxref\n{inicio}\n%%EOF\n");
        return stream.ToArray();
    }
}
