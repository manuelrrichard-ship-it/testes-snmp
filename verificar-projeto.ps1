$ErrorActionPreference = 'Stop'

$versaoSdk = (& dotnet --version).Trim()
if ($versaoSdk -notmatch '^10\.0\.(\d+)$' -or [int]$Matches[1] -lt 405) {
    throw "SDK .NET 10.0.405 ou superior é obrigatório. Encontrado: $versaoSdk"
}

Write-Host "SDK detectado: $versaoSdk"

dotnet restore .\Netgatewaysaver.slnx --force-evaluate
if ($LASTEXITCODE -ne 0) { throw 'Falha no restore NuGet.' }

$projetosAuditados = @(
    '.\Netgatewaysaver.csproj',
    '.\Netgatewaysaver.Core\Netgatewaysaver.Core.csproj',
    '.\Netgatewaysaver.Noc\Netgatewaysaver.Noc.csproj',
    '.\Netgatewaysaver.Desktop\Netgatewaysaver.Desktop.csproj',
    '.\Netgatewaysaver.Platform.Windows\Netgatewaysaver.Platform.Windows.csproj',
    '.\Netgatewaysaver.Platform.Linux\Netgatewaysaver.Platform.Linux.csproj',
    '.\Netgatewaysaver.Platform.MacOS\Netgatewaysaver.Platform.MacOS.csproj'
)
foreach ($projeto in $projetosAuditados) {
    dotnet list $projeto package --vulnerable --include-transitive
    if ($LASTEXITCODE -ne 0) { throw "Falha ao consultar advisories de $projeto." }
}

dotnet build -m:1 .\Netgatewaysaver.slnx -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Falha no build Release.' }

dotnet run --project .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release --no-build
if ($LASTEXITCODE -ne 0) { throw 'Falha nos testes multiplataforma do Core.' }

dotnet run --project .\Tests\Netgatewaysaver.Tests.csproj -c Release --no-build
if ($LASTEXITCODE -ne 0) { throw 'Falha nos testes segurança e protocolos.' }

Write-Host 'Validação concluída. Confira e versione todos os arquivos packages.lock.json gerados.'
