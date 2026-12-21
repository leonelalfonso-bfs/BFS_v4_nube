#!/usr/bin/env bash
# Cambia la clave del usuario "admin" (BFS) del ambiente de prueba. Correr ANTES de publicarlo con Nginx:
# la instalación nueva arranca con la clave de fábrica. La clave se escribe acá, no queda en el historial.
#   bash /opt/bfs-nube/deploy/pruebas/cambiar-clave.sh
set -euo pipefail
export BFS_URL="http://127.0.0.1:${PUERTO_PRUEBAS:-8090}"
read -rsp "Clave actual de admin (la de fábrica, si es la primera vez): " BFS_ACTUAL; echo
read -rsp "Clave nueva (8 o más caracteres): " BFS_NUEVA; echo
export BFS_ACTUAL BFS_NUEVA
python3 - <<'PY'
import json, os, urllib.request
url = os.environ["BFS_URL"]
def pedir(metodo, ruta, cuerpo=None, token=None):
    req = urllib.request.Request(url + ruta, method=metodo, data=json.dumps(cuerpo).encode() if cuerpo is not None else None)
    req.add_header("Content-Type", "application/json")
    if token: req.add_header("Authorization", "Bearer " + token)
    with urllib.request.urlopen(req) as r:
        texto = r.read()
        return json.loads(texto) if texto else None
token = pedir("POST", "/api/auth/login", {"email": "admin", "password": os.environ["BFS_ACTUAL"]})["token"]
admin = next(u for u in pedir("GET", "/api/usuarios", token=token) if u["email"] == "admin")
pedir("PUT", f"/api/usuarios/{admin['id']}", {"password": os.environ["BFS_NUEVA"]}, token)
print("Listo: la clave de admin quedó cambiada.")
PY
