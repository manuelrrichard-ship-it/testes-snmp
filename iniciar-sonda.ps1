[CmdletBinding(DefaultParameterSetName='Continuo')]
param(
    [string] $Plano = (Join-Path $PSScriptRoot 'Infraestrutura/Sondas/local.json'),
    [Parameter(Mandatory, ParameterSetName='Verificar')][switch] $Verificar,
    [Parameter(Mandatory, ParameterSetName='Local')][switch] $Local,
    [Parameter(Mandatory, ParameterSetName='UmaVez')][switch] $UmaVez,
    [Parameter(Mandatory, ParameterSetName='Painel')][switch] $Painel,
    [switch] $SemCompilar
)
$ErrorActionPreference = 'Stop'
$arquivo = (Resolve-Path -LiteralPath $Plano).ProviderPath
$projeto = Join-Path $PSScriptRoot 'Netgatewaysaver.Sonda/Netgatewaysaver.Sonda.csproj'
$dll = Join-Path $PSScriptRoot 'Netgatewaysaver.Sonda/bin/Release/net10.0/Netgatewaysaver.Sonda.dll'
$conexaoAnterior = $env:NGS_SONDA_BANCO
$credencialAnterior = $env:NGS_CRED_BANCO
$config = $null
$segredo = $null
try {
    if (-not $SemCompilar) {
        Remove-Item Env:NGS_SONDA_BANCO, Env:NGS_CRED_BANCO -ErrorAction SilentlyContinue
        dotnet restore $projeto --locked-mode
        if ($LASTEXITCODE -ne 0) { throw 'Falha ao restaurar a sonda.' }
        dotnet build $projeto --no-restore --configuration Release
        if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar a sonda.' }
        $env:NGS_SONDA_BANCO = $conexaoAnterior
        $env:NGS_CRED_BANCO = $credencialAnterior
    }
    if (-not (Test-Path -LiteralPath $dll)) { throw 'Compile a sonda sem -SemCompilar primeiro.' }
    $opcoes = @($dll, $arquivo)
    if ($Verificar) { $opcoes += '--verificar' }
    elseif ($Local) { $opcoes += '--local' }
    else {
        if (-not $conexaoAnterior) {
            if ($env:OS -ne 'Windows_NT') { throw 'Defina NGS_SONDA_BANCO.' }
            $cofre = Join-Path $env:LOCALAPPDATA 'Netgatewaysaver/Security/ngs_app_5432.dpapi'
            if (-not (Test-Path -LiteralPath $cofre)) { throw 'Prepare o banco com iniciar-postgresql.ps1 ou defina NGS_SONDA_BANCO.' }
            $segredo = Get-Content -LiteralPath $cofre | ConvertTo-SecureString
            $config = New-Object System.Data.Common.DbConnectionStringBuilder
            $config.set_ConnectionString('Host=127.0.0.1;Port=5432;Database=netgatewaysaver;Username=ngs_app;SSL Mode=Disable')
            $config.Add('Password', [System.Net.NetworkCredential]::new('', $segredo).Password)
            $env:NGS_SONDA_BANCO = $config.get_ConnectionString()
        }
        if (-not $credencialAnterior) { $env:NGS_CRED_BANCO = $env:NGS_SONDA_BANCO }
        if ($Painel) { $opcoes += '--painel' }
        if ($UmaVez) { $opcoes += '--uma-vez' }
    }
    dotnet @opcoes
    if ($LASTEXITCODE -eq 3) { throw 'Outra sonda ja assumiu este POP.' }
    if ($LASTEXITCODE -ne 0) { throw "A sonda retornou o codigo $LASTEXITCODE." }
} finally {
    $env:NGS_SONDA_BANCO = $conexaoAnterior
    $env:NGS_CRED_BANCO = $credencialAnterior
    if ($config) { $config.Clear() }
    if ($segredo) { $segredo.Dispose() }
}
