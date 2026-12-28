[CmdletBinding(SupportsShouldProcess)]
param([string] $Plano = (Join-Path $PSScriptRoot 'Infraestrutura/Sondas/local.json'))
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'O Agendador de Tarefas requer Windows.' }
$arquivo = (Resolve-Path -LiteralPath $Plano).ProviderPath
$scriptSonda = Join-Path $PSScriptRoot 'iniciar-sonda.ps1'
$conta = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$nome = 'Netgatewaysaver-Sonda-' + [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
if (-not $PSCmdlet.ShouldProcess($conta, "Criar tarefa $nome no logon")) { return }
& $scriptSonda -Plano $arquivo -Verificar
$opcoes = '-NoProfile -NonInteractive -File "' + $scriptSonda + '" -Plano "' + $arquivo + '" -SemCompilar'
$executavel = (Get-Process -Id $PID).Path
if ([IO.Path]::GetFileName($executavel) -notin @('pwsh.exe','powershell.exe')) { throw 'Use o console do PowerShell.' }
$acao = New-ScheduledTaskAction -Execute $executavel -Argument $opcoes -WorkingDirectory $PSScriptRoot
$inicio = New-ScheduledTaskTrigger -AtLogOn -User $conta
$usuario = New-ScheduledTaskPrincipal -UserId $conta -LogonType Interactive -RunLevel Limited
$config = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 5 -RestartInterval (New-TimeSpan -Minutes 1)
Register-ScheduledTask -TaskName $nome -Action $acao -Trigger $inicio -Settings $config -Principal $usuario
