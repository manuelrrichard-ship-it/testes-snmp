#!/usr/bin/env python3
"""Provisiona uma NOVA sonda Linux por SSH em host administrado.
Python 3 + OpenSSH; confirme a chave do host por canal independente.
"""
import argparse
import getpass
import hashlib
import ipaddress
import json
import os
from pathlib import Path
import re
import shlex
import shutil
import stat
import subprocess
import tarfile
import tempfile
import warnings

def destino_valido(valor):
    if valor.startswith("-") or len(valor)>255 or any(c.isspace() for c in valor):
        return False
    try:
        ipaddress.ip_address(valor)
        return True
    except ValueError:
        return bool(re.fullmatch(r"[A-Za-z0-9](?:[A-Za-z0-9.-]*[A-Za-z0-9])?",valor))

def nome_valido(valor):
    return valor != "NGS_CRED_BANCO" and bool(re.fullmatch(r"NGS_CRED_[A-Z0-9_]{1,80}",valor))

def validar_arvore(raiz):
    if raiz.is_symlink() or getattr(raiz.stat(),"st_file_attributes",0)&getattr(stat,"FILE_ATTRIBUTE_REPARSE_POINT",0):
        raise ValueError("Publicação não pode ser um link/junção.")
    total=0
    arquivos=[]
    for caminho in raiz.rglob("*"):
        st=caminho.lstat()
        if caminho.is_symlink() or getattr(st,"st_file_attributes",0)&getattr(stat,"FILE_ATTRIBUTE_REPARSE_POINT",0):
            raise ValueError("Publicação contém link/junção.")
        if caminho.is_dir():
            continue
        if not caminho.is_file():
            raise ValueError("Publicação contém arquivo especial.")
        if caminho.suffix.lower() in {".dpapi",".pfx",".p12",".key",".pem",".env",".cred"} or caminho.name.lower() in {
            "plano.json","segredos.json","appsettings.production.json","inventory.json"}:
            raise ValueError("Use pasta de publicação limpa, sem credenciais ou dados.")
        if any(c in str(caminho.relative_to(raiz)) for c in "\r\n"):
            raise ValueError("Nome de arquivo inválido.")
        total+=st.st_size
        arquivos.append(caminho)
        if len(arquivos)>10000 or total>1024**3:
            raise ValueError("Publicação acima de 1 GiB/10 mil arquivos.")
    return arquivos

def principal():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--host",required=True)
    ap.add_argument("--usuario",required=True,help="Administrador SSH autorizado a executar sudo -n (root).")
    ap.add_argument("--porta",type=int,default=22)
    ap.add_argument("--known-hosts",required=True,type=Path,help="Arquivo conhecido com chave do host já verificada.")
    ap.add_argument("--identidade",required=True,type=Path,help="Chave SSH privada local já autorizada (ssh-agent se cifrada).")
    ap.add_argument("--plano",required=True,type=Path)
    ap.add_argument("--publicacao",required=True,type=Path)
    ap.add_argument("--no",required=True)
    ap.add_argument("--alvo",action="append",default=[])
    ap.add_argument("--credencial",action="append",default=[],help="Nome de variável do cofre remoto; pode repetir.")
    ap.add_argument("--executar",action="store_true",help="Sem esta opção apenas valida os arquivos locais.")
    a=ap.parse_args()
    if not destino_valido(a.host) or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_-]{0,63}",a.usuario) or not 1<=a.porta<=65535:
        raise ValueError("SSH host/usuário/porta inválido.")
    if not re.fullmatch(r"[A-Za-z0-9._-]{1,64}",a.no):
        raise ValueError("Nó inválido.")
    if not a.known_hosts.is_file() or not a.identidade.is_file():
        raise ValueError("Informe arquivos de chave e known_hosts existentes.")
    if len(a.alvo)>256 or not all(destino_valido(x) for x in a.alvo) or len(a.credencial)>256 or not all(nome_valido(x) for x in a.credencial):
        raise ValueError("Lista local de alvos/credenciais inválida.")
    if a.plano.stat().st_size>1048576:
        raise ValueError("Plano grande demais.")
    plano=json.loads(a.plano.read_text(encoding="utf-8-sig"))
    if plano.get("central") or plano.get("pop")=="local" or not re.fullmatch(r"[a-z0-9_]{1,40}",plano.get("pop","")) or not plano.get("sensores"):
        raise ValueError("Plano deve ser de POP remoto com sensores.")
    for sensor in plano["sensores"]:
        nome=sensor.get("segredo","")
        if nome and nome!="NGS_CRED_BANCO" and not any(x==nome or x.startswith(nome+"_") for x in a.credencial):
            raise ValueError("Inclua os nomes do cofre exigidos por cada sensor.")
    raiz=a.publicacao.absolute()
    if not (raiz/"Netgatewaysaver.Sonda").is_file():
        raise ValueError("Informe publicação Linux confiável contendo Netgatewaysaver.Sonda (apphost).")
    arquivos=validar_arvore(raiz)
    plano["no"]=a.no
    print(f"{a.host}:{a.porta} / {plano['pop']} / {a.no} · {len(arquivos)} arquivos · {len(a.credencial)} nomes do cofre")
    if not a.executar:
        print("Validação local: nenhuma conexão remota realizada. Use --executar para instalar.")
        return
    ssh=shutil.which("ssh")
    if not ssh:
        raise ValueError("Cliente OpenSSH ausente.")
    if input("Confirme o host/chave e a publicação confiável. Digite INSTALAR: ")!="INSTALAR":
        print("Cancelado.")
        return
    with warnings.catch_warnings():
        warnings.simplefilter("error",getpass.GetPassWarning)
        conexao=getpass.getpass("Conexão PostgreSQL do POP (SSL Mode=VerifyFull): ")
    if not conexao or len(conexao.encode())>8192 or any(c in conexao for c in "\r\n\0"):
        raise ValueError("Conexão inválida; use uma linha.")
    with tempfile.TemporaryDirectory(prefix="ngs-ssh-") as temp:
        temp=Path(temp)
        (temp/"plano.json").write_text(json.dumps(plano,ensure_ascii=False),encoding="utf-8")
        (temp/"nomes.txt").write_text(",".join(sorted(set(a.credencial))),encoding="ascii")
        (temp/"alvos.txt").write_text(",".join(sorted(set(a.alvo))),encoding="ascii")
        pacote=temp/"publicacao.tar"
        with tarfile.open(pacote,"w",format=tarfile.PAX_FORMAT) as tar:
            for f in sorted(arquivos):
                tar.add(f,arcname="publicacao/"+f.relative_to(raiz).as_posix(),recursive=False)
            for nome in ["plano.json","nomes.txt","alvos.txt"]:
                tar.add(temp/nome,arcname=nome,recursive=False)
        digest=hashlib.sha256()
        with pacote.open("rb") as f:
            for b in iter(lambda:f.read(1024*1024),b""):
                digest.update(b)
        instalador=Path(__file__).with_name("instalar-sonda-systemd.sh").read_text(encoding="utf-8")


        comando="sudo -n -- /bin/bash -c "+shlex.quote(instalador)+" -- "+digest.hexdigest()+" "+plano["pop"]
        args=[ssh,"-F","none","-T","-p",str(a.porta),"-i",str(a.identidade.absolute()),"-o","BatchMode=yes",
              "-o","IdentitiesOnly=yes","-o","PasswordAuthentication=no","-o","KbdInteractiveAuthentication=no",
              "-o","StrictHostKeyChecking=yes","-o",f'UserKnownHostsFile="{a.known_hosts.absolute().as_posix()}"',
              "-o","GlobalKnownHostsFile=none","-o","ClearAllForwardings=yes","-o","ForwardAgent=no",
              "-o","ConnectTimeout=15",a.usuario+"@"+a.host,comando]
        with subprocess.Popen(args,stdin=subprocess.PIPE) as proc:
            try:
                proc.stdin.write((conexao+"\n").encode("utf-8"))
                conexao=None
                with pacote.open("rb") as f:
                    shutil.copyfileobj(f,proc.stdin,1024*1024)
                proc.stdin.close()
            except BaseException:
                proc.kill()
                proc.wait()
                raise
            if proc.wait()!=0:
                raise RuntimeError("Provisionamento remoto não confirmado. Consulte a saída SSH.")
    print("Serviço instalado. Confirme o sinal do nó, publique os envelopes e valide as medições.")

if __name__=="__main__":
    try:
        principal()
    except (ValueError,OSError,RuntimeError,getpass.GetPassWarning) as e:
        raise SystemExit(str(e))
