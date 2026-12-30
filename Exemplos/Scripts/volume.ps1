$ErrorActionPreference = 'Stop'
$raiz = [IO.Path]::GetPathRoot($PSScriptRoot)
$disco = [IO.DriveInfo]::new($raiz)
if (-not $disco.IsReady -or $disco.TotalSize -le 0) { throw 'Volume indisponivel' }
$total = $disco.TotalSize
$livre = $disco.TotalFreeSpace
$usado = $total - $livre
@{ canais = @{
    livre = @{ valor = $livre; unidade = 'bytes' }
    usado = @{ valor = $usado; unidade = 'bytes' }
    total = @{ valor = $total; unidade = 'bytes' }
    ocupacao = @{ valor = 100.0 * $usado / $total; unidade = '%' }
}} | ConvertTo-Json -Depth 5 -Compress
