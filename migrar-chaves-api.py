import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import sys

def objeto_unico(pares):
    objeto = {}
    for chave, valor in pares:
        if chave in objeto:
            raise ValueError()
        objeto[chave] = valor
    return objeto

def hexadecimal(valor):
    return isinstance(valor, str) and re.fullmatch(r"[0-9A-Fa-f]{64}", valor) is not None

def identificador(valor, limite):
    return isinstance(valor, str) and re.fullmatch(r"[A-Za-z0-9._-]{1," + str(limite) + "}", valor) is not None

def converter(registros, painel):
    if not isinstance(registros, list) or not 1 <= len(registros) <= 256:
        raise ValueError()
    resultado, ids, hashes = [], set(), set()
    permitidos = {"id", "ate", "token", "tokenHash"} | (set() if painel else {"perfil", "pop", "sensor"})
    for item in registros:
        if not isinstance(item, dict) or set(item) - permitidos:
            raise ValueError()
        ident, ate = item.get("id"), item.get("ate")
        if not identificador(ident, 80) or ident.lower() in ids or not isinstance(ate, str):
            raise ValueError()
        instante = datetime.datetime.fromisoformat(ate.replace("Z", "+00:00"))
        if instante.tzinfo is None or abs(instante.utcoffset()) > datetime.timedelta(hours=14):
            raise ValueError()
        if hexadecimal(item.get("token")) and item.get("tokenHash") is None:
            hash_token = hashlib.sha256(item["token"].encode("ascii")).hexdigest().upper()
        elif hexadecimal(item.get("tokenHash")) and item.get("token") is None:
            hash_token = item["tokenHash"].upper()
        else:
            raise ValueError()
        if hash_token in hashes:
            raise ValueError()
        ids.add(ident.lower())
        hashes.add(hash_token)
        novo = {"id": ident, "ate": instante.isoformat(), "tokenHash": hash_token}
        if not painel:
            perfil, pop, sensor = item.get("perfil"), item.get("pop"), item.get("sensor")
            if perfil not in ("leitura", "operacao", "administracao", "entrada"):
                raise ValueError()
            if pop is not None and not isinstance(pop, str):
                raise ValueError()
            if pop is not None and not re.fullmatch(r"[a-z0-9_]{1,40}", pop):
                raise ValueError()
            if sensor is not None and (pop is None or not identificador(sensor, 96)):
                raise ValueError()
            if perfil == "entrada" and (pop is None or sensor is None):
                raise ValueError()
            novo["perfil"] = perfil
            if pop is not None:
                novo["pop"] = pop
            if sensor is not None:
                novo["sensor"] = sensor
        resultado.append(novo)
    return resultado

def principal():
    parser = argparse.ArgumentParser(description="Converter arquivo privado de chaves para hashes SHA-256, sem imprimir credenciais.")
    parser.add_argument("tipo", choices=("api", "painel"))
    parser.add_argument("origem", type=Path)
    parser.add_argument("destino", type=Path)
    args = parser.parse_args()
    criado = False
    try:
        limite = 65536 if args.tipo == "painel" else 131072
        with args.origem.open("rb") as entrada:
            dados = entrada.read(limite + 1)
        if len(dados) > limite:
            raise ValueError()
        registros = json.loads(dados.decode("utf-8-sig"), object_pairs_hook=objeto_unico)
        convertido = converter(registros, args.tipo == "painel")
        saida = (json.dumps(convertido, ensure_ascii=True, indent=2) + "\n").encode()
        if len(saida) > limite:
            raise ValueError()
        descritor = os.open(args.destino, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
        criado = True
        with os.fdopen(descritor, "wb") as arquivo:
            arquivo.write(saida)
        print("Migração concluída. Confira as permissões do novo arquivo e retire o legado de uso.")
        return 0
    except (ValueError, TypeError, OSError, UnicodeError, OverflowError):
        if criado:
            try:
                args.destino.unlink()
            except OSError:
                pass
        print("Migração recusada: arquivo inválido, destino existente ou acesso indisponível.", file=sys.stderr)
        return 1

if __name__ == "__main__":
    sys.exit(principal())
