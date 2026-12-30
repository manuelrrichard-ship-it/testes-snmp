#!/usr/bin/python3 -I
import argparse
import datetime as dt
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import platform
import re
import shutil
import stat
import struct
import subprocess
import sys
import tarfile
import tempfile
import time

MAX_TAR=1100*1024*1024
MAX_CONTEUDO=1024*1024*1024
MAX_JSON=65536
VERSAO=re.compile(r"4\.1\.0-preview\.([0-9]{1,4})\Z")
NOME=re.compile(r"[A-Za-z0-9_.+@ -]{1,200}\Z")
RESERVADOS={"plano.json","banco.cred","rodar.sh","dados","segredos.json","segredos.dpapi","appsettings.production.json","inventory.json"}
EXT_RESERVADAS={".dpapi",".pfx",".p12",".key",".pem",".env",".cred"}
UTC=dt.timezone.utc
RAIZ=Path("/opt/netgatewaysaver-sonda")
SERVICO="netgatewaysaver-sonda.service"
CONF=Path("/etc/netgatewaysaver/atualizacao.json")
PUBLICA=Path("/etc/netgatewaysaver/publicador.pem")
ESTADO=Path("/var/lib/ngs-atualizador")
CONTA="ngs-sonda"

def exigir(condicao,mensagem):
    if not condicao:
        raise ValueError(mensagem)

def agora():
    return dt.datetime.now(UTC)

def data(texto):
    exigir(isinstance(texto,str) and texto.endswith("Z"),"Horário inválido.")
    return dt.datetime.fromisoformat(texto[:-1]+"+00:00")

def numero_versao(texto):
    m=VERSAO.fullmatch(texto) if isinstance(texto,str) else None
    exigir(m is not None,"Versão não reconhecida.")
    return int(m.group(1))

def json_unico(pares):
    obj={}
    for k,v in pares:
        exigir(k not in obj,"Propriedade JSON duplicada.")
        obj[k]=v
    return obj

def ler_json(dados):
    exigir(len(dados)<=MAX_JSON,"JSON acima do limite.")
    return json.loads(dados.decode("utf-8-sig"),object_pairs_hook=json_unico)

def sha(caminho):
    h=hashlib.sha256()
    with caminho.open("rb") as f:
        for b in iter(lambda:f.read(1024*1024),b""):
            h.update(b)
    return h.hexdigest()

def comando(args,**kw):
    return subprocess.run(args,check=True,timeout=kw.pop("timeout",45),**kw)

def caminho_publicacao(nome):
    p=PurePosixPath(nome)
    exigir(isinstance(nome,str) and len(nome)<=400 and not p.is_absolute() and p.as_posix()==nome and
           all(NOME.fullmatch(x) and x not in (".","..") and x.lower() not in RESERVADOS and
               PurePosixPath(x).suffix.lower() not in EXT_RESERVADAS for x in p.parts),"Nome reservado ou inválido na publicação.")
    return p

def conferir_zip_tar(arquivo,destino=None):
    vistos=set()
    total=0
    with tarfile.open(arquivo,"r:") as pacote:
        for item in pacote:
            nome=caminho_publicacao(item.name)
            exigir(item.isfile() and not item.issparse() and len(vistos)<10000 and nome not in vistos and item.size>=0,"Entrada inválida ou duplicada.")
            vistos.add(nome)
            total+=item.size
            exigir(total<=MAX_CONTEUDO,"Publicação acima de 1 GiB.")
            if destino is not None:
                alvo=destino.joinpath(*nome.parts)
                alvo.parent.mkdir(parents=True,exist_ok=True,mode=0o755)
                for pai in alvo.parents:
                    if pai==destino: break
                    pai.chmod(0o755)
                with pacote.extractfile(item) as origem,alvo.open("xb") as saida:
                    shutil.copyfileobj(origem,saida,1024*1024)
                alvo.chmod(0o755 if item.mode&0o111 or nome.as_posix()=="Netgatewaysaver.Sonda" else 0o644)
    exigir(PurePosixPath("Netgatewaysaver.Sonda") in vistos,"Apphost Linux ausente.")
    return len(vistos)

def validar_manifesto(m,arquivo):
    exigir(set(m)=={"formato","versao","plataforma","emitido","expira","tamanho","sha256"} and m["formato"]==1,"Formato inválido.")
    numero_versao(m["versao"])
    exigir(m["plataforma"] in ("linux-x64","linux-arm64"),"Plataforma inválida.")
    inicio,fim=data(m["emitido"]),data(m["expira"])
    exigir(inicio<=agora()+dt.timedelta(minutes=2) and inicio<fim and agora()<fim<=inicio+dt.timedelta(days=30),"Manifesto vencido ou relógio inválido.")
    exigir(type(m["tamanho"]) is int and 0<m["tamanho"]<=MAX_TAR and arquivo.stat().st_size==m["tamanho"],"Tamanho divergente.")
    exigir(isinstance(m["sha256"],str) and re.fullmatch("[a-f0-9]{64}",m["sha256"]) and sha(arquivo)==m["sha256"],"Hash divergente.")

def verificar_assinatura(publica,manifesto,assinatura):
    exigir(assinatura.stat().st_size in range(256,1025),"Assinatura RSA inválida.")
    r=comando(["openssl","rsa","-pubin","-in",str(publica),"-text","-noout"],capture_output=True,text=True)
    exigir(re.search(r"\((?:[2-8][0-9]{3}) bit\)",r.stdout) and int(re.search(r"\(([0-9]+) bit\)",r.stdout).group(1))>=2048,"Chave pública RSA inválida.")
    comando(["openssl","dgst","-sha256","-verify",str(publica),"-signature",str(assinatura),str(manifesto)],stdout=subprocess.DEVNULL)

def publicar(a):
    numero_versao(a.versao)
    exigir(1<=a.dias<=30,"Validade inválida.")
    origem=a.publicacao.resolve(strict=True)
    destino=a.destino.resolve()
    exigir(origem.is_dir() and not a.publicacao.is_symlink() and origem!=destino and origem not in destino.parents and not destino.exists(),"Use uma pasta de destino nova, fora da publicação.")
    destino.mkdir(mode=0o700,parents=False)
    try:
        pacote=destino/"publicacao.tar"
        total=0
        with tarfile.open(pacote,"x:") as t:
            for f in sorted(origem.rglob("*")):
                s=f.lstat()
                exigir(not stat.S_ISLNK(s.st_mode) and not getattr(s,"st_file_attributes",0)&getattr(stat,"FILE_ATTRIBUTE_REPARSE_POINT",0),"Links não autorizados.")
                if stat.S_ISDIR(s.st_mode):
                    continue
                exigir(stat.S_ISREG(s.st_mode) and s.st_nlink==1,"Arquivo especial ou hardlink.")
                nome=f.relative_to(origem).as_posix()
                caminho_publicacao(nome)
                total+=s.st_size
                exigir(total<=MAX_CONTEUDO,"Publicação acima de 1 GiB.")
                info=t.gettarinfo(str(f),arcname=nome)
                exigir(info.isfile(),"Arquivo inválido.")
                info.uid=info.gid=0;info.uname=info.gname=""
                with f.open("rb") as inp:
                    t.addfile(info,inp)
        conferir_zip_tar(pacote)
        inicio=agora()
        m={"formato":1,"versao":a.versao,"plataforma":a.plataforma,"emitido":inicio.isoformat().replace("+00:00","Z"),
           "expira":(inicio+dt.timedelta(days=a.dias)).isoformat().replace("+00:00","Z"),"tamanho":pacote.stat().st_size,"sha256":sha(pacote)}
        (destino/"manifesto.json").write_text(json.dumps(m,separators=(",",":")),encoding="utf-8")
        comando(["openssl","dgst","-sha256","-sign",str(a.chave),"-out",str(destino/"manifesto.sig"),str(destino/"manifesto.json")],timeout=120)
        print("Lote assinado. Confira a chave pública aprovada antes da distribuição.")
    except BaseException:
        shutil.rmtree(destino)
        raise

def protegido(p,privado=False):
    s=p.lstat()
    exigir(not p.is_symlink() and s.st_uid==0 and not s.st_mode&0o022 and (not privado or not s.st_mode&0o077),"Arquivo de atualização deve ser root e não gravável por terceiros.")
    exigir(stat.S_ISDIR(s.st_mode) or stat.S_ISREG(s.st_mode) and s.st_nlink==1,"Arquivo especial ou link.")

def ler_exato(entrada,n):
    b=entrada.read(n)
    exigir(len(b)==n,"Transferência incompleta.")
    return b

def receber(pasta):
    entrada=sys.stdin.buffer
    nm,ns,nt=struct.unpack("!IIQ",ler_exato(entrada,16))
    exigir(0<nm<=MAX_JSON and 256<=ns<=1024 and 0<nt<=MAX_TAR,"Cabeçalho inválido.")
    manifesto,assinatura,pacote=(pasta/x for x in ("manifesto.json","manifesto.sig","publicacao.tar"))
    manifesto.write_bytes(ler_exato(entrada,nm))
    assinatura.write_bytes(ler_exato(entrada,ns))
    verificar_assinatura(PUBLICA,manifesto,assinatura)
    m=ler_json(manifesto.read_bytes())
    exigir(m.get("tamanho")==nt,"Tamanho não autorizado.")
    with pacote.open("xb") as out:
        restante=nt
        while restante:
            b=ler_exato(entrada,min(restante,1024*1024))
            out.write(b);restante-=len(b)
    exigir(not entrada.read(1),"Dados excedentes.")
    validar_manifesto(m,pacote)
    return m,pacote

def gravar_estado(caminho,obj):
    with tempfile.NamedTemporaryFile(mode="w",dir=caminho.parent,encoding="utf-8",delete=False) as f:
        tmp=Path(f.name)
        json.dump(obj,f,ensure_ascii=False)
        f.flush();os.fsync(f.fileno())
    os.replace(tmp,caminho)
    if os.name=="posix":
        fd=os.open(caminho.parent,os.O_RDONLY|os.O_DIRECTORY)
        try: os.fsync(fd)
        finally: os.close(fd)

def status_sonda(binario):
    cred=comando(["systemd-creds","decrypt","--name=NGS_SONDA_BANCO",str(RAIZ/"banco.cred"),"-"],capture_output=True).stdout
    exigir(0<len(cred)<=8192,"Credencial de instalação inválida.")
    r=comando(["runuser","-u",CONTA,"--",str(binario),"--estado-instalacao-linux"],input=cred,capture_output=True,timeout=30)
    return ler_json(r.stdout)

def saudavel(z,permitir):
    exigir(z.get("atual") is True and z.get("estadoPlano") in ("local","aplicado") and
           z.get("revisaoAplicada")==z.get("revisaoDisponivel"),"Nó sem sinal ou plano atualizado.")
    if z.get("titular") is True:
        exigir(permitir and z.get("reservasAtuais",0)>=1,"Titular exige autorização e reserva recente.")
    else:
        exigir(z.get("titular") is False and z.get("titularesAtuais")==1,"Reserva requer titular recente.")

def aguardar(versao,anterior,espera,verificador=None):
    fim=time.monotonic()+espera
    while time.monotonic()<fim:
        try:
            z=status_sonda(verificador or RAIZ/"Netgatewaysaver.Sonda")
            if z["atual"] is True and z["versao"]==versao and data(z["instante"].replace("+00:00","Z"))>data(anterior.replace("+00:00","Z")) and z["estadoPlano"] in ("local","aplicado") and z["revisaoAplicada"]==z["revisaoDisponivel"]:
                comando(["systemctl","is-active","--quiet",SERVICO])
                return z
        except (ValueError,KeyError,subprocess.SubprocessError):
            pass
        time.sleep(4)
    raise ValueError("Novo heartbeat não confirmado.")

def checar_servico():
    props=comando(["systemctl","show",SERVICO,"-p","User","-p","Group","-p","FragmentPath","-p","DropInPaths","-p","WorkingDirectory","-p","ExecStart"],capture_output=True,text=True).stdout
    d=dict(x.split("=",1) for x in props.splitlines() if "=" in x)
    exigir(d.get("User")==CONTA and d.get("Group")==CONTA and d.get("WorkingDirectory")==str(RAIZ) and
        d.get("FragmentPath")=="/etc/systemd/system/"+SERVICO and not d.get("DropInPaths") and
        "path="+str(RAIZ/"rodar.sh")+" ;" in d.get("ExecStart",""),"Serviço diferente do provisionamento suportado.")
    protegido(Path(d["FragmentPath"]))
    comando(["systemctl","is-active","--quiet",SERVICO])

def atualizar_no():
    import fcntl
    exigir(os.geteuid()==0,"Helper exige sudo autorizado.")
    os.environ["PATH"]="/usr/sbin:/usr/bin:/sbin:/bin"
    os.umask(0o077)
    for p in (CONF.parent,CONF,PUBLICA,RAIZ,Path("/opt"),Path("/var/lib")):
        protegido(p)
    cfg=ler_json(CONF.read_bytes())
    exigir(set(cfg)=={"permitirTitular","esperaSegundos"} and type(cfg["permitirTitular"]) is bool and type(cfg["esperaSegundos"]) is int and 60<=cfg["esperaSegundos"]<=900,"Configuração inválida.")
    ESTADO.mkdir(mode=0o700,exist_ok=True);protegido(ESTADO,True)
    with (ESTADO/"lock").open("a+b") as lock:
        fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        estado=ESTADO/"estado.json"
        if estado.exists():
            protegido(estado,True)
            exigir(ler_json(estado.read_bytes()).get("estado")=="concluido","Atualização anterior não confirmada; revisão manual.")
        with tempfile.TemporaryDirectory(prefix=".ngs-recebido-",dir="/opt") as tmp:
            pasta=Path(tmp)
            m,pacote=receber(pasta)
            arq=platform.machine().lower()
            exigir(m["plataforma"]=={"x86_64":"linux-x64","aarch64":"linux-arm64"}.get(arq),"Publicação de arquitetura diferente.")
            checar_servico()
            for p in RAIZ.rglob("*"):
                protegido(p)
            token=os.urandom(12).hex()
            nova=Path("/opt/.ngs-nova-"+token)
            backup=Path("/opt/.ngs-anterior-"+token)
            falhou=Path("/opt/.ngs-falhou-"+token)
            nova.mkdir(mode=0o755);nova.chmod(0o755)
            alterou=False;parou=False;mudou=False
            try:
                conferir_zip_tar(pacote,nova)
                for n in ("plano.json","banco.cred","rodar.sh"):
                    origem=RAIZ/n
                    protegido(origem,n=="banco.cred")
                    s=origem.stat()
                    shutil.copy2(origem,nova/n);os.chown(nova/n,s.st_uid,s.st_gid)
                ver=comando(["runuser","-u",CONTA,"--",str(nova/"Netgatewaysaver.Sonda"),"--versao"],capture_output=True,text=True).stdout.strip()
                exigir(ver==m["versao"],"Versão da publicação diferente.")
                comando(["runuser","-u",CONTA,"--",str(nova/"Netgatewaysaver.Sonda"),str(nova/"plano.json"),"--verificar"],stdout=subprocess.DEVNULL)
                velho=status_sonda(nova/"Netgatewaysaver.Sonda")
                instalado=comando(["runuser","-u",CONTA,"--",str(RAIZ/"Netgatewaysaver.Sonda"),"--versao"],capture_output=True,text=True).stdout.strip()
                exigir(instalado==velho["versao"],"Versão instalada difere do sinal.")
                if velho.get("versao")==m["versao"] and velho.get("atual") is True and velho.get("estadoPlano") in ("local","aplicado") and velho.get("revisaoAplicada")==velho.get("revisaoDisponivel"):
                    print(json.dumps({"estado":"ja-atualizado","versao":m["versao"],"pop":velho["pop"],"no":velho["no"]}));return
                exigir(numero_versao(m["versao"])>numero_versao(velho["versao"]),"Downgrade recusado.")
                saudavel(velho,cfg["permitirTitular"])
                atual=status_sonda(nova/"Netgatewaysaver.Sonda")
                saudavel(atual,cfg["permitirTitular"])
                exigir(atual["versao"]==velho["versao"],"Versão mudou durante a preparação.")
                registro={"estado":"executando","versao":m["versao"],"backup":str(backup),"inicio":agora().isoformat()}
                gravar_estado(estado,registro);alterou=True;parou=True
                comando(["systemctl","stop",SERVICO],timeout=90)
                os.rename(RAIZ,backup);mudou=True
                os.rename(nova,RAIZ)
                fd=os.open(RAIZ.parent,os.O_RDONLY|os.O_DIRECTORY)
                try: os.fsync(fd)
                finally: os.close(fd)
                comando(["systemctl","start",SERVICO],timeout=90)
                depois=aguardar(m["versao"],atual["instante"],cfg["esperaSegundos"])
                registro.update(estado="concluido",fim=agora().isoformat(),pop=depois["pop"],no=depois["no"])
                gravar_estado(estado,registro)
                print(json.dumps({"estado":"atualizado","versao":m["versao"],"pop":depois["pop"],"no":depois["no"]}))
            except BaseException:
                if alterou:
                    registro["estado"]="falhou"
                    try:
                        if parou:
                            comando(["systemctl","stop",SERVICO],timeout=90)
                            if mudou:
                                if RAIZ.exists(): os.rename(RAIZ,falhou)
                                os.rename(backup,RAIZ)
                            comando(["systemctl","start",SERVICO],timeout=90)
                            aguardar(velho["versao"],atual["instante"],cfg["esperaSegundos"],(falhou if falhou.exists() else nova)/"Netgatewaysaver.Sonda")
                            registro["rollback"]="confirmado"
                    except BaseException:
                        registro["rollback"]="nao-confirmado"
                    gravar_estado(estado,registro)
                raise
            finally:
                if nova.exists(): shutil.rmtree(nova)

def principal():
    if len(sys.argv)==1 and os.name=="posix" and os.geteuid()==0 and Path(sys.argv[0]).resolve()==Path("/usr/local/sbin/ngs-atualizar-sonda"):
        atualizar_no();return
    ap=argparse.ArgumentParser()
    sub=ap.add_subparsers(dest="modo",required=True)
    p=sub.add_parser("publicar")
    p.add_argument("--publicacao",type=Path,required=True)
    p.add_argument("--destino",type=Path,required=True)
    p.add_argument("--chave",type=Path,required=True)
    p.add_argument("--versao",required=True)
    p.add_argument("--plataforma",choices=("linux-x64","linux-arm64"),required=True)
    p.add_argument("--dias",type=int,default=7)
    a=ap.parse_args()
    publicar(a)

if __name__=="__main__":
    try: principal()
    except (OSError,ValueError,RuntimeError,subprocess.SubprocessError,tarfile.TarError) as e:
        print("Atualização recusada ou interrompida: "+type(e).__name__,file=sys.stderr)
        sys.exit(1)
