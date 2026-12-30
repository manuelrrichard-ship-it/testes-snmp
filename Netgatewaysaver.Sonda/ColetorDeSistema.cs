using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;

namespace Netgatewaysaver.Sonda;

internal sealed class ColetorDeSistema
{
    private readonly ConcurrentDictionary<string,(long T,long Bytes)> contadores = new();
    public async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        switch (m.Tipo)
        {
            case "uptime": return (Environment.TickCount64/1000d,"s");
            case "processo":
                var processos = Process.GetProcessesByName(m.Alvo);
                foreach (var p in processos) p.Dispose();
                return (processos.Length,"processos");
            case "disco":
                var d = new DriveInfo(m.Alvo);
                if (!d.IsReady || d.DriveType != DriveType.Fixed || d.TotalSize <= 0 ||
                    !string.Equals(d.Name,m.Alvo,OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new InvalidDataException();
                return ((1-d.AvailableFreeSpace/(double)d.TotalSize)*100,"%");
            case "interface.tx": case "interface.rx":
                var nic = NetworkInterface.GetAllNetworkInterfaces().Single(n => n.Id == m.Alvo);
                if (nic.OperationalStatus != OperationalStatus.Up) throw new IOException();
                var estat = nic.GetIPStatistics();
                long valor = m.Tipo == "interface.rx" ? estat.BytesReceived : estat.BytesSent;
                long agora = Stopwatch.GetTimestamp();
                bool existe = contadores.TryGetValue(m.Id,out var antes);
                contadores[m.Id] = (agora,valor);
                if (!existe || valor < antes.Bytes) throw new InvalidDataException();
                return ((valor-antes.Bytes)*8d/Stopwatch.GetElapsedTime(antes.T,agora).TotalSeconds/1e6,"Mbps");
            case "linux.raid" when OperatingSystem.IsLinux():
                string raid=await File.ReadAllTextAsync("/proc/mdstat",ct);
                var status=System.Text.RegularExpressions.Regex.Match(raid,@"(?m)^"+m.Alvo+@"\s*:\s*active\b[^\n]*\n[^\n]*\[([U_]+)\]");
                if (!status.Success) throw new InvalidDataException();
                return (status.Groups[1].Value.Count(x=>x=='_'),"membros");
            case "linux.carga" when OperatingSystem.IsLinux():
                var carga=(await File.ReadAllTextAsync("/proc/loadavg",ct)).Split(' ',StringSplitOptions.RemoveEmptyEntries);
                return (double.Parse(carga[m.Campo switch {"5"=>1,"15"=>2,_=>0}],CultureInfo.InvariantCulture),"carga");
            case "linux.temperatura" when OperatingSystem.IsLinux():
                return (double.Parse(await File.ReadAllTextAsync("/sys/class/thermal/thermal_zone"+m.Campo+"/temp",ct),CultureInfo.InvariantCulture)/1000,"°C");
            case "linux.swap" when OperatingSystem.IsLinux():
                var swap=(await File.ReadAllLinesAsync("/proc/meminfo",ct)).Select(l=>l.Split(' ',StringSplitOptions.RemoveEmptyEntries))
                    .Where(v=>v[0] is "SwapTotal:" or "SwapFree:").ToDictionary(v=>v[0],v=>double.Parse(v[1],CultureInfo.InvariantCulture));
                if (swap["SwapTotal:"]==0) throw new InvalidDataException();
                return (100*(1-swap["SwapFree:"]/swap["SwapTotal:"]),"%");
            case "memoria" when OperatingSystem.IsLinux():
                var dados = (await File.ReadAllLinesAsync("/proc/meminfo",ct)).Select(l => l.Split(' ',StringSplitOptions.RemoveEmptyEntries))
                    .Where(v => v[0] is "MemTotal:" or "MemAvailable:").ToDictionary(v => v[0],v => double.Parse(v[1],CultureInfo.InvariantCulture));
                return (100*(1-dados["MemAvailable:"]/dados["MemTotal:"]),"%");
            case "cpu" when OperatingSystem.IsLinux():
                var a = await CpuAsync(ct);
                await Task.Delay(450,ct);
                var b = await CpuAsync(ct);
                if (b.Total <= a.Total || b.Ocioso < a.Ocioso) throw new InvalidDataException();
                return (100*(1-(b.Ocioso-a.Ocioso)/(double)(b.Total-a.Total)),"%");
            default: return await WindowsAsync(m,ct);
        }
    }
    private static async Task<(long Total,long Ocioso)> CpuAsync(CancellationToken ct)
    {
        using var entrada = File.OpenText("/proc/stat");
        var linha = await entrada.ReadLineAsync(ct) ?? throw new IOException();
        var n = linha.Split(' ',StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(x => long.Parse(x,CultureInfo.InvariantCulture)).ToArray();
        return (n.Sum(),n[3]+n[4]);
    }
    private static async Task<(double,string)> WindowsAsync(Medicao m,CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        static string Odbc(string sql,bool tempo) =>
            "& { $c=New-Object System.Data.Odbc.OdbcConnection; try { $c.ConnectionString=$env:NGS_ODBC; Remove-Item Env:NGS_ODBC; $t=[Diagnostics.Stopwatch]::StartNew(); $c.Open(); $cmd=$c.CreateCommand(); $cmd.CommandTimeout=4; $cmd.CommandText='"+sql.Replace("'","''")+"'; $r=$cmd.ExecuteScalar(); $t.Stop(); if($null -eq $r -or $r -is [DBNull]){exit 2}; "+
            (tempo?"if($r -ne 1){exit 2}; $t.Elapsed.TotalMilliseconds":"[double]$r")+" } finally { $c.Dispose() } }";
        string consulta = m.Tipo switch
        {
            "windows.eventos" => "& { $log=Get-WinEvent -ListLog $env:NGS_ALVO; if(!$log.IsEnabled){exit 2}; try { @(Get-WinEvent -FilterHashtable @{LogName=$env:NGS_ALVO;Level=1,2;StartTime=(Get-Date).AddHours(-1)} -ErrorAction Stop).Count } catch { if($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*'){0}else{throw} } }",
            "windows.paginacao" => "(Get-CimInstance Win32_PerfFormattedData_PerfOS_PagingFile | Where-Object Name -eq '_Total').PercentUsage",
            "windows.disco.fila" => "(Get-CimInstance Win32_PerfFormattedData_PerfDisk_PhysicalDisk | Where-Object Name -eq '_Total').CurrentDiskQueueLength",
            "hyperv.cpu" => "& { $maquinas=@(Get-VM | Where-Object Name -eq $env:NGS_ALVO); if($maquinas.Count -eq 1){$maquinas[0].CPUUsage} }",
            "hyperv.memoria" => "& { $maquinas=@(Get-VM | Where-Object Name -eq $env:NGS_ALVO); if($maquinas.Count -eq 1){$maquinas[0].MemoryAssigned/1MB} }",
            "storage.discos" => "& { $d=@(Get-PhysicalDisk); if(!$d.Count){exit 2}; @($d | Where-Object HealthStatus -ne Healthy).Count }",
            "storage.virtuais" => "& { $d=@(Get-VirtualDisk); if(!$d.Count){exit 2}; @($d | Where-Object HealthStatus -ne Healthy).Count }",
            "storage.pools" => "& { $d=@(Get-StoragePool | Where-Object IsPrimordial -eq $false); if(!$d.Count){exit 2}; @($d | Where-Object HealthStatus -ne Healthy).Count }",
            "storage.volumes" => "& { $d=@(Get-Volume); if(!$d.Count){exit 2}; @($d | Where-Object HealthStatus -ne Healthy).Count }",
            "hyperv.ligadas" => "@(Get-VM | Where-Object State -eq 'Running').Count",
            "hyperv.pausadas" => "@(Get-VM | Where-Object State -eq 'Paused').Count",
            "hyperv.replica" => "@(Get-VMReplication | Where-Object Health -ne 'Normal').Count",
            "hyperv.checkpoints" => "& { $v=@(Get-VM | Where-Object Name -eq $env:NGS_ALVO); if($v.Count -ne 1){exit 2}; @(Get-VMSnapshot -VM $v[0]).Count }",
            "windows.iops" => "(Get-CimInstance Win32_PerfFormattedData_PerfDisk_PhysicalDisk | Where-Object Name -eq '_Total').DiskTransfersPersec",
            "windows.leitura" => "(Get-CimInstance Win32_PerfFormattedData_PerfDisk_PhysicalDisk | Where-Object Name -eq '_Total').DiskReadBytesPersec",
            "windows.escrita" => "(Get-CimInstance Win32_PerfFormattedData_PerfDisk_PhysicalDisk | Where-Object Name -eq '_Total').DiskWriteBytesPersec",
            "windows.smb" => "@(Get-SmbSession).Count",
            "sqlserver.sessoes" => Odbc("SELECT count(*) FROM sys.dm_exec_sessions WHERE is_user_process=1 AND session_id<>@@SPID",false),
            "sqlserver.esperas" => Odbc("SELECT count(*) FROM sys.dm_exec_requests WHERE blocking_session_id>0",false),
            "mysql.sessoes" => Odbc("SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE ID<>CONNECTION_ID()",false),
            "mysql.ativas" => Odbc("SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE ID<>CONNECTION_ID() AND COMMAND <> 'Sleep'",false),
            "oracle.sessoes" => Odbc("SELECT count(*) FROM v$session WHERE type='USER'",false),
            "oracle.ativas" => Odbc("SELECT count(*) FROM v$session WHERE type='USER' AND status='ACTIVE'",false),
            "odbc.tempo" => Odbc("SELECT 1",true),
            "oracle.tempo" => Odbc("SELECT 1 FROM DUAL",true),
            "windows.fila" => "(Get-CimInstance Win32_PerfFormattedData_PerfOS_System).ProcessorQueueLength",
            "windows.processos" => "(Get-CimInstance Win32_PerfFormattedData_PerfOS_System).Processes",
            "cpu" => "(Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average",
            "memoria" => "& { $o=Get-CimInstance Win32_OperatingSystem; 100*(1-$o.FreePhysicalMemory/$o.TotalVisibleMemorySize) }",
            "servico.windows" => "& { $s=Get-CimInstance Win32_Service | Where-Object Name -eq $env:NGS_ALVO; if ($null -ne $s) { [int]($s.State -eq 'Running') } }",
            "hyperv" => @"& { $s=@(Get-CimInstance -Namespace root\virtualization\v2 -ClassName Msvm_ComputerSystem | Where-Object ElementName -eq $env:NGS_ALVO); if ($s.Count -eq 1) { [int]($s[0].EnabledState -eq 2) } }",
            _ => throw new InvalidDataException()
        };
        var inicio = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe"))
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError=true, CreateNoWindow = true };
        foreach (var chave in inicio.Environment.Keys.Where(k => k.StartsWith("NGS_",StringComparison.OrdinalIgnoreCase)).ToArray()) inicio.Environment.Remove(chave);
        if (m.Tipo.Split('.')[0] is "sqlserver" or "mysql" or "oracle" or "odbc")
            inicio.Environment["NGS_ODBC"]=m.Credencial();
        inicio.Environment["NGS_ALVO"] = m.Alvo;
        foreach (var arg in new[] { "-NoProfile","-NonInteractive","-Command",
            "$ErrorActionPreference='Stop'; $v="+consulta+"; if($null -eq $v){exit 2}; $v.ToString([cultureinfo]::InvariantCulture)" })
            inicio.ArgumentList.Add(arg);
        using var p = Process.Start(inicio) ?? throw new IOException();
        try
        {
            var erros=p.StandardError.BaseStream.CopyToAsync(Stream.Null,ct);
            var texto = await p.StandardOutput.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            await erros;
            if (p.ExitCode != 0) throw new IOException();
            return (double.Parse(texto,CultureInfo.InvariantCulture),m.Tipo switch {
                "storage.discos" => "itens",
                "storage.virtuais" => "itens",
                "storage.pools" => "itens",
                "storage.volumes" => "itens",
                "hyperv.ligadas" => "VMs",
                "hyperv.pausadas" => "VMs",
                "hyperv.replica" => "VMs",
                "hyperv.checkpoints" => "itens",
                "windows.iops" => "IOPS",
                "windows.leitura" => "B/s",
                "windows.escrita" => "B/s",
                "windows.smb" => "sessões",
                "sqlserver.sessoes" => "itens",
                "sqlserver.esperas" => "itens",
                "mysql.sessoes" => "itens",
                "mysql.ativas" => "itens",
                "oracle.sessoes" => "itens",
                "oracle.ativas" => "itens",
                "odbc.tempo" => "ms",
                "oracle.tempo" => "ms",
                _=>m.Tipo is "memoria" or "cpu" or "windows.paginacao" or "hyperv.cpu" ? "%" : m.Tipo=="hyperv.memoria" ? "MiB" : m.Tipo.StartsWith("windows.",StringComparison.Ordinal) ? "itens" : "ativo" });
        }
        finally { if (!p.HasExited) p.Kill(true); }
    }
}
