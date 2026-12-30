using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal sealed record ScriptAutorizado(string Id,string Modo,string Executavel,string Sha256,string? Script=null,string? Sha256Script=null,int Timeout=15);
internal sealed record CanalDeScript(double Valor,string Unidade);
internal sealed class ColetorDeScripts
{
    private const int LimiteManifesto=65536,LimiteSaida=65536;
    private static readonly SemaphoreSlim vagas=new(2,2);
    private ConcurrentDictionary<string,Lazy<Task<IReadOnlyDictionary<string,CanalDeScript>>>> rodada=new(StringComparer.Ordinal);

    internal void IniciarRodada()=>rodada=new(StringComparer.Ordinal);

    internal async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaScript.Validar(m))throw new InvalidDataException("Sensor personalizado inválido.");
        var tarefa=rodada.GetOrAdd(m.Alvo,id=>new Lazy<Task<IReadOnlyDictionary<string,CanalDeScript>>>(
            ()=>ExecutarAsync(id,ct),LazyThreadSafetyMode.ExecutionAndPublication));
        var canais=await tarefa.Value.WaitAsync(ct);
        if(!canais.TryGetValue(m.Campo,out var canal))throw new InvalidDataException("Canal do script indisponível.");
        if(m.Tipo=="script.estado")
        {
            if(canal.Valor is not (0 or 1))throw new InvalidDataException("Estado deve ser 0 ou 1.");
            return (canal.Valor,"estado");
        }
        return (canal.Valor,canal.Unidade);
    }

    private static string CaminhoLocal(string? caminho)
    {
        if(string.IsNullOrWhiteSpace(caminho)||!Path.IsPathFullyQualified(caminho)||caminho.StartsWith(@"\\",StringComparison.Ordinal))
            throw new InvalidDataException("Caminho local absoluto obrigatório.");
        string p=Path.GetFullPath(caminho),raiz=Path.GetPathRoot(p)!;
        if(OperatingSystem.IsWindows()&&new DriveInfo(raiz).DriveType!=DriveType.Fixed)
            throw new InvalidDataException("Scripts exigem unidade local fixa.");
        for(string? parte=p;parte!=null;parte=Path.GetDirectoryName(parte))
            if((File.GetAttributes(parte)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("Links e pontos de montagem redirecionados não são aceitos.");
        if(!File.Exists(p))throw new InvalidDataException("Arquivo autorizado não encontrado.");
        return p;
    }

    internal static IReadOnlyDictionary<string,CanalDeScript> Interpretar(byte[] bytes)
    {
        if(bytes.Length==0||bytes.Length>LimiteSaida)throw new InvalidDataException("Saída do script inválida.");
        using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=5});
        var raiz=doc.RootElement;
        if(raiz.ValueKind!=JsonValueKind.Object||raiz.EnumerateObject().Count()!=1||
            !raiz.TryGetProperty("canais",out var obj)||obj.ValueKind!=JsonValueKind.Object)
            throw new InvalidDataException("Formato de saída inválido.");
        var resultado=new Dictionary<string,CanalDeScript>(StringComparer.Ordinal);
        foreach(var par in obj.EnumerateObject())
        {
            if(resultado.Count>=32||!ConsultaScript.Identificador(par.Name)||par.Value.ValueKind!=JsonValueKind.Object||
                par.Value.EnumerateObject().Count()!=2||
                !par.Value.TryGetProperty("valor",out var v)||v.ValueKind!=JsonValueKind.Number||
                !v.TryGetDouble(out double n)||!double.IsFinite(n)||
                !par.Value.TryGetProperty("unidade",out var u)||u.ValueKind!=JsonValueKind.String||
                u.GetString() is not string unidade||unidade.Length>24||unidade.Any(char.IsControl)||
                !resultado.TryAdd(par.Name,new(n,unidade)))
                throw new InvalidDataException("Canal de script inválido ou duplicado.");
        }
        if(resultado.Count==0)throw new InvalidDataException("Script não retornou canais.");
        return resultado;
    }

    private static async Task<byte[]> LerLimitadoAsync(Stream stream,int limite,CancellationToken ct)
    {
        using var dados=new MemoryStream();
        byte[] bloco=new byte[4096];
        while(true)
        {
            int lido=await stream.ReadAsync(bloco.AsMemory(),ct);
            if(lido==0)return dados.ToArray();
            if(dados.Length+lido>limite)throw new InvalidDataException("Saída excedeu o limite.");
            dados.Write(bloco,0,lido);
        }
    }

    private static async Task<FileStream> AbrirVerificadoAsync(string caminho,string sha,CancellationToken ct)
    {
        if(sha==null||!Regex.IsMatch(sha,@"\A[A-Fa-f0-9]{64}\z"))throw new InvalidDataException("Hash SHA-256 obrigatório.");
        var arquivo=new FileStream(caminho,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        try
        {
            if(arquivo.Length is <=0 or >134217728)throw new InvalidDataException("Arquivo autorizado excede o limite.");
            byte[] hash=await SHA256.HashDataAsync(arquivo,ct);
            if(!CryptographicOperations.FixedTimeEquals(hash,Convert.FromHexString(sha)))
                throw new InvalidDataException("O arquivo autorizado foi alterado.");
            return arquivo;
        }
        catch{await arquivo.DisposeAsync();throw;}
    }

    private static async Task<ScriptAutorizado> CarregarAsync(string id,CancellationToken ct)
    {
        string caminho=CaminhoLocal(Environment.GetEnvironmentVariable("NGS_SCRIPTS_MANIFESTO"));
        await using var f=new FileStream(caminho,FileMode.Open,FileAccess.Read,FileShare.Read,4096,true);
        byte[] bytes=await LerLimitadoAsync(f,LimiteManifesto,ct);
        var opcoes=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,MaxDepth=6,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
        if(bytes.AsSpan().StartsWith(new byte[]{0xef,0xbb,0xbf}))bytes=bytes[3..];
        var lista=JsonSerializer.Deserialize<ScriptAutorizado[]>(bytes,opcoes);
        if(lista==null||lista.Length is <1 or >128||lista.Any(x=>x==null||!ConsultaScript.Identificador(x.Id)||
            x.Modo is not ("direto" or "python" or "powershell")||x.Timeout is <2 or >25)||
            lista.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=lista.Length)
            throw new InvalidDataException("Manifesto local inválido.");
        return lista.SingleOrDefault(x=>x.Id==id)??throw new InvalidDataException("Script não autorizado nesta sonda.");
    }

    private static async Task<IReadOnlyDictionary<string,CanalDeScript>> ExecutarAsync(string id,CancellationToken ct)
    {
        var cfg=await CarregarAsync(id,ct);
        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(cfg.Timeout));
        var token=prazo.Token;
        await vagas.WaitAsync(token);
        try
        {
            string exe=CaminhoLocal(cfg.Executavel);
            string? script=cfg.Modo=="direto"?null:CaminhoLocal(cfg.Script);
            if(cfg.Modo=="direto"&&(cfg.Script!=null||cfg.Sha256Script!=null)||
                OperatingSystem.IsWindows()&&!Path.GetExtension(exe).Equals(".exe",StringComparison.OrdinalIgnoreCase)||
                cfg.Modo=="python"&&!string.Equals(Path.GetExtension(script),".py",StringComparison.OrdinalIgnoreCase)||
                cfg.Modo=="powershell"&&!string.Equals(Path.GetExtension(script),".ps1",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Modo de execução inadequado.");
            await using var arq=await AbrirVerificadoAsync(exe,cfg.Sha256,token);
            await using var arqScript=script==null?null:await AbrirVerificadoAsync(script,cfg.Sha256Script??"",token);
            var inicio=new ProcessStartInfo
            {
                FileName=exe,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(script??exe)!
            };
            if(cfg.Modo=="python")
            {
                inicio.ArgumentList.Add("-I");inicio.ArgumentList.Add("-B");inicio.ArgumentList.Add(script!);
            }
            else if(cfg.Modo=="powershell")
            {
                inicio.ArgumentList.Add("-NoLogo");inicio.ArgumentList.Add("-NoProfile");
                inicio.ArgumentList.Add("-NonInteractive");inicio.ArgumentList.Add("-File");inicio.ArgumentList.Add(script!);
            }
            inicio.Environment.Clear();
            foreach(string chave in new[]{"SystemRoot","WINDIR","TEMP","TMP","LANG","LC_ALL"})
                if(Environment.GetEnvironmentVariable(chave) is {Length:>0} valor)inicio.Environment[chave]=valor;
            token.ThrowIfCancellationRequested();
            using var p=new Process{StartInfo=inicio};
            if(!p.Start())throw new IOException("Falha ao iniciar sensor personalizado.");
            try
            {
                p.StandardInput.Close();
                var saida=LerLimitadoAsync(p.StandardOutput.BaseStream,LimiteSaida,token);
                var stderr=LerLimitadoAsync(p.StandardError.BaseStream,8192,token);
                var fim=p.WaitForExitAsync(token);
                var pendentes=new List<Task>{saida,stderr,fim};
                while(pendentes.Count>0)
                {
                    var pronta=await Task.WhenAny(pendentes).WaitAsync(token);
                    await pronta;
                    pendentes.Remove(pronta);
                }
                if(p.ExitCode!=0)throw new InvalidDataException("Script informou erro.");
                return Interpretar(await saida);
            }
            finally
            {
                prazo.Cancel();
                if(!p.HasExited)
                {
                    try{p.Kill(entireProcessTree:true);}
                    catch(InvalidOperationException){}
                    catch(System.ComponentModel.Win32Exception){}
                }
            }
        }
        finally{vagas.Release();}
    }
}
