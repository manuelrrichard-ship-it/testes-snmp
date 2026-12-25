$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $raiz

function Executar-Etapa([string]$Titulo, [scriptblock]$Acao) {
    Write-Host "`n=== $Titulo ===" -ForegroundColor Cyan
    & $Acao
    if ($LASTEXITCODE -ne 0) {
        throw "Falha na etapa: $Titulo (exit code $LASTEXITCODE)"
    }
}

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    throw 'SDK .NET não encontrado. Instale o SDK .NET 10 antes de executar a validação.'
}

Executar-Etapa 'Restaurar dependências em modo lock-file' { dotnet restore .\Netgatewaysaver.slnx --locked-mode }
Executar-Etapa 'Compilar solução em Release' { dotnet build .\Netgatewaysaver.slnx -c Release --no-restore }
Executar-Etapa 'Executar testes Core' { dotnet run --project .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release --no-build }
Executar-Etapa 'Executar testes de plataforma Windows' { dotnet test .\Tests\Netgatewaysaver.Tests.csproj -c Release --no-build }
Executar-Etapa 'Auditar pacotes vulneráveis (incluindo transitivos)' { dotnet list .\Netgatewaysaver.slnx package --vulnerable --include-transitive }

Write-Host "`nValidação concluída. Guarde os logs e a saída da auditoria como evidência de release." -ForegroundColor Green
