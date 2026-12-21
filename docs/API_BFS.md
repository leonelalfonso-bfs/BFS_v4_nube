# API de BFS 4.0 (v1)

Integración entre el Sistema de Pesaje BFS 4.0 y el sistema de un cliente. Hay dos formas, que se pueden usar juntas:

1. **Envío automático (recomendado).** Cada vez que se cierra una pesada, BFS hace un `POST` con el JSON de la pesada a la URL que indique el cliente. No hay que consultar nada.
2. **Consulta.** El sistema del cliente pide las pesadas cuando quiere (`GET`) con su API key. Sirve para cargar las anteriores o para controlar que no falte ninguna.

Las dos usan el mismo formato de pesada (ver [La pesada](#la-pesada)).

## 1. Envío automático

BFS manda un `POST` a la URL del cliente:

```
POST https://sistema-del-cliente/pesajes
Content-Type: application/json
X-Api-Key: <la clave que nos indique el cliente>
X-Bfs-Evento: pesada.cerrada
X-Bfs-Envio-Id: 551bae5a-b4bd-4e2d-ae97-c6e7210ddd97
```

- **Autenticación:** BFS manda la clave que indique el cliente en el header que indique. Por defecto es `X-Api-Key`. Si prefieren `Authorization: Bearer <token>`, se configura así.
- **Qué responder:** cualquier `2xx` (por ejemplo `200` o `204`) indica que la recibieron. `409` también cuenta como recibido; sirve para avisar "ya la tenía".
- **Si el sistema no responde o responde `5xx`:** BFS reintenta solo al minuto, a los 2 y a los 4 minutos, y después cada 5 minutos hasta que la reciba. Si se corta internet en la planta, las pesadas quedan en cola y salen cuando vuelve.
- **Si responde `400`, `401`, `403`, `404` o `422`:** BFS lo marca como rechazado y no reintenta solo. El operador de BFS lo ve en Configuración → API y puede reintentarlo o descartarlo.
- **Orden:** los envíos de una misma pesada salen en orden. Por ejemplo, una corrección no llega antes que el cierre.
- **Duplicados:** puede llegar dos veces el mismo envío, por ejemplo si la respuesta se cortó. `id_envio` es único por envío, así que si ya lo procesaron, respondan `200` o `409`. `pesada.id` identifica la pesada.
- **Plazo:** BFS espera la respuesta hasta 15 segundos.

### Eventos

| `evento` | Cuándo |
|---|---|
| `pesada.cerrada` | Se terminó la pesada: tiene bruto, tara y neto. **Es el principal.** |
| `pesada.corregida` | Se corrigieron datos de una pesada cerrada, por ejemplo la patente, el remito o el cliente. Los pesos no se corrigen. Llega la pesada entera con los datos nuevos. |
| `pesada.anulada` | Se anuló. Llega con `estado: "anulada"` y el motivo en `anulacion`. |
| `pesada.entrada` | Solo si se pide: el camión entró y se pesó la primera vez, todavía sin salida. |
| `prueba` | El botón "Probar envío" de BFS. Es una pesada ficticia; pueden ignorarla. |

### Ejemplo de envío (pesada cerrada, datos ficticios)

```json
{
  "evento": "pesada.cerrada",
  "id_envio": "551bae5a-b4bd-4e2d-ae97-c6e7210ddd97",
  "fecha_evento": "2026-12-21T10:54:24-03:00",
  "pesada": {
    "id": "ffed3edb-349f-4b8c-b7d5-d8cf530fbe1f",
    "ticket": "01-000123",
    "estado": "cerrada",
    "modo": "normal",
    "tipo": "INGRESO",
    "empresa": { "nombre": "Acopio Ejemplo S.A.", "cuit": "30-12345678-9" },
    "unidad": "kg",
    "entrada": { "fecha": "2026-12-21T10:12:05-03:00", "peso": 45320, "balanza": "Balanza 1", "manual": false, "operador": "operador1" },
    "salida":  { "fecha": "2026-12-21T10:54:24-03:00", "peso": 15180, "balanza": "Balanza 1", "manual": false, "operador": "operador1" },
    "bruto": 45320,
    "tara": 15180,
    "tara_pallets": 0,
    "neto": 30140,
    "patente_chasis": "AB123CD",
    "patente_acoplado": "AC456EF",
    "remito": "0001-00012345",
    "conductor": "Juan Pérez",
    "tipo_documento": "DNI",
    "documento": "20123456",
    "nacionalidad": "Argentina",
    "cliente": "Productor Ejemplo",
    "transporte": "Transportes del Sur",
    "producto": "Maíz",
    "procedencia": "Campo La Esperanza",
    "destino": null,
    "finca": null,
    "observaciones": null,
    "anulacion": null,
    "modificada_en": "2026-12-21T10:54:24-03:00"
  }
}
```

Respuesta esperada: `200 OK`, con cualquier cuerpo o sin cuerpo.

## 2. Consulta (API key)

Se consulta directamente a la balanza (BFS 4.0 en la PC de la planta, o el ambiente de prueba).

- **Autenticación:** header `X-Api-Key: bfs_...`. La clave la genera BFS en Configuración → API y se muestra una sola vez. Si se genera otra, la anterior deja de funcionar.
- **Solo lectura.** Las respuestas son JSON.

| Método y ruta | Qué devuelve |
|---|---|
| `GET /api/v1/ping` | `{ "ok": true, "version": "4.0.41", "hora": "..." }`: sirve para probar la clave. |
| `GET /api/v1/pesadas` | Lista paginada de pesadas (por defecto, solo las cerradas). |
| `GET /api/v1/pesadas/{id}` | Una pesada por su `id`. |

Filtros de `GET /api/v1/pesadas`, todos opcionales:

| Parámetro | Ejemplo | |
|---|---|---|
| `estado` | `cerrada` (por defecto), `pendiente`, `anulada`, `todas` | |
| `desde`, `hasta` | `2026-12-01` o `2026-12-01T06:00:00-03:00` | Por fecha de cierre (o de entrada, si no cerró). |
| `modificadas_desde` | `2026-12-21T10:00:00-03:00` | Todo lo que cambió después de ese momento: cierres, correcciones y anulaciones. Viene ordenado por `modificada_en`; para sincronizar, guarden el último `modificada_en` recibido. |
| `patente` | `AB123CD` | Chasis o acoplado, sin importar espacios ni mayúsculas. |
| `remito` | `0001-00012345` | |
| `ticket` | `01-000123` | |
| `limite`, `pagina` | `100`, `1` | Hasta 500 por página. |

Ejemplo:

```
GET https://pruebas-pesaje.fullservicebalanzas.com.ar/api/v1/pesadas?desde=2026-12-21&limite=50
X-Api-Key: bfs_...
```

```json
{
  "total": 1,
  "pagina": 1,
  "limite": 50,
  "pesadas": [ { "id": "ffed3edb-349f-4b8c-b7d5-d8cf530fbe1f", "ticket": "01-000123", "estado": "cerrada", "...": "igual que en el envío" } ]
}
```

Errores: `401` (falta la clave o no es válida), `403` (la consulta está apagada en esa balanza), `400` (filtro inválido, con `{ "error": "..." }`), `404` (no existe la pesada).

## La pesada

| Campo | Tipo | |
|---|---|---|
| `id` | texto (UUID) | Identificador único de la pesada. No cambia nunca. |
| `ticket` | texto | Número de ticket impreso. Puede repetirse entre empresas de una misma planta. |
| `estado` | `cerrada`, `pendiente`, `anulada` | `pendiente` = entró y todavía no salió. |
| `modo` | `normal`, `tara_conocida`, `campana`, `control_ejes` | `tara_conocida` y `campana` tienen una sola pasada; la tara es la guardada del vehículo. |
| `tipo` | `INGRESO`, `EGRESO` | |
| `empresa` | `{ nombre, cuit }` | La empresa de la planta que hizo la pesada. |
| `unidad` | `kg` | Todos los pesos son enteros en kilogramos. |
| `entrada`, `salida` | `{ fecha, peso, balanza, manual, operador }` | `salida` es `null` mientras la pesada está pendiente. `manual: true` = peso cargado a mano. |
| `bruto`, `tara`, `neto` | entero (kg) | `neto` = `bruto` − `tara` − `tara_pallets`. Son `null` mientras está pendiente. |
| `tara_pallets` | entero (kg) | Descuento por pallets (0 si no se usa). |
| `patente_chasis` | texto | Patente del camión, sin espacios. |
| `patente_acoplado` | texto o `null` | |
| `remito` | texto o `null` | Número de remito o comprobante. |
| `conductor`, `tipo_documento`, `documento`, `nacionalidad` | texto o `null` | |
| `cliente`, `transporte`, `producto`, `procedencia`, `destino`, `finca`, `observaciones` | texto o `null` | Según lo que use cada planta. |
| `anulacion` | `{ fecha, por, motivo }` o `null` | Solo si está anulada. |
| `modificada_en` | fecha | Último cambio de la pesada. |

Fechas: ISO 8601 con zona horaria, en hora de la planta (`2026-12-21T10:54:24-03:00`).

El formato de la v1 no cambia. Si en el futuro hay campos nuevos, se agregan sin quitar ni renombrar los existentes, así que conviene ignorar los campos que no conozcan.

## Ambiente de prueba en el VPS

Es una balanza BFS 4.0 de prueba, con balanza simulada y datos ficticios, en `https://pruebas-pesaje.fullservicebalanzas.com.ar`. Corre en su propio contenedor, aparte de la nube y de Leal Control.

1. **DNS en Donweb:** registro **A** `pruebas-pesaje` → la IP del VPS.
2. **Actualizar el código y levantar** (en el VPS):
   ```bash
   cd /opt/bfs-nube && sudo git pull
   cd deploy/pruebas && sudo docker compose up -d --build
   curl -s http://127.0.0.1:8090/api/health      # {"status":"ok",...,"modo":"Nodo"}
   ```
   Arma su propia imagen (`bfs-pruebas`): la nube no se toca, sigue con la versión que tiene hasta que se la actualice a propósito.
3. **Cambiar la clave de fábrica de `admin`** antes de publicarlo. La pide por teclado y no queda en el historial:
   ```bash
   sudo bash /opt/bfs-nube/deploy/pruebas/cambiar-clave.sh
   ```
4. **Nginx y HTTPS:**
   ```bash
   sudo cp /opt/bfs-nube/deploy/pruebas/nginx-pruebas.conf /etc/nginx/sites-available/pesaje-pruebas
   sudo ln -s /etc/nginx/sites-available/pesaje-pruebas /etc/nginx/sites-enabled/pesaje-pruebas
   sudo nginx -t && sudo systemctl reload nginx
   sudo certbot --nginx -d pruebas-pesaje.fullservicebalanzas.com.ar
   ```
5. **Configurar**, entrando con `admin`:
   - Planta → la empresa de prueba.
   - Usuarios → un usuario operador para el cliente, si va a pesar él.
   - Configuración → API:
     - la URL del sistema del cliente y su clave;
     - "Probar envío";
     - "Generar clave nueva" para la consulta, que se le pasa al cliente por un medio seguro, no por mail.
6. Para pesar, la balanza simulada da un peso que cambia solo. También se puede cargar el peso a mano.

Para borrarlo: `cd /opt/bfs-nube/deploy/pruebas && sudo docker compose down -v`, y sacar el sitio de Nginx.
