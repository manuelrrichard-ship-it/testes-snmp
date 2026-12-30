#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess,ConfirmImpact='High')]
param(
    [Parameter(Mandatory)][string] $Computador,
    [Parameter(Mandatory)][string] $Plano,
    [Parameter(Mandatory)][string] $No,
    [string] $Publicacao = (Join-Path $PSScriptRoot 'Netgatewaysaver.Sonda\bin\Release\net10.0\win-x64\publish'),
    [ValidateRange(1024,65535)][int] $Porta = 5986,
    [ValidatePattern('\A[a-fA-F0-9]{40}\z')][string] $CertificadoCliente,
    [string[]] $AlvosPermitidos = @(),
    [string[]] $NomesCredenciais = @(),
    [string[]] $NomesCofre = @(),
    [Security.SecureString] $Conexao
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Execute no Windows com PowerShell Remoting HTTPS autorizado.' }
if ($Computador -notmatch '\A[a-zA-Z0-9-]+(\.[a-zA-Z0-9-]+)+\z' -or [Uri]::CheckHostName($Computador) -ne 'Dns') {
    throw 'Informe o FQDN correspondente ao certificado TLS, não um IP.'
}
if ($No -cnotmatch '\A[a-zA-Z0-9._-]{1,64}\z') { throw 'Identificador de nó inválido.' }
$arquivo = (Resolve-Path -LiteralPath $Plano).ProviderPath
$origem = (Resolve-Path -LiteralPath $Publicacao).ProviderPath
if ((Get-Item -LiteralPath $arquivo).Length -gt 1048576) { throw 'Plano acima de 1 MiB.' }
$p = Get-Content -LiteralPath $arquivo -Raw -Encoding UTF8 | ConvertFrom-Json
if ($p.central -or $p.pop -ceq 'local' -or $p.pop -cnotmatch '\A[a-z0-9_]{1,40}\z' -or -not $p.sensores) {
    throw 'Somente plano de POP remoto, com sensores, pode ser provisionado.'
}
if (-not (Test-Path -LiteralPath (Join-Path $origem 'Netgatewaysaver.Sonda.exe') -PathType Leaf)) {
    throw 'Informe a publicação Windows da sonda já compilada, obtida de uma origem confiável.'
}
if ($AlvosPermitidos.Count -gt 256 -or @($AlvosPermitidos | Where-Object {
    [Uri]::CheckHostName($_) -eq 'Unknown' -or $_ -match '\s|,'
}).Count) { throw 'Lista de destinos inválida.' }
$opcoes = @('NGS_MODBUS_ALVOS','NGS_OPCUA_PYTHON','NGS_RTP_BIND','NGS_RTP_ORIGENS','NGS_RTCP_BIND','NGS_RTCP_ORIGENS','NGS_EMAIL_TRANSACAO','NGS_AWS_CLI','NGS_DIRETORIO_MONITORADO',
    'NGS_NTFY_URL','NGS_NTFY_TOKEN','NGS_SMTP_HOST','NGS_SMTP_PORT','NGS_SMTP_USER','NGS_SMTP_PASSWORD','NGS_SMTP_OAUTH','NGS_SMTP_FROM','NGS_SMTP_TO',
    'NGS_SMTP_ESCALA_TO','NGS_WEBHOOK_URL','NGS_WEBHOOK_CHAVE','NGS_TELEGRAM_TOKEN','NGS_TELEGRAM_CHAT')
if ($NomesCredenciais.Count -gt 256 -or @($NomesCredenciais | Where-Object {
    $_ -ceq 'NGS_CRED_BANCO' -or ($_ -cnotmatch '\ANGS_CRED_[A-Z0-9_]{1,80}\z' -and $_ -cnotin $opcoes)
}).Count) { throw 'Use somente nomes de variáveis autorizadas para a sonda.' }
$NomesCredenciais = @($NomesCredenciais | Sort-Object -Unique)
$NomesCofre = @($NomesCofre | Sort-Object -Unique)
if ($NomesCofre.Count -gt 256 -or @($NomesCofre | Where-Object { $_ -ceq "NGS_CRED_BANCO" -or $_ -cnotmatch "\ANGS_CRED_[A-Z0-9_]{1,80}\z" -or $_ -cin $NomesCredenciais }).Count) { throw "Nomes de cofre inválidos ou duplicados nas credenciais locais." }
foreach ($m in $p.sensores) {
    if ($m.segredo -and $m.segredo -cne 'NGS_CRED_BANCO') {
        $prefixo = [string]$m.segredo
        if ($prefixo -cnotmatch '\ANGS_CRED_[A-Z0-9_]{1,64}\z' -or -not @(($NomesCredenciais + $NomesCofre) | Where-Object {
            $_ -ceq $prefixo -or $_.StartsWith($prefixo+'_',[StringComparison]::Ordinal)
        }).Count) { throw "Informe os nomes das credenciais exigidas pelo sensor $($m.id)." }
    }
}
$itens = @(Get-ChildItem -LiteralPath $origem -Force -Recurse)
if (((Get-Item -LiteralPath $origem).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    @($itens | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) {
    throw 'A publicação não deve conter links simbólicos/junções.'
}
$arquivos = @($itens | Where-Object { -not $_.PSIsContainer })
if (@($arquivos | Where-Object {
    $_.Extension -in @('.dpapi','.pfx','.p12','.key','.pem','.env') -or $_.Name -in @('plano.json','segredos.json','appsettings.Production.json')
}).Count) { throw 'A publicação contém arquivos que podem ser configurações/credenciais locais. Use uma pasta limpa.' }
if ($arquivos.Count -gt 10000 -or ($arquivos | Measure-Object Length -Sum).Sum -gt 1073741824) {
    throw 'Publicação acima do limite de 10 mil arquivos ou 1 GiB.'
}
if (-not $PSCmdlet.ShouldProcess("$Computador / $($p.pop) / $No",'Instalar novo serviço de sonda com WinRM HTTPS')) { return }
$segredos = @{}
$sessao = $null
$estagio = $null
$local = $null
try {
    if (-not $Conexao) { $Conexao = Read-Host 'Connection string completa do usuário ngs_pop (SSL Mode=VerifyFull)' -AsSecureString }
    $segredos['NGS_SONDA_BANCO'] = $Conexao
    foreach ($nome in $NomesCredenciais) { $segredos[$nome] = Read-Host "Valor de $nome" -AsSecureString }
    $local = Join-Path ([IO.Path]::GetTempPath()) ('ngs-'+[guid]::NewGuid().ToString('N')+'.json')
    $p | Add-Member -NotePropertyName no -NotePropertyValue $No -Force
    [IO.File]::WriteAllText($local,($p | ConvertTo-Json -Depth 100 -Compress),[Text.UTF8Encoding]::new($false))
    if ((Get-Item -LiteralPath $local).Length -gt 1048576) { throw 'Plano final acima de 1 MiB.' }
    $instalador = Join-Path $PSScriptRoot 'instalar-servico-windows.ps1'
    $raiz = $origem.TrimEnd([char[]]'\/') + [IO.Path]::DirectorySeparatorChar
    $hashes = @{}
    foreach ($f in $arquivos) {
        $relativo = $f.FullName.Substring($raiz.Length)
        $hashes[('publicacao\'+$relativo)] = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
    }
    $hashes['plano.json'] = (Get-FileHash -LiteralPath $local -Algorithm SHA256).Hash
    $hashes['instalar-servico-windows.ps1'] = (Get-FileHash -LiteralPath $instalador -Algorithm SHA256).Hash
    $opcoesSessao=@{ComputerName=$Computador;Port=$Porta;UseSSL=$true;SessionOption=(New-PSSessionOption -OpenTimeout 15000 -OperationTimeout 240000)}
    if ($CertificadoCliente) { $opcoesSessao.CertificateThumbprint=$CertificadoCliente }
    else { $opcoesSessao.Authentication='Kerberos' }
    $sessao=New-PSSession @opcoesSessao
    $estagio = Invoke-Command -Session $sessao -ScriptBlock {
        $ErrorActionPreference = 'Stop'
        $identidade = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
        if (-not $identidade.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Sessão remota sem autorização administrativa.' }
        if ((Get-Service -Name NetgatewaysaverSonda -ErrorAction SilentlyContinue) -or
            (Test-Path -LiteralPath (Join-Path $env:ProgramFiles 'NetgatewaysaverSonda'))) {
            throw 'Já há serviço ou instalação. Não será substituído.'
        }
        $pasta = Join-Path $env:ProgramFiles ('NGS-Provisionamento-'+[guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $pasta | Out-Null
        try {
            & icacls.exe $pasta '/inheritance:r' '/grant:r' '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'Falha ao proteger a pasta temporária.' }
            New-Item -ItemType Directory -Path (Join-Path $pasta 'publicacao') | Out-Null
            $pasta
        } catch { Remove-Item -LiteralPath $pasta -Recurse -Force; throw }
    }
    Copy-Item -LiteralPath $local -Destination (Join-Path $estagio 'plano.json') -ToSession $sessao
    Copy-Item -LiteralPath $instalador -Destination (Join-Path $estagio 'instalar-servico-windows.ps1') -ToSession $sessao
    Get-ChildItem -LiteralPath $origem -Force | Copy-Item -Destination (Join-Path $estagio 'publicacao') -ToSession $sessao -Recurse -Force
    Invoke-Command -Session $sessao -ArgumentList $estagio,$hashes,$segredos,($AlvosPermitidos -join ','),($NomesCofre -join ',') -ScriptBlock {
        param($pasta,$esperado,$valores,$alvos,$nomesCofre)
        $ErrorActionPreference = 'Stop'
        if (@(Get-ChildItem -LiteralPath $pasta -File -Recurse -Force).Count -ne $esperado.Count) { throw 'Transferência incompleta.' }
        foreach ($par in $esperado.GetEnumerator()) {
            $destino = Join-Path $pasta $par.Key
            if ((Get-FileHash -LiteralPath $destino -Algorithm SHA256).Hash -cne $par.Value) { throw 'Verificação SHA256 falhou.' }
        }
        Get-ChildItem Env: | Where-Object Name -like 'NGS_*' | ForEach-Object {
            [Environment]::SetEnvironmentVariable($_.Name,$null,'Process')
        }
        try {
            foreach ($par in $valores.GetEnumerator()) {
                if ($par.Value -isnot [Security.SecureString]) { throw 'Credencial não protegida na sessão.' }
                $decifrado = [Net.NetworkCredential]::new('', $par.Value).Password
                if ([string]::IsNullOrEmpty($decifrado)) { throw 'Valor obrigatório ausente.' }
                [Environment]::SetEnvironmentVariable($par.Key,$decifrado,'Process')
                $decifrado = $null
            }
            $env:NGS_PLANOS_REMOTOS='1'
            $env:NGS_PLANO_ALVOS=$alvos
            $env:NGS_COFRE_NOMES=$nomesCofre
            $planoRemoto = Join-Path $pasta 'plano.json'
            $binario = Join-Path $pasta 'publicacao\Netgatewaysaver.Sonda.exe'
            & $binario $planoRemoto '--verificar-provisionamento'
            if ($LASTEXITCODE -ne 0) { throw 'Plano, conta PostgreSQL ou TLS não aprovados.' }
            & (Join-Path $pasta 'instalar-servico-windows.ps1') -Plano $planoRemoto -Publicacao (Join-Path $pasta 'publicacao') | Out-Null
            $servico = Get-Service -Name NetgatewaysaverSonda
            $servico.WaitForStatus([ServiceProcess.ServiceControllerStatus]::Running,[TimeSpan]::FromSeconds(30))
            $publica = $null
            $impressao = $null
            if ($nomesCofre) {
                $pl = Get-Content -LiteralPath $planoRemoto -Raw | ConvertFrom-Json
                $pub = Join-Path $env:ProgramFiles ('NetgatewaysaverSonda\Dados\'+$pl.pop+'\cofre-publica.pem')
                $publica = Get-Content -LiteralPath $pub -Raw
                $der = [Convert]::FromBase64String(($publica -replace '-----BEGIN PUBLIC KEY-----|-----END PUBLIC KEY-----|\s',''))
                $sha = [Security.Cryptography.SHA256]::Create()
                try { $impressao = [BitConverter]::ToString($sha.ComputeHash($der)).Replace('-','') } finally { $sha.Dispose() }
            }
            [pscustomobject]@{Computador=$env:COMPUTERNAME;Servico=$servico.Name;Estado=(Get-Service -Name $servico.Name).Status.ToString();ChavePublica=$publica;SHA256SPKI=$impressao}
        } finally {
            $decifrado = $null
            Get-ChildItem Env: | Where-Object Name -like 'NGS_*' | ForEach-Object {
                [Environment]::SetEnvironmentVariable($_.Name,$null,'Process')
            }
            foreach($valor in $valores.Values){ if($valor -is [Security.SecureString]){$valor.Dispose()} }
            $valores.Clear()
        }
    }
} finally {
    if ($sessao) {
        if ($estagio) { Invoke-Command -Session $sessao -ArgumentList $estagio -ScriptBlock {
            param($pasta)
            if ($pasta -like (Join-Path $env:ProgramFiles 'NGS-Provisionamento-*')) { Remove-Item -LiteralPath $pasta -Recurse -Force }
        } -ErrorAction SilentlyContinue }
        Remove-PSSession $sessao
    }
    if ($local) { Remove-Item -LiteralPath $local -Force -ErrorAction SilentlyContinue }
    foreach($par in $segredos.GetEnumerator()) { if($par.Key -ne 'NGS_SONDA_BANCO'){$par.Value.Dispose()} }
    $segredos.Clear()
}
