import asyncio
import datetime as dt
import hmac
import ipaddress
import json
import logging
import math
import sys
from importlib.metadata import version
from pathlib import Path
from urllib.parse import urlsplit

logging.disable(logging.CRITICAL)

DIAGNOSTICOS = {
    "opcua.sessoes": "CurrentSessionCount",
    "opcua.inscricoes": "CurrentSubscriptionCount",
    "opcua.sessoes.rejeitadas": "RejectedSessionCount",
    "opcua.sessoes.seguranca": "SecurityRejectedSessionCount",
    "opcua.sessoes.timeout": "SessionTimeoutCount",
    "opcua.sessoes.abortadas": "SessionAbortCount",
    "opcua.pedidos.rejeitados": "RejectedRequestsCount",
    "opcua.pedidos.seguranca": "SecurityRejectedRequestsCount",
}
CERTIFICADOS = {"opcua.certificado.dias", "opcua.certificado.bits", "opcua.certificado.autoassinado"}
TIPOS = {"opcua.valor", "opcua.estado", "opcua.uptime"} | set(DIAGNOSTICOS) | CERTIFICADOS


class ConfiguracaoInvalida(Exception):
    pass


def texto(obj, campo, limite, vazio=False):
    valor = obj.get(campo)
    if not isinstance(valor, str) or len(valor) > limite or (not vazio and not valor) or any(ord(c) < 32 for c in valor):
        raise ConfiguracaoInvalida()
    return valor


def arquivo(obj, campo):
    caminho = Path(texto(obj, campo, 1024))
    if not caminho.is_absolute() or str(caminho).startswith("\\\\"):
        raise ConfiguracaoInvalida()
    if not caminho.is_file() or not 1 <= caminho.stat().st_size <= 65536:
        raise ConfiguracaoInvalida()
    return caminho


def instante_utc(valor):
    if not isinstance(valor, dt.datetime):
        raise ValueError()
    return valor.replace(tzinfo=dt.timezone.utc) if valor.tzinfo is None else valor.astimezone(dt.timezone.utc)


def numero(valor):
    if isinstance(valor, bool):
        return int(valor)
    if isinstance(valor, (int, float)) and math.isfinite(valor) and (not isinstance(valor, int) or abs(valor) <= 2**53):
        return valor
    raise ValueError()


async def consultar(pedido):
    if version("asyncua") != "3.0.0":
        raise ConfiguracaoInvalida()
    from asyncua import Client, ua
    from asyncua.crypto.security_policies import SecurityPolicyBasic256Sha256
    from cryptography import x509
    from cryptography.hazmat.primitives import hashes
    from cryptography.hazmat.primitives.asymmetric import rsa

    if not isinstance(pedido, dict):
        raise ConfiguracaoInvalida()
    tipo = texto(pedido, "tipo", 64)
    alvo = texto(pedido, "alvo", 253)
    campo = texto(pedido, "campo", 256, True)
    porta = pedido.get("porta")
    cfg = pedido.get("config")
    if tipo not in TIPOS or type(porta) is not int or not 1 <= porta <= 65535 or not isinstance(cfg, dict):
        raise ConfiguracaoInvalida()
    if texto(cfg, "host", 253).casefold() != alvo.casefold() or cfg.get("porta") != porta:
        raise ConfiguracaoInvalida()
    endpoint = texto(cfg, "endpoint", 1024)
    uri = urlsplit(endpoint)
    if uri.scheme != "opc.tcp" or uri.hostname is None or uri.hostname.casefold() != alvo.casefold() or uri.port != porta or uri.username is not None or uri.password is not None or uri.query or uri.fragment:
        raise ConfiguracaoInvalida()
    nos = cfg.get("nos", [])
    if not isinstance(nos, list) or len(nos) > 128 or any(not isinstance(n, str) or not n or len(n) > 256 for n in nos):
        raise ConfiguracaoInvalida()
    if tipo == "opcua.valor":
        if campo not in nos:
            raise ConfiguracaoInvalida()
        try:
            nodeid = ua.NodeId.from_string(campo)
        except Exception:
            raise ConfiguracaoInvalida() from None
    elif campo:
        raise ConfiguracaoInvalida()
    servidor_uri = texto(cfg, "uriServidor", 512)
    cliente_uri = texto(cfg, "uriCliente", 512)
    chave = arquivo(cfg, "chaveCliente")
    cert_cliente = arquivo(cfg, "certificadoCliente")
    cert_servidor = arquivo(cfg, "certificadoServidor")
    try:
        cert = x509.load_der_x509_certificate(cert_servidor.read_bytes())
        cert_local = x509.load_der_x509_certificate(cert_cliente.read_bytes())
        esperado = bytes.fromhex(texto(cfg, "sha256Servidor", 64))
        if len(esperado) != 32 or not hmac.compare_digest(cert.fingerprint(hashes.SHA256()), esperado):
            raise ConfiguracaoInvalida()
        agora = dt.datetime.now(dt.timezone.utc)
        san = cert.extensions.get_extension_for_class(x509.SubjectAlternativeName).value
        san_cliente = cert_local.extensions.get_extension_for_class(x509.SubjectAlternativeName).value
        if servidor_uri not in san.get_values_for_type(x509.UniformResourceIdentifier) or cliente_uri not in san_cliente.get_values_for_type(x509.UniformResourceIdentifier):
            raise ConfiguracaoInvalida()
        for certificado in (cert, cert_local):
            if not isinstance(certificado.public_key(), rsa.RSAPublicKey) or certificado.public_key().key_size < 2048:
                raise ConfiguracaoInvalida()
            if certificado.signature_hash_algorithm is None or certificado.signature_hash_algorithm.name not in {"sha256", "sha384", "sha512"}:
                raise ConfiguracaoInvalida()
            if not certificado.not_valid_before_utc <= agora <= certificado.not_valid_after_utc:
                raise ConfiguracaoInvalida()
        try:
            ip = ipaddress.ip_address(alvo)
        except ValueError:
            host_ok = alvo.casefold() in {x.casefold() for x in san.get_values_for_type(x509.DNSName)}
        else:
            host_ok = ip in san.get_values_for_type(x509.IPAddress)
        if not host_ok:
            raise ConfiguracaoInvalida()
    except Exception:
        raise ConfiguracaoInvalida() from None

    usuario = texto(cfg, "usuario", 256, True)
    senha = texto(cfg, "senha", 1024, True)
    senha_chave = texto(cfg, "senhaChave", 1024, True) if "senhaChave" in cfg else ""
    if bool(usuario) != bool(senha):
        raise ConfiguracaoInvalida()
    cliente = Client(endpoint, timeout=7)
    cliente.application_uri = cliente_uri
    if usuario:
        cliente.set_user(usuario)
        cliente.set_password(senha)
    validado = False

    async def validar_servidor(certificado, descricao):
        nonlocal validado
        if not hmac.compare_digest(certificado.fingerprint(hashes.SHA256()), esperado) or descricao.ApplicationUri != servidor_uri:
            raise ua.UaStatusCodeError(ua.StatusCodes.BadCertificateUntrusted)
        validado = True

    cliente.certificate_validator = validar_servidor
    await cliente.set_security(
        SecurityPolicyBasic256Sha256,
        certificate=cert_cliente,
        private_key=chave,
        private_key_password=senha_chave or None,
        server_certificate=cert_servidor,
        mode=ua.MessageSecurityMode.SignAndEncrypt,
    )
    await cliente.connect(auto_reconnect=False)
    try:
        if not validado:
            raise ConfiguracaoInvalida()

        async def ler(no):
            dv = await cliente.get_node(no).read_data_value()
            if dv.StatusCode is None or not dv.StatusCode.is_good() or dv.Value is None:
                raise ValueError()
            return dv.Value.Value

        def padrao(nome):
            return ua.NodeId(getattr(ua.ObjectIds, nome))

        if tipo == "opcua.valor":
            return numero(await ler(nodeid)), ""
        if tipo == "opcua.estado":
            estado = await ler(padrao("Server_ServerStatus_State"))
            if not isinstance(estado, int) or isinstance(estado, bool) or estado not in range(0, 8):
                raise ValueError()
            return estado, "estado"
        if tipo == "opcua.uptime":
            atual = instante_utc(await ler(padrao("Server_ServerStatus_CurrentTime")))
            inicio = instante_utc(await ler(padrao("Server_ServerStatus_StartTime")))
            diferenca = (atual - inicio).total_seconds()
            if diferenca < 0:
                raise ValueError()
            return diferenca, "s"
        if tipo in DIAGNOSTICOS:
            if await ler(padrao("Server_ServerDiagnostics_EnabledFlag")) is not True:
                raise ValueError()
            valor = await ler(padrao("Server_ServerDiagnostics_ServerDiagnosticsSummary_" + DIAGNOSTICOS[tipo]))
            if not isinstance(valor, int) or isinstance(valor, bool) or not 0 <= valor <= 4294967295:
                raise ValueError()
            return valor, "contagem"
        if tipo == "opcua.certificado.dias":
            return (cert.not_valid_after_utc - dt.datetime.now(dt.timezone.utc)).total_seconds() / 86400, "dias"
        if tipo == "opcua.certificado.bits":
            return cert.public_key().key_size, "bits"
        if tipo == "opcua.certificado.autoassinado":
            if cert.issuer != cert.subject:
                return 0, "estado"
            cert.verify_directly_issued_by(cert)
            return 1, "estado"
        raise ConfiguracaoInvalida()
    finally:
        await cliente.disconnect()


def principal():
    dados = sys.stdin.buffer.read(65537)
    if not 1 <= len(dados) <= 65536:
        return 2
    try:
        pedido = json.loads(dados)
        valor, unidade = asyncio.run(asyncio.wait_for(consultar(pedido), timeout=23))
        print(json.dumps({"valor": numero(valor), "unidade": unidade}, allow_nan=False, separators=(",", ":")))
        return 0
    except (ConfiguracaoInvalida, ImportError, ValueError, FileNotFoundError):
        return 2
    except Exception:
        return 3


if __name__ == "__main__":
    sys.exit(principal())
