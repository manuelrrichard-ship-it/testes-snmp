#Requires -Version 5.1
#Requires -RunAsAdministrator
[CmdletBinding(SupportsShouldProcess,ConfirmImpact='High')]
param([ValidatePattern('\A(?:[01][0-9]|2[0-3]):[0-5][0-9]\z')][string]$Hora='03:00')
$ErrorActionPreference='Stop'
$raiz=Join-Path $env:ProgramFiles 'NGS-Atualizador'
if(Test-Path -LiteralPath $raiz){throw 'Diretório já existe. Atualize/revise a instalação manualmente.'}
if(Get-ScheduledTask -TaskName 'Netgatewaysaver-Atualizador' -ErrorAction SilentlyContinue){throw 'Tarefa já cadastrada.'}
if(-not $PSCmdlet.ShouldProcess($raiz,'Criar controlador local e tarefa SYSTEM DESATIVADA')){return}
New-Item -ItemType Directory -Path $raiz | Out-Null
& icacls.exe $raiz '/inheritance:r' '/grant:r' '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
if($LASTEXITCODE -ne 0){throw 'Não foi possível proteger o diretório.'}
foreach($nome in @('executar-atualizacao-agendada.ps1','atualizar-sondas-remotas.ps1')){
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $nome) -Destination (Join-Path $raiz $nome)
}
New-Item -ItemType Directory -Path (Join-Path $raiz 'lote') | Out-Null
$cfg=[ordered]@{ativo=$false;computadores=@();porta=5986;esperaSinal=180;permitirTitular=$false;certificadoCliente='';fingerprintSha256=''}
[IO.File]::WriteAllText((Join-Path $raiz 'config.json'),($cfg|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
& icacls.exe $raiz '/setowner' '*S-1-5-32-544' '/T' | Out-Null
if($LASTEXITCODE -ne 0){throw 'Falha ao definir proprietários.'}
$exe=Join-Path $env:windir 'System32\WindowsPowerShell\v1.0\powershell.exe'
$acao=New-ScheduledTaskAction -Execute $exe -Argument ('-NoProfile -NonInteractive -File "'+(Join-Path $raiz 'executar-atualizacao-agendada.ps1')+'"') -WorkingDirectory $raiz
$gatilho=New-ScheduledTaskTrigger -Daily -At ([DateTime]::Today.Add([TimeSpan]::ParseExact($Hora,'hh\:mm',[Globalization.CultureInfo]::InvariantCulture)))
$principal=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$config=New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -DisallowHardTerminate -DontStopIfGoingOnBatteries -Disable -ExecutionTimeLimit ([TimeSpan]::Zero)
Register-ScheduledTask -TaskName 'Netgatewaysaver-Atualizador' -Action $acao -Trigger $gatilho -Principal $principal -Settings $config | Out-Null
Write-Output 'Tarefa desativada criada. Configure certificado, destinos, política de execução e teste antes de ativar.'
