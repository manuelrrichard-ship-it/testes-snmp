#Requires -Version 5.1
[CmdletBinding()]
param([switch]$SomenteVerificar)
$ErrorActionPreference='Stop'
$raiz=$PSScriptRoot
function Verificar-Pasta {
    $principal=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    if(-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Controlador requer conta administrativa dedicada.'}
    if($raiz -ine (Join-Path $env:ProgramFiles 'NGS-Atualizador')){throw 'Instale em Program Files\\NGS-Atualizador.'}
    $itens=@(Get-Item -LiteralPath $raiz)+@(Get-ChildItem -LiteralPath $raiz -Force -Recurse)
    if(@($itens | Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'Links e junções não permitidos.'}
    foreach($item in $itens){
        $acl=Get-Acl -LiteralPath $item.FullName
        $owner=$acl.GetOwner([Security.Principal.SecurityIdentifier]).Value
        if($owner -notin @('S-1-5-18','S-1-5-32-544')){throw 'Proprietário fora de SYSTEM/Administradores.'}
        foreach($ace in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])){
            if($ace.AccessControlType -eq 'Allow' -and $ace.IdentityReference.Value -notin @('S-1-5-18','S-1-5-32-544') -and
                ($ace.FileSystemRights -band 0x500D0156)){throw 'Pasta do controlador possui permissões de alteração não autorizadas.'}
        }
    }
}
function Ler-Json([string]$caminho,[long]$limite) {
    if((Get-Item -LiteralPath $caminho).Length -gt $limite){throw 'Arquivo de configuração acima do limite.'}
    Get-Content -LiteralPath $caminho -Raw -Encoding UTF8 | ConvertFrom-Json
}
function Estado-Salvar([object]$estado) {
    $temp=Join-Path $raiz ('estado-'+[Guid]::NewGuid().ToString('N')+'.tmp')
    [IO.File]::WriteAllText($temp,($estado | ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
    if([IO.File]::Exists($arquivoEstado)){[IO.File]::Replace($temp,$arquivoEstado,$null)}
    else{[IO.File]::Move($temp,$arquivoEstado)}
}
Verificar-Pasta
$lock=[IO.File]::Open((Join-Path $raiz 'atualizacao.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
try{
    $cfg=Ler-Json (Join-Path $raiz 'config.json') 65536
    if($cfg.ativo -isnot [bool]){throw 'Configure ativo como booleano.'}
    if(-not $cfg.ativo -and -not $SomenteVerificar){return}
    if($cfg.permitirTitular -isnot [bool] -or $cfg.fingerprintSha256 -cnotmatch '\A[A-F0-9]{64}\z' -or
        $cfg.porta -isnot [ValueType] -or $cfg.porta -lt 1024 -or $cfg.porta -gt 65535 -or
        $cfg.esperaSinal -isnot [ValueType] -or $cfg.esperaSinal -lt 60 -or $cfg.esperaSinal -gt 900){throw 'Configuração inválida.'}
    $computadores=@($cfg.computadores)
    if($computadores.Count -lt 1 -or $computadores.Count -gt 16 -or @($computadores | Sort-Object -Unique).Count -ne $computadores.Count -or
        @($computadores | Where-Object {$_ -isnot [string] -or $_ -notmatch '\A[a-zA-Z0-9-]+(\.[a-zA-Z0-9-]+)+\z' -or [Uri]::CheckHostName($_) -ne 'Dns'}).Count){throw 'Lista de FQDNs inválida.'}
    if($cfg.certificadoCliente -and $cfg.certificadoCliente -notmatch '\A[A-Fa-f0-9]{40}\z'){throw 'Certificado cliente inválido.'}
    $lote=Join-Path $raiz 'lote';$mf=Join-Path $lote 'manifesto.json';$sig=Join-Path $lote 'manifesto.sig'
    if(-not(Test-Path -LiteralPath $mf -PathType Leaf)){if($SomenteVerificar){throw 'Nenhum manifesto publicado.'};return}
    if((Get-Item -LiteralPath $mf).Length -gt 4194304 -or (Get-Item -LiteralPath $sig).Length -gt 8192){throw 'Manifesto/assinatura acima do limite.'}
    $bytes=[IO.File]::ReadAllBytes($mf)
    $assinatura=[IO.File]::ReadAllBytes($sig)
    $certPath=Join-Path $raiz 'publicador.cer'
    if((Get-FileHash -LiteralPath $certPath -Algorithm SHA256).Hash -cne $cfg.fingerprintSha256){throw 'Certificado público divergente da impressão aprovada.'}
    $cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new($certPath)
    $rsa=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($cert)
    try{
        if($cert.HasPrivateKey -or $null -eq $rsa -or $rsa.KeySize -lt 2048 -or [DateTime]::UtcNow -lt $cert.NotBefore.ToUniversalTime() -or [DateTime]::UtcNow -ge $cert.NotAfter.ToUniversalTime() -or
            -not $rsa.VerifyData($bytes,$assinatura,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){throw 'Assinatura de publicação recusada.'}
    }finally{if($rsa){$rsa.Dispose()};$cert.Dispose()}
    $m=[Text.UTF8Encoding]::new($false,$true).GetString($bytes) | ConvertFrom-Json
    if($m.formato -ne 1 -or $m.versao -isnot [string] -or $m.versao -cnotmatch '\A4\.1\.0-preview\.[0-9]{1,4}\z'){throw 'Formato/versão inválida.'}
    $emitido=[DateTimeOffset]::ParseExact($m.emitido,'O',[Globalization.CultureInfo]::InvariantCulture)
    $expira=[DateTimeOffset]::ParseExact($m.expira,'O',[Globalization.CultureInfo]::InvariantCulture)
    $agora=[DateTimeOffset]::UtcNow
    if($emitido -gt $agora.AddMinutes(2) -or $expira -le $agora -or $expira -le $emitido -or $expira -gt $emitido.AddDays(30)){throw 'Manifesto expirado ou data inválida.'}
    $publicacao=(Join-Path $lote 'publicacao').TrimEnd('\')+'\'
    $arqs=@($m.arquivos);$hashes=@{}
    if($arqs.Count -lt 1 -or $arqs.Count -gt 10000){throw 'Quantidade de arquivos inválida.'}
    foreach($a in $arqs){
        if($a.caminho -isnot [string] -or $a.caminho.Length -gt 240 -or $a.caminho -match '[:/\x00-\x1f]' -or
            $a.caminho.StartsWith('\') -or @($a.caminho.Split('\') | Where-Object {$_ -in @('','.','..') -or $_.EndsWith('.') -or $_.EndsWith(' ')}).Count -or
            $hashes.ContainsKey($a.caminho) -or $a.sha256 -cnotmatch '\A[A-F0-9]{64}\z'){throw 'Entrada de manifesto inválida.'}
        $hashes.Add($a.caminho,$a.sha256)
    }
    $reais=@(Get-ChildItem -LiteralPath $publicacao -File -Recurse -Force)
    if($reais.Count -ne $hashes.Count -or ($reais | Measure-Object Length -Sum).Sum -gt 1073741824){throw 'Publicação incompleta ou excede limite.'}
    foreach($f in $reais){
        $rel=$f.FullName.Substring($publicacao.Length)
        if(-not $hashes.ContainsKey($rel) -or (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash -cne $hashes[$rel]){throw 'Hash de publicação divergente.'}
    }
    if($SomenteVerificar){Write-Output "Manifesto válido: $($m.versao)";return}
    $arquivoEstado=Join-Path $raiz 'estado.json'
    $versao=[int]($m.versao.Split('.')[-1])
    if(Test-Path -LiteralPath $arquivoEstado){
        $anterior=Ler-Json $arquivoEstado 65536
        if($anterior.versao -isnot [ValueType] -or $anterior.estado -notin @('executando','concluido','falhou')){throw 'Estado anterior inválido.'}
        if($anterior.estado -ne 'concluido'){throw 'Execução anterior não confirmada; revisão administrativa obrigatória antes de continuar.'}
        if($versao -le $anterior.versao){return}
    }
    $estado=[ordered]@{versao=$versao;estado='executando';inicio=$agora.ToString('O');concluido=$null;nos=@()}
    Estado-Salvar $estado
    try{
        $argsNgs=@{Publicacao=$publicacao;VersaoEsperada=$m.versao;Porta=[int]$cfg.porta;EsperaSinal=[int]$cfg.esperaSinal;
          PermitirTitular=[bool]$cfg.permitirTitular;HashesAutorizados=$hashes;Confirm=$false;ErrorAction='Stop'}
        if($cfg.certificadoCliente){$argsNgs.CertificadoCliente=$cfg.certificadoCliente}
        foreach($hostNgs in $computadores){
            $resultado=@(& (Join-Path $raiz 'atualizar-sondas-remotas.ps1') -Computadores @($hostNgs) @argsNgs)
            $confirmado=@($resultado | Where-Object {$_.Versao -ceq $m.versao -and $_.Estado -in @('Já atualizado','Atualizado e sinal confirmado')})
            if($confirmado.Count -ne 1){throw 'Atualização sem confirmação inequívoca.'}
            $estado.nos+=@([ordered]@{host=$hostNgs;pop=$confirmado[0].Pop;no=$confirmado[0].No;estado=$confirmado[0].Estado})
            Estado-Salvar $estado
        }
        $estado.estado='concluido'
    }catch{$estado.estado='falhou';throw}
    finally{$estado.concluido=[DateTimeOffset]::UtcNow.ToString('O');Estado-Salvar $estado}
}finally{$lock.Dispose()}
