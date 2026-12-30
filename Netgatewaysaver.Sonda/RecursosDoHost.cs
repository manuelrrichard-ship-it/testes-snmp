using System.Globalization;
using System.Net.NetworkInformation;
using System.Diagnostics;

namespace Netgatewaysaver.Sonda;

internal static class RecursosDoHost
{
    internal static (double,string) Medir(Medicao m)
    {
        if (m.Tipo=="tcp.estabelecidas")
            return (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections().Count(x=>x.State==TcpState.Established),"conexões");
        if (m.Tipo=="processo.memoria" || m.Tipo=="processo.threads")
        {
            var lista=Process.GetProcessesByName(m.Alvo);
            try
            {
                if (lista.Length==0) throw new InvalidDataException();
                return m.Tipo=="processo.memoria"?(lista.Sum(p=>p.WorkingSet64)/1048576d,"MiB"):((double)lista.Sum(p=>p.Threads.Count),"threads");
            }
            finally { foreach (var p in lista) p.Dispose(); }
        }
        if (m.Tipo=="linux.arquivos" && OperatingSystem.IsLinux())
        {
            string[] n=File.ReadAllText("/proc/sys/fs/file-nr").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            return (double.Parse(n[0],CultureInfo.InvariantCulture)-double.Parse(n[1],CultureInfo.InvariantCulture),"arquivos");
        }
        if (m.Tipo=="linux.processos" && OperatingSystem.IsLinux())
            return (Directory.EnumerateDirectories("/proc").Count(d=>int.TryParse(Path.GetFileName(d),out _)),"processos");
        if (m.Tipo is "arquivo.json" or "arquivo.idade" or "arquivo.tamanho" or "pasta.quantidade" or "backup.idade")
        {
            string baseLocal=Environment.GetEnvironmentVariable("NGS_DIRETORIO_MONITORADO")??throw new InvalidDataException();
            if (!Path.IsPathFullyQualified(baseLocal) || baseLocal.StartsWith(@"\\",StringComparison.Ordinal)) throw new InvalidDataException();
            string caminho=Path.GetFullPath(baseLocal);
            foreach (string parte in m.Alvo.Split('/'))
            {
                if (parte is "" or "." or ".." || parte.IndexOfAny(Path.GetInvalidFileNameChars())>=0) throw new InvalidDataException();
                caminho=Path.Combine(caminho,parte);
                if (File.GetAttributes(caminho).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            }
            if (m.Tipo=="arquivo.json")
            {
                using var arquivo=new FileStream(caminho,FileMode.Open,FileAccess.Read,FileShare.Read);
                if (arquivo.Length is <2 or >65536) throw new InvalidDataException();
                using var doc=System.Text.Json.JsonDocument.Parse(arquivo,new(){AllowDuplicateProperties=false,MaxDepth=6});
                var raiz=doc.RootElement;
                var idade=DateTimeOffset.UtcNow-raiz.GetProperty("instante").GetDateTimeOffset();
                if (idade.TotalSeconds is < -30 or >300) throw new InvalidDataException();
                return (raiz.GetProperty("canais").GetProperty(m.Campo).GetDouble(),m.Unidade);
            }
            if (m.Tipo=="arquivo.tamanho") return (new FileInfo(caminho).Length,"bytes");
            DateTime data;
            if (m.Tipo=="arquivo.idade")
            {
                var info=new FileInfo(caminho);
                if (!info.Exists) throw new FileNotFoundException();
                data=info.LastWriteTimeUtc;
            }
            else
            {
                var lista=new DirectoryInfo(caminho).EnumerateFiles("*",new EnumerationOptions {
                    RecurseSubdirectories=false,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false
                }).Where(f=>f.Name.EndsWith(m.Campo,StringComparison.OrdinalIgnoreCase)).Take(10001).ToArray();
                if (lista.Length>10000) throw new InvalidDataException();
                if (m.Tipo=="pasta.quantidade") return (lista.Length,"arquivos");
                data=lista.Where(x=>x.Length>0).Max(x=>x.LastWriteTimeUtc);
            }
            if (data>DateTime.UtcNow.AddMinutes(1)) throw new InvalidDataException();
            return (Math.Max(0,(DateTime.UtcNow-data).TotalHours),"h");
        }
        throw new PlatformNotSupportedException();
    }
}
