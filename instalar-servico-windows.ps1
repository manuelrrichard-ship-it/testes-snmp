#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string] $Plano = (Join-Path $PSScriptRoot 'Infraestrutura\Sondas\local.json'),
    [string] $Publicacao = (Join-Path $PSScriptRoot 'Netgatewaysaver.Sonda\bin\Release\net10.0\publish'),
    [switch] $Remover
)
$ErrorActionPreference = 'Stop'
$nome = 'NetgatewaysaverSonda'
$destino = Join-Path $env:ProgramFiles $nome
$dados = Join-Path $destino 'Dados'
function Executar-NgsSistema([string] $Programa, [string[]] $Parametros) {
    & $Programa @Parametros
    if ($LASTEXITCODE -ne 0) { throw "Falha em $Programa ($LASTEXITCODE)." }
}
$existente = Get-Service -Name $nome -ErrorAction SilentlyContinue
if ($Remover) {
    if ($existente) {
        Stop-Service -Name $nome -ErrorAction Stop
        Executar-NgsSistema sc.exe @('delete',$nome)
    }
    Write-Output 'Arquivos e dados preservados.'
    return
}
$origem = (Resolve-Path -LiteralPath $Publicacao).ProviderPath
$arquivo = (Resolve-Path -LiteralPath $Plano).ProviderPath
$binario = 'Netgatewaysaver.Sonda.exe'
if (-not (Test-Path -LiteralPath (Join-Path $origem $binario))) { throw 'Publique a sonda em Release primeiro.' }
if ($existente) { throw 'Para substituir o servico, execute -Remover antes.' }
if (Test-Path -LiteralPath $destino) { throw 'Mova a instalacao anterior para uma pasta de backup antes de instalar.' }
Add-Type -AssemblyName System.Security
$cofre = @{}
$conexao = $env:NGS_SONDA_BANCO
if (-not $conexao) {
    $senha = Get-Content -LiteralPath (Join-Path $env:LOCALAPPDATA 'Netgatewaysaver\Security\ngs_app_5432.dpapi') | ConvertTo-SecureString
    $config = New-Object System.Data.Common.DbConnectionStringBuilder
    $config.set_ConnectionString('Host=127.0.0.1;Port=5432;Database=netgatewaysaver;Username=ngs_app;SSL Mode=Disable')
    $config.Add('Password',[System.Net.NetworkCredential]::new('', $senha).Password)
    $conexao = $config.get_ConnectionString()
    $senha.Dispose()
    $config.Clear()
}
$cofre.NGS_SONDA_BANCO = $conexao
$cofre.NGS_CRED_BANCO = $conexao
$planoObj = Get-Content -LiteralPath $arquivo -Raw -Encoding UTF8 | ConvertFrom-Json
if ($env:NGS_COFRE_NOMES -and ($planoObj.central -or $planoObj.pop -eq 'local' -or @($env:NGS_COFRE_NOMES.Split(',') | Where-Object { $_ -ceq 'NGS_CRED_BANCO' -or $_ -cnotmatch '^NGS_CRED_[A-Z0-9_]{1,80}$' }).Count)) { throw 'Lista de credenciais gerenciadas inválida.' }
$chaves = @('NGS_EMAIL_TRANSACAO','NGS_RTP_BIND','NGS_RTP_ORIGENS','NGS_RTCP_BIND','NGS_RTCP_ORIGENS','NGS_MODBUS_ALVOS','NGS_OPCUA_PYTHON','NGS_SCRIPTS_MANIFESTO','NGS_AWS_CLI','NGS_DESCOBERTA_REDES','NGS_ROTAS_ALERTAS','NGS_PUSH_CONFIG','NGS_COFRE_NOMES','NGS_PLANOS_REMOTOS','NGS_PLANO_ALVOS','NGS_NTFY_URL','NGS_NTFY_TOKEN','NGS_DIRETORIO_MONITORADO','NGS_SMTP_HOST','NGS_SMTP_PORT','NGS_SMTP_USER','NGS_SMTP_PASSWORD','NGS_SMTP_OAUTH','NGS_SMTP_FROM','NGS_SMTP_TO','NGS_SMTP_ESCALA_TO','NGS_WEBHOOK_URL','NGS_WEBHOOK_CHAVE','NGS_TELEGRAM_TOKEN','NGS_TELEGRAM_CHAT')
if ($planoObj.central) {
    $chaves += @('NGS_SAML_REQUISICAO_SENHA','NGS_SAML_CRIPTOGRAFIA_SENHA','NGS_RELATORIOS_SMTP_HOST','NGS_RELATORIOS_SMTP_PORT','NGS_RELATORIOS_SMTP_USER','NGS_RELATORIOS_SMTP_PASSWORD','NGS_RELATORIOS_SMTP_OAUTH','NGS_RELATORIOS_SMTP_FROM','NGS_RELATORIOS_SMTP_TO','NGS_API_CORPORATIVO_CONFIG','NGS_API_LDAP_SEGREDO','NGS_API_OIDC_CONFIG','NGS_API_OIDC_SEGREDO','NGS_API_BIND','NGS_API_SSO_BIND','NGS_API_SSO_HOST','NGS_API_GRUPO_ADMINISTRACAO','NGS_API_GRUPO_OPERACAO','NGS_API_GRUPO_LEITURA','NGS_API_SOURCES','NGS_API_CHAVES','NGS_API_PFX','NGS_API_SENHA','NGS_SMTP_HOST','NGS_SMTP_PORT','NGS_SMTP_USER','NGS_SMTP_PASSWORD','NGS_SMTP_OAUTH','NGS_SMTP_FROM','NGS_SMTP_TO',
        'NGS_SYSLOG_BIND','NGS_SYSLOG_SOURCES','NGS_FLOW_BIND','NGS_FLOW_SOURCES','NGS_TRAP_BIND','NGS_TRAP_SOURCES','NGS_TRAP_COMUNIDADE')
    if ($planoObj.credenciaisSnmp) {
        foreach ($item in $planoObj.credenciaisSnmp.psobject.Properties) {
            if ($item.Value -cmatch '^NGS_CRED_[A-Z0-9_]{1,64}$') {
                foreach ($sufixo in @('','_USUARIO','_AUTH','_PRIV')) { $chaves += ($item.Value+$sufixo) }
            }
        }
    }
}
foreach ($sensor in $planoObj.sensores) {
    if ($sensor.segredo -cmatch '^NGS_CRED_[A-Z0-9_]{1,64}$') {
        foreach ($sufixo in @('','_USUARIO','_AUTH','_PRIV')) { $chaves += ($sensor.segredo+$sufixo) }
    }
}
foreach ($chave in $chaves) {
    if ($env:NGS_COFRE_NOMES -and $chave -cin $env:NGS_COFRE_NOMES.Split(',')) { continue }
    $valor = [Environment]::GetEnvironmentVariable($chave)
    if ($valor) { $cofre[$chave]=$valor }
}
$bytes = [Text.Encoding]::UTF8.GetBytes(($cofre | ConvertTo-Json -Compress))
try { $cifra = [Security.Cryptography.ProtectedData]::Protect($bytes,$null,[Security.Cryptography.DataProtectionScope]::LocalMachine) }
finally { [Array]::Clear($bytes,0,$bytes.Length); $cofre.Clear() }
New-Item -ItemType Directory -Path $destino | Out-Null
Executar-NgsSistema icacls.exe @($destino,'/inheritance:r','/grant:r','*S-1-5-18:(OI)(CI)F','*S-1-5-32-544:(OI)(CI)F')
Get-ChildItem -LiteralPath $origem | Copy-Item -Destination $destino -Recurse
New-Item -ItemType Directory -Path $dados | Out-Null
Copy-Item -LiteralPath $arquivo -Destination (Join-Path $destino 'plano.json')
[IO.File]::WriteAllBytes((Join-Path $destino 'segredos.dpapi'),$cifra)
$exe = Join-Path $destino $binario
$res = Invoke-CimMethod -ClassName Win32_Service -MethodName Create -Arguments @{
    Name=$nome
    DisplayName='Netgatewaysaver - Sonda do POP'
    PathName=('"'+$exe+'" --servico-windows')
    ServiceType=[byte]16
    ErrorControl=[byte]1
    StartMode='Manual'
    StartName='NT AUTHORITY\LocalService'
}
if ($res.ReturnValue -ne 0) { throw "Erro ao registrar servico $($res.ReturnValue)." }
Executar-NgsSistema sc.exe @('sidtype',$nome,'unrestricted')
$sid = ([System.Security.Principal.NTAccount]::new("NT SERVICE\$nome")).Translate([System.Security.Principal.SecurityIdentifier]).Value
Executar-NgsSistema icacls.exe @($destino,'/grant:r',"*${sid}:(OI)(CI)RX")
Executar-NgsSistema icacls.exe @($dados,'/grant:r',"*${sid}:(OI)(CI)M")
Executar-NgsSistema sc.exe @('config',$nome,'start=','delayed-auto')
Executar-NgsSistema sc.exe @('failure',$nome,'reset=','86400','actions=','restart/15000/restart/60000/restart/300000')
if ($env:NGS_COFRE_NOMES) {
    if ($planoObj.central -or $planoObj.pop -eq 'local') { throw 'Cofre remoto exclusivo para POP.' }
    $pastaCofre = Join-Path $dados $planoObj.pop
    New-Item -ItemType Directory -Path $pastaCofre -Force | Out-Null
    Executar-NgsSistema $exe @('--cofre-inicializar',$pastaCofre)
}
Start-Service -Name $nome
Get-Service -Name $nome
