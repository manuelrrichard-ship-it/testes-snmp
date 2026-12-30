import json
import pathlib
import shutil

volume = pathlib.Path(__file__).resolve().parent.anchor
total, usado, livre = shutil.disk_usage(volume)
if total <= 0:
    raise RuntimeError("Volume sem capacidade informada")
print(json.dumps({"canais": {
    "livre": {"valor": livre, "unidade": "bytes"},
    "usado": {"valor": usado, "unidade": "bytes"},
    "total": {"valor": total, "unidade": "bytes"},
    "ocupacao": {"valor": 100.0 * usado / total, "unidade": "%"}
}}, allow_nan=False))
