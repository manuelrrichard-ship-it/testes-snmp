import pathlib
import re
import sys
import zipfile
import xml.etree.ElementTree as ET

REGRAS = {
    "chave privada PEM": r"-----BEGIN (?:RSA |EC |DSA |OPENSSH |ENCRYPTED )?PRIVATE KEY-----\s+[A-Za-z0-9+/]{40,}",
    "credencial AWS": r"\b(?:AKIA|ASIA)[A-Z0-9]{16}\b",
    "token GitHub": r"\b(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{60,})\b",
    "token Slack": r"\bxox[baprs]-[A-Za-z0-9-]{20,}\b",
    "token JWT": r"\beyJ[A-Za-z0-9_-]{12,}\.[A-Za-z0-9_-]{16,}\.[A-Za-z0-9_-]{16,}\b",
    "chave de API Google": r"\bAIza[A-Za-z0-9_-]{35}\b",
    "chave hex literal": r"""(?i)\b(?:token|tokenHash|api[_-]?key|chaveApi|NGS_PAINEL_TOKEN)\s*["']?\s*[:=]\s*["'][a-f0-9]{64}["']""",
    "segredo literal de conexão": r"""(?i)\b(?:password|pwd)=[^;\s"'$<>}{\x60]{12,};""",
}
EXTENSOES = {".cs", ".js", ".css", ".xaml", ".axaml", ".html", ".xml", ".json", ".csproj",
              ".props", ".targets", ".ps1", ".py", ".sh", ".sql", ".md", ".txt", ".yml",
              ".yaml", ".slnx", ".cmd", ".ini", ".conf", ".webmanifest", ".toml", ".plist"}
PRIVADOS = {".pfx", ".p12", ".p8", ".pem", ".key", ".dpapi", ".snk", ".env"}
IGNORADOS = {".git", "bin", "obj", ".vs", "node_modules", "__pycache__", "TestResults"}

def verificar(raiz):
    problemas, total = [], 0
    for arquivo in sorted(raiz.rglob("*")):
        if not arquivo.is_file() or any(p in IGNORADOS for p in arquivo.relative_to(raiz).parts):
            continue
        nome = arquivo.relative_to(raiz).as_posix()
        if arquivo.suffix.lower() in PRIVADOS or arquivo.name in {"users.dat", "google-services.json", "push-destinos.json", "credenciais.json", "secrets.json", "chaves-api.json", "chaves-painel.json", "chaves-legado.json"} or arquivo.name.startswith("firebase-adminsdk"):
            problemas.append((nome, "material local de credenciais"))
            continue
        if arquivo.name == pathlib.Path(__file__).name:
            continue
        if arquivo.suffix.lower() == ".docx":
            with zipfile.ZipFile(arquivo) as documento:
                conteudo = "\n".join("".join(ET.fromstring(documento.read(m)).itertext()) for m in documento.namelist()
                                     if m.startswith("word/") and m.endswith(".xml"))
        elif arquivo.suffix.lower() in EXTENSOES:
            conteudo = arquivo.read_text(encoding="utf-8-sig", errors="replace")
        else:
            continue
        total += 1
        for regra, padrao in REGRAS.items():
            if re.search(padrao, conteudo):
                problemas.append((nome, regra))
    return total, problemas

def principal():
    total, problemas = verificar(pathlib.Path(__file__).resolve().parent)
    print(f"Arquivos textuais e documentos verificados: {total}.")
    for arquivo, regra in problemas:
        print(f"{arquivo}: {regra} (valor omitido)")
    return 1 if problemas else 0

if __name__ == "__main__":
    sys.exit(principal())
