#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Publicacao,
    [Parameter(Mandatory)][ValidatePattern('\A4\.1\.0-preview\.[0-9]{1,4}\z')][string]$Versao,
    [Parameter(Mandatory)][ValidatePattern('\A[A-Fa-f0-9]{40}\z')][string]$Certificado,
    [Parameter(Mandatory)][string]$Destino,
    [ValidateRange(1,30)][int]$ValidadeDias=7
)
$ErrorActionPreference='Stop'
$raiz=(Resolve-Path -LiteralPath $Publicacao).ProviderPath.TrimEnd('\')+'\'
$pasta=(Resolve-Path -LiteralPath $Destino).ProviderPath.TrimEnd('\')+'\'
if($pasta.StartsWith($raiz,[StringComparison]::OrdinalIgnoreCase)){throw 'Manifesto e assinatura devem ficar fora da publicação.'}
$entradas=@(Get-ChildItem -LiteralPath $raiz -Force -Recurse)
if((Get-Item -LiteralPath $raiz).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Publicação não pode ser um link.'}
if(@($entradas | Where-Object {($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $_.Extension -in @('.dpapi','.pfx','.p12','.pem','.key','.env') -or $_.Name -in @('Dados','plano.json','segredos.json','appsettings.Production.json')}).Count){throw 'Publicação contém links, dados ou credenciais.'}
$arquivos=@($entradas | Where-Object {-not $_.PSIsContainer})
if($arquivos.Count -lt 1 -or $arquivos.Count -gt 10000 -or ($arquivos | Measure-Object Length -Sum).Sum -gt 1073741824 -or -not(Test-Path -LiteralPath (Join-Path $raiz 'Netgatewaysaver.Sonda.exe') -PathType Leaf)){throw 'Publicação inválida.'}
$lista=@(foreach($f in ($arquivos | Sort-Object FullName)){
    [ordered]@{caminho=$f.FullName.Substring($raiz.Length);sha256=(Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash}
})
$agora=[DateTimeOffset]::UtcNow
$conteudo=[ordered]@{formato=1;versao=$Versao;emitido=$agora.ToString('O');expira=$agora.AddDays($ValidadeDias).ToString('O');arquivos=$lista}
$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($conteudo | ConvertTo-Json -Depth 5 -Compress))
if($bytes.Length -gt 4194304){throw 'Manifesto excede 4 MiB.'}
$cert=Get-Item -LiteralPath ('Cert:\CurrentUser\My\'+$Certificado)
if(-not $cert.HasPrivateKey -or $agora.UtcDateTime -lt $cert.NotBefore.ToUniversalTime() -or $agora.UtcDateTime -ge $cert.NotAfter.ToUniversalTime()){throw 'Certificado de publicação inválido.'}
$rsa=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
try{
    if($null -eq $rsa -or $rsa.KeySize -lt 2048){throw 'Chave RSA de publicação inválida.'}
    $assinatura=$rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $m=Join-Path $pasta 'manifesto.json';$s=Join-Path $pasta 'manifesto.sig'
    if((Test-Path -LiteralPath $m) -or (Test-Path -LiteralPath $s)){throw 'Destino já contém manifesto ou assinatura. Use uma pasta nova.'}
    [IO.File]::WriteAllBytes($m,$bytes)
    [IO.File]::WriteAllBytes($s,$assinatura)
    Write-Output "Publicação assinada: $Versao. Arquivos: $($lista.Count). Certificado público: $($cert.Thumbprint)."
}finally{if($rsa){$rsa.Dispose()};$cert.Dispose()}
