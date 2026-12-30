#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess,ConfirmImpact='High')]
param(
    [Parameter(Mandatory)][Alias('Computador')][string[]] $Computadores,
    [Parameter(Mandatory)][string] $Publicacao,
    [Parameter(Mandatory)][ValidatePattern('\A4\.1\.0-preview\.[0-9]{1,4}\z')][string] $VersaoEsperada,
    [ValidateRange(1024,65535)][int] $Porta=5986,
    [ValidateRange(60,900)][int] $EsperaSinal=180,
    [ValidatePattern('\A[a-fA-F0-9]{40}\z')][string] $CertificadoCliente,
    [switch] $PermitirTitular,
    [hashtable] $HashesAutorizados
)
$ErrorActionPreference='Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Execute no Windows com WinRM HTTPS autorizado.' }
if ($Computadores.Count -lt 1 -or $Computadores.Count -gt 16 -or
    @($Computadores | Sort-Object -Unique).Count -ne $Computadores.Count -or
    @($Computadores | Where-Object { $_ -notmatch '\A[a-zA-Z0-9-]+(\.[a-zA-Z0-9-]+)+\z' -or [Uri]::CheckHostName($_) -ne 'Dns' }).Count) {
    throw 'Informe 1 a 16 FQDNs TLS distintos, em ordem de atualização.'
}
$origem=(Resolve-Path -LiteralPath $Publicacao).ProviderPath
$binario=Join-Path $origem 'Netgatewaysaver.Sonda.exe'
if(-not (Test-Path -LiteralPath $binario -PathType Leaf)){throw 'Informe a publicação Windows da sonda de origem confiável.'}
$itens=@(Get-ChildItem -LiteralPath $origem -Force -Recurse)
if(((Get-Item -LiteralPath $origem).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    @($itens | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) {throw 'Publicação com links ou junções.'}
$reservados=@('Dados','plano.json','segredos.dpapi')
if(@(Get-ChildItem -LiteralPath $origem -Force | Where-Object { $_.Name -in $reservados }).Count -or
    @($itens | Where-Object { $_.Extension -in @('.dpapi','.pfx','.p12','.pem','.key','.env') -or $_.Name -in @('plano.json','segredos.json','appsettings.Production.json') }).Count){
    throw 'A publicação deve conter somente binários/recursos, sem dados ou credenciais.'
}
$arquivos=@($itens | Where-Object { -not $_.PSIsContainer })
if($arquivos.Count -gt 10000 -or ($arquivos | Measure-Object Length -Sum).Sum -gt 1073741824){throw 'Publicação acima do limite.'}
$raiz=$origem.TrimEnd([char[]]'\/')+[IO.Path]::DirectorySeparatorChar
$hashes=@{}
foreach($arquivo in $arquivos){$hashes[$arquivo.FullName.Substring($raiz.Length)]=(Get-FileHash -LiteralPath $arquivo.FullName -Algorithm SHA256).Hash}
if($null -ne $HashesAutorizados){
    if($hashes.Count -ne $HashesAutorizados.Count){throw 'Quantidade de arquivos diferente da publicação assinada.'}
    foreach($rel in $hashes.Keys){
        if(-not $HashesAutorizados.ContainsKey($rel) -or $hashes[$rel] -cne $HashesAutorizados[$rel]){throw 'Publicação diferente do manifesto autorizado.'}
    }
}
foreach($computador in $Computadores){
    if(-not $PSCmdlet.ShouldProcess($computador,"Atualizar sonda Windows para $VersaoEsperada (um nó por vez)")){continue}
    $sessao=$null;$estagio=$null
    try{
        $opcoesSessao=@{ComputerName=$computador;Port=$Porta;UseSSL=$true;SessionOption=(New-PSSessionOption -OpenTimeout 15000 -OperationTimeout 1200000)}
        if ($CertificadoCliente) { $opcoesSessao.CertificateThumbprint=$CertificadoCliente }
        else { $opcoesSessao.Authentication='Kerberos' }
        $sessao=New-PSSession @opcoesSessao
        $estagio=Invoke-Command -Session $sessao -ScriptBlock {
            $ErrorActionPreference='Stop'
            $admin=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
            if(-not $admin.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Sessão sem autorização administrativa.'}
            $pasta=Join-Path $env:ProgramFiles ('NGS-Atualizacao-'+[guid]::NewGuid().ToString('N'))
            New-Item -ItemType Directory -Path $pasta | Out-Null
            & icacls.exe $pasta '/inheritance:r' '/grant:r' '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
            if($LASTEXITCODE -ne 0){throw 'Falha ao proteger pasta de atualização.'}
            New-Item -ItemType Directory -Path (Join-Path $pasta 'nova') | Out-Null
            $pasta
        }
        Get-ChildItem -LiteralPath $origem -Force | Copy-Item -Destination (Join-Path $estagio 'nova') -ToSession $sessao -Recurse -Force
        Invoke-Command -Session $sessao -ArgumentList $estagio,$hashes,$VersaoEsperada,$EsperaSinal,([bool]$PermitirTitular) -ScriptBlock {
            param($pasta,$manifesto,$versao,$espera,$titularPermitido)
            $ErrorActionPreference='Stop'
            $nome='NetgatewaysaverSonda';$raiz=Join-Path $env:ProgramFiles $nome
            $nova=Join-Path $pasta 'nova';$backup=Join-Path $pasta 'anterior'
            $verificador=Join-Path $nova 'Netgatewaysaver.Sonda.exe'
            $plano=Join-Path $raiz 'plano.json';$cofre=Join-Path $raiz 'segredos.dpapi'
            $arquivoDados=Join-Path $raiz 'Dados';$reservados=@('Dados','plano.json','segredos.dpapi')
            $lock=[IO.File]::Open((Join-Path $env:ProgramFiles 'NGS-Atualizacao.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
            function Estado-Ngs {
                $texto=& $verificador '--estado-instalacao'
                if($LASTEXITCODE -ne 0){throw 'Não foi possível verificar o estado do nó no PostgreSQL.'}
                return ($texto | Out-String | ConvertFrom-Json)
            }
            function Aguardar-Ngs([string]$esperada,[DateTimeOffset]$anterior){
                $fim=[DateTimeOffset]::UtcNow.AddSeconds($espera)
                do{
                    if((Get-Service -Name $nome).Status -ne 'Running'){throw 'Serviço não está em execução.'}
                    try{$z=Estado-Ngs}catch{$z=$null}
                    if($z -and $z.atual -eq $true -and $z.versao -ceq $esperada -and
                        [DateTimeOffset]$z.instante -gt $anterior -and $z.estadoPlano -in @('local','aplicado') -and
                        $z.revisaoAplicada -eq $z.revisaoDisponivel){return $z}
                    Start-Sleep -Seconds 4
                }while([DateTimeOffset]::UtcNow -lt $fim)
                throw 'Novo sinal de coleta na versão/revisão esperada não apareceu.'
            }
            function Parar-Ngs {
                if((Get-Service -Name $nome).Status -ne 'Stopped'){Stop-Service -Name $nome}
                (Get-Service -Name $nome).WaitForStatus([ServiceProcess.ServiceControllerStatus]::Stopped,[TimeSpan]::FromSeconds(45))
            }
            function Iniciar-Ngs {
                Start-Service -Name $nome
                (Get-Service -Name $nome).WaitForStatus([ServiceProcess.ServiceControllerStatus]::Running,[TimeSpan]::FromSeconds(45))
            }
            function Arquivos-Ngs { Get-ChildItem -LiteralPath $raiz -Force | Where-Object { $_.Name -notin $reservados } }
            function Limpar-Ngs { Arquivos-Ngs | Remove-Item -Recurse -Force }
            $alterou=$false;$parada=$false;$antes=$null
            try{
                if(@(Get-ChildItem -LiteralPath $nova -File -Recurse -Force).Count -ne $manifesto.Count){throw 'Transferência incompleta.'}
                foreach($par in $manifesto.GetEnumerator()){
                    if((Get-FileHash -LiteralPath (Join-Path $nova $par.Key) -Algorithm SHA256).Hash -cne $par.Value){throw 'Hash divergente.'}
                }
                $v=(& $verificador '--versao' | Out-String).Trim()
                if($LASTEXITCODE -ne 0 -or $v -cne $versao){throw 'Versão publicada diferente da esperada.'}
                $svc=Get-CimInstance -ClassName Win32_Service -Filter "Name='$nome'"
                $pathEsperado='"'+(Join-Path $raiz 'Netgatewaysaver.Sonda.exe')+'" --servico-windows'
                if(-not $svc -or $svc.PathName -ne $pathEsperado -or $svc.StartName -notin @('NT AUTHORITY\LocalService','NT AUTHORITY\LOCAL SERVICE') -or
                    (Get-Service -Name $nome).Status -ne 'Running'){throw 'Instalação existente não corresponde ao serviço esperado em execução.'}
                foreach($x in @($raiz,$plano,$cofre,$arquivoDados)){
                    if((Get-Item -LiteralPath $x).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Instalação com links/junções.'}
                }
                $atuais=@(Arquivos-Ngs)
                foreach($x in $atuais){
                    if($x.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Arquivo/junção não permitido.'}
                    if($x.PSIsContainer -and @(Get-ChildItem -LiteralPath $x.FullName -Recurse -Force | Where-Object {
                        ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $_.Extension -in @('.dpapi','.pfx','.p12','.pem','.key','.env')
                    }).Count){throw 'Arquivos locais não relacionados à publicação; confira a instalação.'}
                    if($x.Extension -in @('.dpapi','.pfx','.p12','.pem','.key','.env')){throw 'Credencial fora do cofre esperado.'}
                }
                & $verificador $plano '--verificar'
                if($LASTEXITCODE -ne 0){throw 'O plano instalado é incompatível com a publicação.'}
                $antes=Estado-Ngs
                if(-not $antes.atual -or $antes.estadoPlano -notin @('local','aplicado') -or
                    $antes.revisaoAplicada -ne $antes.revisaoDisponivel){throw 'Nó sem sinal recente ou com plano pendente/rejeitado.'}
                if($antes.versao -cnotmatch '\A4\.1\.0-preview\.[0-9]{1,4}\z'){throw 'Versão instalada não reconhecida.'}
                if($antes.versao -ceq $versao){[pscustomobject]@{No=$antes.no;Pop=$antes.pop;Estado='Já atualizado';Versao=$versao};return}
                if([int]($antes.versao.Split('.')[-1]) -ge [int]($versao.Split('.')[-1])){throw 'Downgrade não permitido neste procedimento.'}
                if($antes.titular -and (-not $titularPermitido -or $antes.reservasAtuais -lt 1)){
                    throw 'Titular requer autorização explícita e ao menos uma reserva recente. Atualize a reserva primeiro.'
                }
                if(-not $antes.titular -and $antes.titularesAtuais -ne 1){throw 'Não há exatamente um titular recente no POP da reserva.'}
                New-Item -ItemType Directory -Path $backup | Out-Null
                $atuais | Copy-Item -Destination $backup -Recurse -Force
                $hashAnterior=@{}
                $prefixo=$raiz+[IO.Path]::DirectorySeparatorChar
                foreach($x in $atuais){
                    if(-not(Test-Path -LiteralPath (Join-Path $backup $x.Name))){throw 'Backup incompleto.'}
                    $lista=if($x.PSIsContainer){@(Get-ChildItem -LiteralPath $x.FullName -File -Recurse -Force)}else{@($x)}
                    foreach($f in $lista){
                        $relativo=$f.FullName.Substring($prefixo.Length)
                        $h=(Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
                        if((Get-FileHash -LiteralPath (Join-Path $backup $relativo) -Algorithm SHA256).Hash -cne $h){throw 'Hash do backup divergente.'}
                        $hashAnterior[$relativo]=$h
                    }
                }
                if(@(Get-ChildItem -LiteralPath $backup -File -Recurse -Force).Count -ne $hashAnterior.Count){throw 'Backup incompleto.'}
                $hp=(Get-FileHash -LiteralPath $plano -Algorithm SHA256).Hash
                $hc=(Get-FileHash -LiteralPath $cofre -Algorithm SHA256).Hash
                $atual=Estado-Ngs
                if(-not $atual.atual -or $atual.versao -cne $antes.versao -or $atual.estadoPlano -notin @('local','aplicado') -or
                    ($atual.titular -and (-not $titularPermitido -or $atual.reservasAtuais -lt 1)) -or
                    (-not $atual.titular -and $atual.titularesAtuais -ne 1) -or $atual.revisaoAplicada -ne $atual.revisaoDisponivel){throw 'Estado da sonda mudou durante a preparação.'}
                $parada=$true;Parar-Ngs
                $alterou=$true;Limpar-Ngs
                Get-ChildItem -LiteralPath $nova -Force | Copy-Item -Destination $raiz -Recurse -Force
                foreach($par in $manifesto.GetEnumerator()){
                    if((Get-FileHash -LiteralPath (Join-Path $raiz $par.Key) -Algorithm SHA256).Hash -cne $par.Value){throw 'Arquivo instalado não corresponde à publicação.'}
                }
                if((Get-FileHash -LiteralPath $plano -Algorithm SHA256).Hash -cne $hp -or
                   (Get-FileHash -LiteralPath $cofre -Algorithm SHA256).Hash -cne $hc){throw 'Plano ou cofre mudou.'}
                Iniciar-Ngs
                $depois=Aguardar-Ngs $versao ([DateTimeOffset]$atual.instante)
                [pscustomobject]@{Pop=$depois.pop;No=$depois.no;Estado='Atualizado e sinal confirmado';Versao=$depois.versao;Backup=$backup}
            }catch{
                $erro=$_.Exception.Message
                if($parada){
                    try{
                        Parar-Ngs
                        if($alterou){
                            Limpar-Ngs
                            Get-ChildItem -LiteralPath $backup -Force | Copy-Item -Destination $raiz -Recurse -Force
                            foreach($par in $hashAnterior.GetEnumerator()){
                                if((Get-FileHash -LiteralPath (Join-Path $raiz $par.Key) -Algorithm SHA256).Hash -cne $par.Value){throw 'Hash divergente no rollback.'}
                            }
                        }
                        Iniciar-Ngs
                        $restaurado=Aguardar-Ngs $antes.versao ([DateTimeOffset]$antes.instante)
                        Write-Warning "Rollback confirmado para $($restaurado.versao). Backup preservado em $backup"
                    }catch{throw "Falha na atualização e rollback não confirmado. Inspecione o serviço e o backup em $backup. Interrompendo o lote."}
                }
                throw "Atualização não concluída: $erro. Lote interrompido."
            }finally{$lock.Dispose()}
        }
    }finally{
        if($sessao){Remove-PSSession $sessao}
    }
}
