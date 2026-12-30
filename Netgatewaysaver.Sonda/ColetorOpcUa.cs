using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Netgatewaysaver.Sonda;

internal static class ColetorOpcUa
{
    private static readonly SemaphoreSlim vagas=new(4,4);

    private static async Task<string> LerLimitadoAsync(StreamReader leitor,int max,CancellationToken ct)
    {
        char[] bloco=new char[1024];var resultado=new StringBuilder();
        while(true)
        {
            int n=await leitor.ReadAsync(bloco.AsMemory(),ct);
            if(n==0)return resultado.ToString();
            if(resultado.Length+n>max)throw new InvalidDataException("Resposta do conector OPC UA excede o limite.");
            resultado.Append(bloco,0,n);
        }
    }

    internal static async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaOpcUa.Validar(m))throw new InvalidDataException();
        string? python=Environment.GetEnvironmentVariable("NGS_OPCUA_PYTHON");
        string script=Path.Combine(AppContext.BaseDirectory,"OpcUa","consultar.py");
        if(string.IsNullOrWhiteSpace(python) || !Path.IsPathFullyQualified(python) ||
           python.StartsWith(@"\\",StringComparison.Ordinal) || !File.Exists(python) || !File.Exists(script))
            throw new InvalidDataException("Instale o conector OPC UA e configure o interpretador local.");
        string segredo=m.Credencial();
        if(segredo.Length>24576)throw new InvalidDataException("Credencial OPC UA excede o limite.");
        using var doc=JsonDocument.Parse(segredo,new JsonDocumentOptions{MaxDepth=8});
        string entrada=JsonSerializer.Serialize(new {tipo=m.Tipo,alvo=m.Alvo,porta=m.Porta,campo=m.Campo,config=doc.RootElement});
        if(Encoding.UTF8.GetByteCount(entrada)>65536)throw new InvalidDataException();
        var inicio=new ProcessStartInfo
        {
            FileName=python,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(script)!,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        inicio.ArgumentList.Add("-I");inicio.ArgumentList.Add("-B");inicio.ArgumentList.Add(script);
        inicio.Environment.Clear();
        foreach(string chave in new[]{"SystemRoot","WINDIR","TEMP","TMP","LANG","LC_ALL"})
        {
            string? valor=Environment.GetEnvironmentVariable(chave);
            if(!string.IsNullOrEmpty(valor))inicio.Environment[chave]=valor;
        }
        await vagas.WaitAsync(ct);
        try
        {
            using var processo=new Process{StartInfo=inicio};
            if(!processo.Start())throw new IOException("Não iniciou conector OPC UA.");
            try
            {
                var saida=LerLimitadoAsync(processo.StandardOutput,4096,ct);
                var erro=LerLimitadoAsync(processo.StandardError,8192,ct);
                await processo.StandardInput.WriteAsync(entrada.AsMemory(),ct);
                processo.StandardInput.Close();
                await Task.WhenAll(saida,erro,processo.WaitForExitAsync(ct));
                if(processo.ExitCode==2)throw new InvalidDataException("Configuração ou identidade OPC UA recusada.");
                if(processo.ExitCode!=0)throw new IOException("Falha na coleta OPC UA.");
                using var resposta=JsonDocument.Parse(await saida,new JsonDocumentOptions{MaxDepth=4});
                var raiz=resposta.RootElement;
                if(raiz.ValueKind!=JsonValueKind.Object || !raiz.TryGetProperty("valor",out var valor) ||
                   valor.ValueKind!=JsonValueKind.Number || !valor.TryGetDouble(out double numero) || !double.IsFinite(numero) ||
                   !raiz.TryGetProperty("unidade",out var unidade) || unidade.ValueKind!=JsonValueKind.String ||
                   unidade.GetString() is not string u || u.Length>24 || u.Any(char.IsControl))
                    throw new InvalidDataException("Resposta numérica OPC UA inválida.");
                return (numero,u);
            }
            finally
            {
                if(!processo.HasExited)
                {
                    try{processo.Kill(entireProcessTree:true);}
                    catch(InvalidOperationException){}
                    catch(System.ComponentModel.Win32Exception){}
                }
            }
        }
        finally{vagas.Release();}
    }
}
