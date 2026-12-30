#!/usr/bin/env python3
import argparse
import datetime as dt
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import stat
import struct
import subprocess
import tempfile

def importar():
    p=Path(__file__).resolve().with_name("atualizador-linux.py")
    spec=importlib.util.spec_from_file_location("atualizador_linux",p)
    m=importlib.util.module_from_spec(spec)
    spec.loader.exec_module(m)
    return m

ngs=importar()

def local(p):
    p=Path(p)
    ngs.exigir(p.is_absolute() and not p.is_symlink() and p.is_file(),"Arquivo local absoluto obrigatório.")
    s=p.stat()
    ngs.exigir(not getattr(s,"st_file_attributes",0)&getattr(stat,"FILE_ATTRIBUTE_REPARSE_POINT",0),"Link ou junção recusado.")
    if os.name=="posix":
        ngs.exigir(not s.st_mode&0o022 and s.st_uid in (0,os.getuid()),"Arquivo de controlador inadequadamente protegido.")
    return p

def bloquear(f):
    if os.name=="nt":
        import msvcrt
        f.seek(0)
        if f.read(1)==b"": f.write(b"0");f.flush()
        f.seek(0)
        msvcrt.locking(f.fileno(),msvcrt.LK_NBLCK,1)
    else:
        import fcntl
        fcntl.flock(f,fcntl.LOCK_EX|fcntl.LOCK_NB)

def principal():
    ap=argparse.ArgumentParser()
    ap.add_argument("--config",type=Path,required=True)
    ap.add_argument("--somente-verificar",action="store_true")
    a=ap.parse_args()
    cfg=ngs.ler_json(local(a.config.absolute()).read_bytes())
    ngs.exigir(set(cfg)=={"ativo","lote","publica","fingerprintSha256","knownHosts","identidade","usuario","porta","hosts"} and
        type(cfg["ativo"]) is bool and type(cfg["porta"]) is int and 1<=cfg["porta"]<=65535 and
        re.fullmatch(r"[A-Za-z_][A-Za-z0-9_-]{0,31}",cfg["usuario"]), "Configuração inválida.")
    if not cfg["ativo"] and not a.somente_verificar:
        return
    hosts=cfg["hosts"]
    ngs.exigir(isinstance(hosts,list) and 1<=len(hosts)<=16 and all(isinstance(x,str) and
        re.fullmatch(r"[A-Za-z0-9](?:[A-Za-z0-9.-]{0,251}[A-Za-z0-9])?",x) for x in hosts) and len({x.lower() for x in hosts})==len(hosts),"Informe até 16 hosts distintos.")
    publica=local(cfg["publica"])
    ngs.exigir(ngs.sha(publica)==cfg["fingerprintSha256"],"Chave pública não corresponde ao hash aprovado.")
    known=local(cfg["knownHosts"])
    identidade=local(cfg["identidade"])
    if os.name=="posix":
        ngs.exigir(not identidade.stat().st_mode&0o077,"Proteja a chave SSH privada.")
    ngs.exigir(not any(c in str(known) for c in '"\r\n'),"Caminho de known_hosts inválido.")
    pasta=Path(cfg["lote"])
    ngs.exigir(pasta.is_absolute() and pasta.is_dir() and not pasta.is_symlink(),"Pasta de lote inválida.")
    mf=local(pasta/"manifesto.json");sig=local(pasta/"manifesto.sig");tar=local(pasta/"publicacao.tar")
    ngs.exigir(mf.stat().st_size<=ngs.MAX_JSON and sig.stat().st_size<=1024 and tar.stat().st_size<=ngs.MAX_TAR,"Lote acima do limite.")

    with tempfile.TemporaryDirectory(prefix="ngs-lote-") as tmp:
        p=Path(tmp)
        mf2=p/"manifesto.json";sig2=p/"manifesto.sig";tar2=p/"publicacao.tar"
        for src,dst in ((mf,mf2),(sig,sig2),(tar,tar2)): shutil.copyfile(src,dst)
        ngs.verificar_assinatura(publica,mf2,sig2)
        m=ngs.ler_json(mf2.read_bytes());ngs.validar_manifesto(m,tar2);ngs.conferir_zip_tar(tar2)
        if a.somente_verificar:
            print("Publicação válida: "+m["versao"]);return
        base=a.config.absolute().parent
        if os.name=="posix":
            s=base.stat()
            ngs.exigir(s.st_uid in (0,os.getuid()) and not s.st_mode&0o077,"Pasta de controlador precisa ser privada.")
        bundle=p/"transferencia.bin"
        mb=mf2.read_bytes();sb=sig2.read_bytes()
        with bundle.open("xb") as f:
            f.write(struct.pack("!IIQ",len(mb),len(sb),tar2.stat().st_size));f.write(mb);f.write(sb)
            with tar2.open("rb") as g:shutil.copyfileobj(g,f)
        e=base/"estado-linux.json"
        with (base/"linux.lock").open("a+b") as lock:
            bloquear(lock)
            if e.exists():
                anterior=ngs.ler_json(local(e).read_bytes())
                ngs.exigir(anterior.get("estado")=="concluido","Lote anterior não confirmado; revisão manual.")
                if ngs.numero_versao(m["versao"])<=ngs.numero_versao(anterior["versao"]):
                    return
            registro={"estado":"executando","versao":m["versao"],"inicio":ngs.agora().isoformat(),"nos":[]}
            ngs.gravar_estado(e,registro)
            try:
                for h in hosts:
                    ngs.exigir(ngs.data(m["expira"])>ngs.agora(),"Manifesto expirou durante o lote.")
                    ssh=["ssh","-F","none","-T","-o","BatchMode=yes","-o","StrictHostKeyChecking=yes",
                        "-o",'UserKnownHostsFile="'+str(known)+'"','-o','GlobalKnownHostsFile=none',
                        "-o","IdentitiesOnly=yes","-o","ForwardAgent=no","-o","ClearAllForwardings=yes",
                        "-o","PermitLocalCommand=no","-o","ConnectTimeout=15","-o","ServerAliveInterval=15","-o","ServerAliveCountMax=3",
                        "-i",str(identidade),"-p",str(cfg["porta"]),cfg["usuario"]+"@"+h,"sudo -n -- /usr/local/sbin/ngs-atualizar-sonda"]
                    with bundle.open("rb") as inp,tempfile.TemporaryFile() as out,tempfile.TemporaryFile() as err:
                        subprocess.run(ssh,stdin=inp,stdout=out,stderr=err,check=True,timeout=2400)
                        out.seek(0);z=ngs.ler_json(out.read(ngs.MAX_JSON+1))
                    ngs.exigir(z.get("estado") in ("ja-atualizado","atualizado") and z.get("versao")==m["versao"] and
                        isinstance(z.get("pop"),str) and isinstance(z.get("no"),str),"Nó não confirmou versão.")
                    registro["nos"].append({"host":h,"pop":z["pop"],"no":z["no"],"estado":z["estado"]})
                    ngs.gravar_estado(e,registro)
                    print(h+": "+z["estado"],flush=True)
                registro["estado"]="concluido"
            except BaseException:
                registro["estado"]="falhou"
                raise
            finally:
                registro["fim"]=ngs.agora().isoformat()
                ngs.gravar_estado(e,registro)

if __name__=="__main__":
    try: principal()
    except (ValueError,OSError,RuntimeError,subprocess.SubprocessError) as e:
        raise SystemExit("Lote recusado/interrompido: "+type(e).__name__)
