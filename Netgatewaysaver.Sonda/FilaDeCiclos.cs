using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Sonda;

internal sealed class FilaDeCiclos : IDisposable
{
    private readonly string raiz;
    private readonly FileStream trava;
    private readonly PlanoDeColeta plano;
    private readonly SortedDictionary<long,long> tamanhos = [];
    private long bytes;
    public FilaDeCiclos(string pasta,PlanoDeColeta plano)
    {
        this.plano = plano;
        raiz = Path.Combine(pasta,"pendentes",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plano.No))));
        Directory.CreateDirectory(raiz);
        trava = new(Path.Combine(raiz,"fila.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        foreach (var f in new DirectoryInfo(raiz).EnumerateFiles("*.json"))
            if (long.TryParse(Path.GetFileNameWithoutExtension(f.Name),out long t) && t>0 && t<=DateTime.MaxValue.Ticks)
                bytes += tamanhos[t] = f.Length;
    }

    public int Quantidade=>tamanhos.Count;
    public bool TemPendencias=>tamanhos.Count>0;
    public bool EraLider => File.Exists(Path.Combine(raiz,"titular"));
    public void Lideranca(bool ativa)
    {
        if (ativa) File.WriteAllText(Path.Combine(raiz,"titular"),plano.Pop);
        else File.Delete(Path.Combine(raiz,"titular"));
    }
    private string Caminho(long t) => Path.Combine(raiz,t+".json");
    public void Guardar(CicloDePop ciclo)
    {
        long t = ciclo.Instante.UtcTicks;
        string destino = Caminho(t);
        using (var arq = new FileStream(destino+".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(arq,ciclo,PlanoDeColeta.Json);
            arq.Flush(true);
        }
        File.Move(destino+".tmp",destino);
        bytes += tamanhos[t] = new FileInfo(destino).Length;
        while (tamanhos.Count>0 && (bytes>128L*1024*1024 || tamanhos.First().Key<ciclo.Instante.AddDays(-7).UtcTicks))
        {
            Console.Error.WriteLine("Retenção da fila atingida · removendo ciclo mais antigo");
            Confirmar(tamanhos.First().Key);
        }
    }
    public IEnumerable<CicloDePop> Pendentes()
    {
        foreach (long t in tamanhos.Keys.Take(120).ToArray())
        {
            CicloDePop? ciclo;
            try
            {
                ciclo = tamanhos[t]>1048576 ? null : JsonSerializer.Deserialize<CicloDePop>(File.ReadAllBytes(Caminho(t)),PlanoDeColeta.Json);
            }
            catch (JsonException) { ciclo=null; }
            if (ciclo == null || ciclo.Pop!=plano.Pop || ciclo.No!=plano.No || ciclo.Instante.UtcTicks!=t ||
                ciclo.Leituras is not {Length: >=1 and <=256} || ciclo.Intervalo is <15 or >3600 ||
                ciclo.Instante<DateTimeOffset.UtcNow.AddDays(-7) || ciclo.Instante>DateTimeOffset.UtcNow.AddSeconds(10))
            {
                File.Move(Caminho(t),Caminho(t)+".rejeitado",true);
                Confirmar(t);
                Console.Error.WriteLine("Ciclo inválido isolado na pasta de pendências.");
                continue;
            }
            yield return ciclo;
        }
    }
    public void Confirmar(long t)
    {
        File.Delete(Caminho(t));
        if (tamanhos.Remove(t,out var n)) bytes-=n;
    }
    public void Dispose() => trava.Dispose();
}
