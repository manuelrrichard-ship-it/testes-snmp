using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Renci.SshNet;

namespace Netgatewaysaver.Sonda;

internal static class ColetorRemoto
{
    private sealed record Credenciais(string Usuario,string Senha,string? ChaveHost=null);
    private static Credenciais Ler(Medicao m)
    {
        var c=JsonSerializer.Deserialize<Credenciais>(m.Credencial(),PlanoDeColeta.Json)??throw new InvalidDataException();
        if(c.Usuario is not {Length:>0 and <=256} || c.Usuario.Any(char.IsControl) ||
            c.Senha is not {Length:>0 and <=1024} || c.Senha.Contains('\0'))
            throw new InvalidDataException("Credencial remota inválida.");
        return c;
    }

    internal static async Task<(double,string)> LinuxAsync(Medicao m,CancellationToken ct)
    {
        var c=Ler(m);
        if(c.ChaveHost is not {Length:>0 and <=60})throw new InvalidDataException("Informe SHA256 da chave SSH.");
        var esperado=Convert.FromBase64String(c.ChaveHost.Replace("SHA256:","",StringComparison.Ordinal).TrimEnd('=')+"=");
        if(esperado.Length!=32)throw new InvalidDataException();
        string consulta=m.Tipo switch {
            "ssh.linux.uptime"=>"awk '{print $1}' /proc/uptime",
            "ssh.linux.memoria"=>"awk '/^MemTotal:/{t=$2}/^MemAvailable:/{f=$2} END{if(t>0&&f>0&&f<=t)printf \"%.6f\\n\",100*(1-f/t);else exit 2}' /proc/meminfo",
            "ssh.linux.swap"=>"awk '/^SwapTotal:/{t=$2}/^SwapFree:/{f=$2} END{if(t>0&&f>=0&&f<=t)printf \"%.6f\\n\",100*(1-f/t);else exit 2}' /proc/meminfo",
            "ssh.linux.carga"=>"awk '{print $1}' /proc/loadavg",
            "ssh.linux.fila"=>"awk '/^procs_running /{print $2}' /proc/stat",
            "ssh.linux.processos"=>"ps -e -o pid= | wc -l",
            "ssh.linux.disco"=>"df -Pk -- '"+m.Campo+"' | awk 'NR==2{gsub(/%/,\"\",$5);print $5}'",
            "ssh.linux.inodes"=>"df -Pi -- '"+m.Campo+"' | awk 'NR==2{gsub(/%/,\"\",$5);print $5}'",
            "ssh.linux.servico"=>"command -v systemctl >/dev/null || exit 2; systemctl is-active --quiet -- '"+m.Campo+"' && printf '1\\n' || printf '0\\n'",
            "ssh.linux.cpu"=>"""
                a=$(head -n 1 /proc/stat); sleep 1; b=$(head -n 1 /proc/stat)
                printf '%s\n%s\n' "$a" "$b" | awk '{t=0;for(i=2;i<=9;i++) t+=$i; idle=$5+$6;if(NR==1){p=t;q=idle}else if(t>p&&idle>=q)printf "%.6f\n",100*(1-(idle-q)/(t-p));else exit 2}'
                """,
            _=>throw new InvalidDataException()
        };
        using var cliente=new SshClient(m.Alvo,m.Porta??22,c.Usuario,c.Senha);
        cliente.ConnectionInfo.Timeout=TimeSpan.FromSeconds(4);
        cliente.HostKeyReceived+=(_,e)=> e.CanTrust=CryptographicOperations.FixedTimeEquals(SHA256.HashData(e.HostKey),esperado);
        await cliente.ConnectAsync(ct);
        using var comando=cliente.CreateCommand("export LC_ALL=C; "+consulta);
        comando.CommandTimeout=TimeSpan.FromSeconds(5);
        await comando.ExecuteAsync(ct);
        if(comando.ExitStatus!=0||comando.Result.Length>128 ||
            !double.TryParse(comando.Result.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out double valor)||!double.IsFinite(valor))
            throw new IOException();
        return (valor,m.Tipo switch {
            "ssh.linux.memoria" or "ssh.linux.swap" or "ssh.linux.cpu" or "ssh.linux.disco" or "ssh.linux.inodes"=>"%",
            "ssh.linux.uptime"=>"s","ssh.linux.servico"=>"ativo","ssh.linux.carga"=>"carga",_=>"processos"
        });
    }

    internal static async Task<(double,string)> WindowsAsync(Medicao m,CancellationToken ct)
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        Credenciais? c=m.Segredo==""?null:Ler(m);
        string consulta=m.Tipo switch {
            "cim.cpu"=>"(Get-CimInstance -CimSession $s -ClassName Win32_Processor | Measure-Object LoadPercentage -Average).Average",
            "cim.memoria"=>"& { $o=Get-CimInstance -CimSession $s -ClassName Win32_OperatingSystem; if($o.TotalVisibleMemorySize -le 0){exit 2}; 100*(1-$o.FreePhysicalMemory/$o.TotalVisibleMemorySize) }",
            "cim.uptime"=>"& { $o=Get-CimInstance -CimSession $s -ClassName Win32_OperatingSystem; ((Get-Date).ToUniversalTime()-$o.LastBootUpTime.ToUniversalTime()).TotalSeconds }",
            "cim.processos"=>"@(Get-CimInstance -CimSession $s -ClassName Win32_Process).Count",
            "cim.disco"=>"& { $o=@(Get-CimInstance -CimSession $s -ClassName Win32_LogicalDisk | Where-Object DeviceID -eq $env:NGS_CAMPO); if($o.Count -ne 1 -or $o[0].Size -le 0 -or $o[0].DriveType -ne 3){exit 2};100*(1-$o[0].FreeSpace/$o[0].Size) }",
            "cim.servico"=>"& { $o=@(Get-CimInstance -CimSession $s -ClassName Win32_Service | Where-Object Name -eq $env:NGS_CAMPO); if($o.Count -ne 1){exit 2};[int]($o[0].State -eq 'Running') }",
            "cim.filacpu"=>"(Get-CimInstance -CimSession $s -ClassName Win32_PerfFormattedData_PerfOS_System).ProcessorQueueLength",
            "cim.filadisco"=>"(Get-CimInstance -CimSession $s -ClassName Win32_PerfFormattedData_PerfDisk_PhysicalDisk | Where-Object Name -eq '_Total').CurrentDiskQueueLength",
            "cim.disco.leitura"=>"(Get-CimInstance -CimSession $s -ClassName Win32_PerfFormattedData_PerfDisk_PhysicalDisk | Where-Object Name -eq '_Total').DiskReadBytesPersec",
            "cim.disco.escrita"=>"(Get-CimInstance -CimSession $s -ClassName Win32_PerfFormattedData_PerfDisk_PhysicalDisk | Where-Object Name -eq '_Total').DiskWriteBytesPersec",
            _=>throw new InvalidDataException()
        };
        string script="""
            $ErrorActionPreference='Stop'
            $op=New-CimSessionOption -UseSsl
            $par=@{ComputerName=$env:NGS_HOST;Port=[int]$env:NGS_PORTA;SessionOption=$op;Authentication='Negotiate';OperationTimeoutSec=4}
            if($env:NGS_USUARIO){
                $par.Credential=[System.Management.Automation.PSCredential]::new($env:NGS_USUARIO,(ConvertTo-SecureString -String $env:NGS_SENHA -AsPlainText -Force))
                Remove-Item Env:NGS_SENHA
            }
            $s=New-CimSession @par
            try {
            """+"\n$v="+consulta+"\n"+"""
            if($null -eq $v -or $v -is [array]){exit 2}
            ([double]$v).ToString([cultureinfo]::InvariantCulture)
            } finally { Remove-CimSession -CimSession $s }
            """;
        var inicio=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe"))
            {UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
        foreach(var k in inicio.Environment.Keys.Where(k=>k.StartsWith("NGS_",StringComparison.OrdinalIgnoreCase)).ToArray())inicio.Environment.Remove(k);
        inicio.Environment["NGS_HOST"]=m.Alvo;inicio.Environment["NGS_PORTA"]=(m.Porta??5986).ToString(CultureInfo.InvariantCulture);
        inicio.Environment["NGS_CAMPO"]=m.Campo;
        if(c!=null){inicio.Environment["NGS_USUARIO"]=c.Usuario;inicio.Environment["NGS_SENHA"]=c.Senha;}
        foreach(var arg in new[]{"-NoProfile","-NonInteractive","-EncodedCommand",Convert.ToBase64String(Encoding.Unicode.GetBytes(script))})
            inicio.ArgumentList.Add(arg);
        using var processo=Process.Start(inicio)??throw new IOException();
        try
        {
            var erro=processo.StandardError.BaseStream.CopyToAsync(Stream.Null,ct);
            var texto=await processo.StandardOutput.ReadToEndAsync(ct);
            await processo.WaitForExitAsync(ct);await erro;
            if(processo.ExitCode!=0||!double.TryParse(texto.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out var valor)||!double.IsFinite(valor))
                throw new IOException();
            return (valor,m.Tipo switch {
                "cim.cpu" or "cim.memoria" or "cim.disco"=>"%","cim.uptime"=>"s","cim.servico"=>"ativo",
                "cim.disco.leitura" or "cim.disco.escrita"=>"B/s",_=>"itens"
            });
        }
        finally
        {
            if(!processo.HasExited)processo.Kill(true);
        }
    }
}
