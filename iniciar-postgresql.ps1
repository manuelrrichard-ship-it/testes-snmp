[CmdletBinding()]
param(
    [switch] $Importar,
    [switch] $Avalonia,
    [switch] $SomentePreparar,
    [switch] $ComSonda,
    [switch] $CentralExterna,
    [string] $PlanoSonda = (Join-Path $PSScriptRoot 'Infraestrutura/Sondas/local.json'),
    [System.Net.IPAddress] $IpLocalFluxos,
    [ValidateRange(1024,65535)]
    [int] $PortaFluxos = 2055,
    [System.Net.IPAddress[]] $Exportadores
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Este iniciador utiliza o cofre do Windows.' }
if ($PSBoundParameters.ContainsKey('PlanoSonda')) { $ComSonda = $true }
if ($ComSonda -and $SomentePreparar) { throw 'Escolha entre -ComSonda e -SomentePreparar.' }
if ($ComSonda) { $PlanoSonda = (Resolve-Path -LiteralPath $PlanoSonda).ProviderPath }
$escutaAnterior = $env:NGS_FLOW_BIND
$fontesAnteriores = $env:NGS_FLOW_SOURCES
$ativarFluxos = $PSBoundParameters.ContainsKey('IpLocalFluxos') -or $PSBoundParameters.ContainsKey('PortaFluxos') -or $PSBoundParameters.ContainsKey('Exportadores')
if ($ativarFluxos) {
    if ($SomentePreparar) { throw 'Os parametros de fluxos exigem a abertura do aplicativo.' }
    if (-not $IpLocalFluxos -or $Exportadores.Count -lt 1 -or $Exportadores.Count -gt 256) {
        throw 'Informe -IpLocalFluxos e -Exportadores com 1 a 256 IPs.'
    }
    foreach ($ip in (@($IpLocalFluxos) + @($Exportadores))) {
        if (-not $ip -or $ip.Equals([System.Net.IPAddress]::Any) -or $ip.Equals([System.Net.IPAddress]::IPv6Any) -or
            $ip.IsIPv4MappedToIPv6 -or $ip.AddressFamily -ne $IpLocalFluxos.AddressFamily) {
            throw 'Use IPs especificos da mesma familia, IPv4 ou IPv6.'
        }
    }
}
$anterior = $env:NGS_POSTGRES_CONNECTION_STRING
$centralAnterior = $env:NGS_CENTRAL_EXTERNA
$modoAnterior = $env:NGS_CADASTRO
$adminAnterior = $env:NGS_POSTGRES_ADMIN_PASSWORD
$pasta = Join-Path $PSScriptRoot 'Infraestrutura\PostgreSQL'
$cofre = Join-Path $env:LOCALAPPDATA 'Netgatewaysaver\Security'
$arquivoSenha = Join-Path $cofre 'ngs_app_5432.dpapi'

function Executar-NgsSqlLocal([string] $Texto) {
    $saida = $Texto | docker exec -i ngs-postgres psql -X -qAt -v ON_ERROR_STOP=1 -U postgres -d netgatewaysaver
    if ($LASTEXITCODE -ne 0) { throw 'Falha no PostgreSQL. Confira o banco netgatewaysaver e o acesso local do administrador.' }
    return $saida
}

function Instalar-NgsEsquema([string] $Nome) {
    Write-Host "Aplicando $Nome"
    $sql = Get-Content -LiteralPath (Join-Path $pasta $Nome) -Raw -Encoding UTF8
    Executar-NgsSqlLocal $sql
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $env:NGS_POSTGRES_CONNECTION_STRING = $null
    $env:NGS_POSTGRES_ADMIN_PASSWORD = $null
    $destino = docker context inspect --format '{{.Endpoints.docker.Host}}'
    if ($LASTEXITCODE -ne 0 -or $destino -notlike 'npipe://*' -or ($env:DOCKER_HOST -and $env:DOCKER_HOST -notlike 'npipe://*')) {
        throw 'Use um contexto local do Docker Desktop para Windows.'
    }
    $nomes = @(docker ps -a --format '{{.Names}}')
    if ($LASTEXITCODE -ne 0) { throw 'Abra o Docker Desktop e aguarde o mecanismo iniciar.' }
    if (-not $SomentePreparar) {
        $projeto = if ($Avalonia) { 'Netgatewaysaver.Desktop\Netgatewaysaver.Desktop.csproj' } else { 'Netgatewaysaver.csproj' }
        dotnet restore $projeto --locked-mode -m:1
        if ($LASTEXITCODE -ne 0) { throw 'Falha ao restaurar as dependencias.' }
        dotnet build $projeto --no-restore -m:1 -c Release -clp:ErrorsOnly
        if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o aplicativo.' }
        if ($ComSonda) {
            & (Join-Path $PSScriptRoot 'iniciar-sonda.ps1') -Plano $PlanoSonda -Verificar
            $planoLocal = Get-Content -LiteralPath $PlanoSonda -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($planoLocal.pop -cne 'local') { throw 'Use um plano com POP local. Para outro POP, use iniciar-sonda.ps1 e a conta correspondente.' }
        }
    }
    if ($nomes -contains 'ngs-postgres') {
        $imagem = docker inspect --format '{{.Config.Image}}' ngs-postgres
        if ($LASTEXITCODE -ne 0 -or $imagem -notmatch '^postgres:17([.-].*)?$') { throw 'Ja existe um ngs-postgres com outra imagem. Confira o conteiner.' }
        docker start ngs-postgres | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Nao foi possivel iniciar o conteiner existente.' }
    } else {
        $volumes = @(docker volume ls --format '{{.Name}}')
        if ($LASTEXITCODE -ne 0) { throw 'Falha ao conferir os volumes do Docker.' }
        if ($volumes -contains 'ngs_pgdata' -or $volumes -contains 'postgresql_ngs_pgdata') {
            throw 'Encontrei um volume anterior sem o conteiner ngs-postgres. Confira o backup e o vinculo do volume antes de iniciar.'
        }
        $admin = Read-Host 'Defina e guarde uma senha de administrador para o novo PostgreSQL' -AsSecureString
        if ($admin.Length -lt 14) { throw 'Escolha uma senha com pelo menos 14 caracteres.' }
        $env:NGS_POSTGRES_ADMIN_PASSWORD = [System.Net.NetworkCredential]::new('', $admin).Password
        try {
            docker compose -f (Join-Path $pasta 'docker-compose.yml') up -d postgres
            if ($LASTEXITCODE -ne 0) { throw 'Falha no Docker Compose. Confira a porta 5432.' }
        } finally { $env:NGS_POSTGRES_ADMIN_PASSWORD = $null; $admin.Dispose() }
    }
    $portas = @(docker port ngs-postgres 5432/tcp)
    if ($LASTEXITCODE -ne 0 -or $portas.Count -ne 1 -or $portas[0] -ne '127.0.0.1:5432') {
        throw 'O iniciador exige uma unica publicacao em 127.0.0.1:5432.'
    }
    $pronto = $false
    for ($i = 0; $i -lt 60; $i++) {
        docker exec ngs-postgres pg_isready -q -h 127.0.0.1 -U postgres -d netgatewaysaver
        if ($LASTEXITCODE -eq 0) { $pronto = $true; break }
        Start-Sleep -Seconds 1
    }
    if (-not $pronto) { throw 'O PostgreSQL nao ficou pronto em 60 segundos.' }
    Instalar-NgsEsquema '003_incidentes_aplicacao.sql'
    Instalar-NgsEsquema '004_historico_sensores.sql'
    Instalar-NgsEsquema '005_cadastro_noc.sql'
    $estado = Executar-NgsSqlLocal "SELECT coalesce((SELECT CASE WHEN rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls OR NOT rolcanlogin THEN 'invalido' ELSE 'existente' END FROM pg_roles WHERE rolname = 'ngs_app'), 'novo');"
    if ($estado -eq 'novo') {
        $bytes = New-Object byte[] 32
        $gerador = [System.Security.Cryptography.RandomNumberGenerator]::Create()
        try { $gerador.GetBytes($bytes) } finally { $gerador.Dispose() }
        $chave = [BitConverter]::ToString($bytes).Replace('-', '')
        $segredo = ConvertTo-SecureString -String $chave -AsPlainText -Force
        [System.IO.Directory]::CreateDirectory($cofre) | Out-Null
        if (Test-Path -LiteralPath $arquivoSenha) {
            Copy-Item -LiteralPath $arquivoSenha -Destination ($arquivoSenha + '.' + [guid]::NewGuid().ToString('N') + '.bak')
        }
        ConvertFrom-SecureString -SecureString $segredo | Set-Content -LiteralPath $arquivoSenha -Encoding ASCII
        Executar-NgsSqlLocal "CREATE ROLE ngs_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '$chave';"
        $chave = $null
        [Array]::Clear($bytes, 0, $bytes.Length)
    } elseif ($estado -eq 'existente') {
        if (Test-Path -LiteralPath $arquivoSenha) {
            $segredo = Get-Content -LiteralPath $arquivoSenha | ConvertTo-SecureString
        } elseif (-not $SomentePreparar) {
            $segredo = Read-Host 'Senha da conta ngs_app existente' -AsSecureString
        }
    } else { throw 'Confira se ngs_app permite login e possui apenas privilegios de aplicacao.' }
    Instalar-NgsEsquema '006_permissoes.sql'
    Instalar-NgsEsquema '007_fluxos.sql'
    Instalar-NgsEsquema '008_sondas.sql'
    Instalar-NgsEsquema '009_continuidade.sql'
    Instalar-NgsEsquema '010_central.sql'
    Instalar-NgsEsquema '011_nos.sql'
    Instalar-NgsEsquema '012_planos.sql'
    Instalar-NgsEsquema '013_historico_planos.sql'
    Instalar-NgsEsquema '014_historico_diario.sql'
    Instalar-NgsEsquema '015_cofre_remoto.sql'
    Instalar-NgsEsquema '016_confirmacoes_cofre.sql'
    Instalar-NgsEsquema '017_agendas_relatorios.sql'
    Instalar-NgsEsquema '018_envio_relatorios.sql'
    if ($SomentePreparar) { Write-Host 'Esquema pronto. Nenhum cadastro importado.'; return }
    $temCadastro = Executar-NgsSqlLocal 'SELECT count(*) FROM ngs.cadastro_noc;'
    $arquivos = @(
        (Join-Path $env:APPDATA 'Netgatewaysaver\inventory.json')
        (Join-Path $env:LOCALAPPDATA 'Netgatewaysaver\Dados\noc.json')
    ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }
    $temJson = [bool]$arquivos
    if ($Importar -and $temCadastro -ne '0') { throw 'Ja existe um cadastro no banco. Execute novamente sem -Importar.' }
    if ($Importar -and -not $temJson) { throw 'Nenhum cadastro local encontrado. Para iniciar vazio, execute sem -Importar.' }
    if (-not $Importar -and $temJson -and $temCadastro -eq '0') {
        throw 'Cadastro local encontrado. Execute .\iniciar-postgresql.ps1 -Importar para criar o backup e copiar o inventario e o mapa.'
    }
    if ($Importar) {
        $backup = Join-Path $env:LOCALAPPDATA ('Netgatewaysaver\Backups\' + [guid]::NewGuid().ToString('N'))
        [System.IO.Directory]::CreateDirectory($backup) | Out-Null
        foreach ($origem in $arquivos) {
            $copia = Join-Path $backup ([System.IO.Path]::GetFileName($origem))
            Copy-Item -LiteralPath $origem -Destination $copia
            if ((Get-FileHash -LiteralPath $origem).Hash -ne (Get-FileHash -LiteralPath $copia).Hash) {
                throw 'A copia do cadastro divergiu da origem. Feche o aplicativo e tente novamente.'
            }
        }
        Write-Host "Backup do cadastro verificado em $backup"
    }
    if ($CentralExterna) { $env:NGS_CENTRAL_EXTERNA = "1" }
    $env:NGS_CADASTRO = if ($Importar) { 'importar' } else { 'postgresql' }
    $config = New-Object System.Data.Common.DbConnectionStringBuilder
    $config.set_ConnectionString('Host=127.0.0.1;Port=5432;Database=netgatewaysaver;Username=ngs_app;SSL Mode=Disable')
    $config.Add('Password', [System.Net.NetworkCredential]::new('', $segredo).Password)
    $env:NGS_POSTGRES_CONNECTION_STRING = $config.get_ConnectionString()
    $config.Clear()
    $exe = if ($Avalonia) { '.\Netgatewaysaver.Desktop\bin\Release\net10.0\Netgatewaysaver.Desktop.exe' } else { '.\bin\Release\net10.0-windows\Netgatewaysaver.exe' }
    if ($ativarFluxos) {
        $env:NGS_FLOW_BIND = [System.Net.IPEndPoint]::new($IpLocalFluxos, $PortaFluxos).ToString()
        $env:NGS_FLOW_SOURCES = $Exportadores -join ','
        Write-Host "Receptor de fluxos em UDP $env:NGS_FLOW_BIND"
    }
    if ($ComSonda) {
        $conexaoSonda = $env:NGS_SONDA_BANCO
        $credencialSonda = $env:NGS_CRED_BANCO
        try {
            $env:NGS_SONDA_BANCO = $env:NGS_POSTGRES_CONNECTION_STRING
            $env:NGS_CRED_BANCO = $env:NGS_SONDA_BANCO
            $sonda = Join-Path $PSScriptRoot 'Netgatewaysaver.Sonda/bin/Release/net10.0/Netgatewaysaver.Sonda.dll'
            Start-Process -FilePath (Get-Command dotnet.exe -CommandType Application | Select-Object -First 1).Source -ArgumentList ('"' + $sonda + '" "' + $PlanoSonda + '"') -WorkingDirectory $PSScriptRoot
        } finally {
            $env:NGS_SONDA_BANCO = $conexaoSonda
            $env:NGS_CRED_BANCO = $credencialSonda
        }
    }
    Start-Process -FilePath (Resolve-Path -LiteralPath $exe).Path -WorkingDirectory $PSScriptRoot
    Write-Host 'Entre com o perfil NOC ou Administrador de Redes e confira a origem dos dados no painel.'
} finally {
    if ($segredo) { $segredo.Dispose() }
    $env:NGS_POSTGRES_ADMIN_PASSWORD = $adminAnterior
    $env:NGS_POSTGRES_CONNECTION_STRING = $anterior
    $env:NGS_CENTRAL_EXTERNA = $centralAnterior
    $env:NGS_CADASTRO = $modoAnterior
    $env:NGS_FLOW_BIND = $escutaAnterior
    $env:NGS_FLOW_SOURCES = $fontesAnteriores
    Pop-Location
}
