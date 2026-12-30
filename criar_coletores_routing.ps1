param(
    [string]$ProjectRoot = (Join-Path $PSScriptRoot "Netgatewaysaver.Core")
)

$ErrorActionPreference = "Stop"
$origem = Join-Path $PSScriptRoot "Netgatewaysaver.Core/Services/Routing"
$destino = Join-Path ([IO.Path]::GetFullPath($ProjectRoot)) "Services/Routing"
$arquivos = @(Get-ChildItem -LiteralPath $origem -File -Recurse -Filter "*.cs")
if ($arquivos.Count -eq 0) { throw "Fontes canônicos de roteamento ausentes." }

foreach ($arquivo in $arquivos) {
    $relativo = $arquivo.FullName.Substring($origem.Length).TrimStart([char[]]"/\")
    $alvo = Join-Path $destino $relativo
    if (Test-Path -LiteralPath $alvo) {
        if ((Get-FileHash -LiteralPath $arquivo.FullName -Algorithm SHA256).Hash -ne
            (Get-FileHash -LiteralPath $alvo -Algorithm SHA256).Hash) {
            throw "Arquivo diferente no destino. Nenhum arquivo existente será sobrescrito."
        }
    }
}

foreach ($arquivo in $arquivos) {
    $relativo = $arquivo.FullName.Substring($origem.Length).TrimStart([char[]]"/\")
    $alvo = Join-Path $destino $relativo
    if (-not (Test-Path -LiteralPath $alvo)) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $alvo) | Out-Null
        [IO.File]::Copy($arquivo.FullName, $alvo, $false)
    }
}
Write-Host "Coletores canônicos conferidos. Nenhum fonte existente foi sobrescrito."
