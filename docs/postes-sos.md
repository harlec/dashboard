# Postes SOS — heartbeat por SMS + verificación por llamada

Cada poste SOS manda un SMS periódico ("estoy vivo"). Un **celular Android dedicado** (la APK) recibe esos SMS y los reenvía a
Sigma por HTTP GET. Si un poste lleva mucho sin SMS, el mismo celular lo **llama**: si la llamada se conecta ≥ 5 s el poste
está vivo aunque el SMS se haya perdido.

Pantalla: **Operación → Postes SOS** (`/postes-sos`). Admin y TI pueden agregar postes y editar teléfonos.
Los postes se muestran en orden de número: verde = operativo por SMS, amarillo = responde llamada, rojo = sin comunicación,
naranja = no confirmado (posible buzón), gris = por verificar. Cada estado lleva también icono y texto.
Los deshabilitados no se muestran ni se llaman; se habilitan en **Admin → Configuración → Postes SOS**.

## Variables y parámetros

| Dónde | Nombre | Qué es |
|---|---|---|
| `.env` (opcional) | `POSTES_SOS_DURACION_MAX_SEG`, `POSTES_SOS_HORAS_NO_CONFIRMADO` | Cambian `DuracionMaxPosteSeg` (7) y `HorasNoConfirmadoARojo` (6) sin recompilar. |
| `.env` del servidor (fuera de git) | `POSTES_SOS_TOKEN` | Token que manda la APK. Generar uno largo: `openssl rand -hex 32`. Sin valor, los 3 endpoints responden 403. |
| `docker-compose*.yml` | `PostesSos__ApiToken: ${POSTES_SOS_TOKEN:-}` | Lo entrega al backend como `PostesSos:ApiToken`. |
| `appsettings.json` → `PostesSos` | `UmbralSinSmsMin=90`, `MaxIntentos=2`, `ReintentoFalloMin=5`, `RecheckFalloMin=30`, `RecheckOkMin=60`, `DuracionMinOkSeg=5`, `DuracionMaxPosteSeg=7`, `HorasNoConfirmadoARojo=6`, `MaxPorCiclo=8` | Tiempos de la lógica de estado. `UmbralSinSmsMin` debe ser mayor que el periodo real del heartbeat del módulo (hoy cada 60 min). |

## Endpoints para la APK (todos GET, con token)

El token va en `?k=TOKEN` (o en el header `X-Api-Key`). Sin token o con token incorrecto: `403`.

| Ruta | Parámetros | Respuesta |
|---|---|---|
| `/api/postes-sos/heartbeat` | `mensaje`, `sender` | `200 {"success":true,"poste":"22","senal":"25","bateria":"13.7","fecha":"…"}` · `400` faltan parámetros · `404` poste no existe · `422` no se pudo extraer el número de poste |
| `/api/postes-sos/llamadas-pendientes` | — | `200 {"postes":[{"poste":"22","numero":"987654321"}]}` (máx. 8, últimos 9 dígitos) |
| `/api/postes-sos/llamadas-resultado` | `poste`, `dur` (segundos conectado, 0 = no contestó) | `200 {"success":true,"poste":"22","ok":1}` · `400` · `404` |

URL completa para pegar en la APK (cambiar host y token):

```
Base:        http://<host-de-sigma>:8090
Heartbeat:   /api/postes-sos/heartbeat
Pendientes:  /api/postes-sos/llamadas-pendientes
Resultado:   /api/postes-sos/llamadas-resultado
Token (k):   <POSTES_SOS_TOKEN>
```

`heartbeat` recibe tanto el reporte periódico como el mensaje que arma la APK tras consultar al poste por SMS. Las líneas
`BatMax`/`BatMin` son opcionales: de ellas se guarda solo el voltaje (la fecha y hora quedan en el texto del último SMS) y,
si no vienen, `BatMax`/`BatMin` quedan nulos. Los voltajes admiten punto o coma decimal.

El poste se identifica por el `Poste: NN` del texto del SMS, que debe existir en Postes SOS (la migración da de alta del 1 al 49).

## Cómo llega el celular a Sigma

El frontend (nginx) se publica en el puerto **8090** del servidor y reenvía `/api/` al backend; el backend no se publica.
El celular usa **red móvil**, así que el servidor debe ser alcanzable desde Internet (NAT/publicación del 8090 hacia afuera, o el
dominio que tengan detrás de Traefik apuntando a este contenedor). Eso es infraestructura y no se cambió. Conviene HTTPS: el
token viaja en la URL.

nginx tiene un `location` propio para estas 3 rutas con `access_log off` para que el token no quede escrito en disco. El
backend no registra URLs ni el token. Ojo con el `error_log` de nginx: en un error de proxy escribe la petición completa.

## Lógica de estado

`sinSms` = minutos desde el último SMS; `desde` = minutos desde la última llamada.

- **ACTIVO**: `sinSms ≤ UmbralSinSmsMin`.
- **VERIFICANDO**: pasó el umbral y no hay llamada, o la llamada es anterior al último SMS, o está en reintentos.
- **ACTIVO_SIN_SMS** ("Responde llamada"): la última llamada duró entre `DuracionMinOkSeg` y `DuracionMaxPosteSeg` (5–7 s), hace menos de `RecheckOkMin + 15` min. Son los "SMS perdidos": la red GSM falló, el poste no.
- **NO_CONFIRMADO** ("posible buzón"): la última llamada duró más de `DuracionMaxPosteSeg` (≥ 8 s).
- Tras más de `HorasNoConfirmadoARojo` desde la primera llamada larga, sin ningún SMS ni llamada en el rango 5–7 s, pasa a **SIN_COMUNICACION** "(probable)". Las llamadas fallidas intermedias no reinician ese reloj. La llamada larga sigue respondiendo `ok:1` a la APK y se repite cada `RecheckOkMin`.
- **SIN_COMUNICACION**: ≥ `MaxIntentos` llamadas seguidas sin respuesta, la última hace menos de `RecheckFalloMin + 15` min.

Un SMS nuevo pone los fallos seguidos en 0 y borra la racha de buzón. Las reglas están en `Services/PostesSosReglas.cs` y probadas en `PostesSosTests.cs`.

### Perfil de respuesta y "vivo sin SMS" (dic-2026)

El historial de llamadas mostró que **no todos los postes contestan igual**: unos lo hacen en 5–7 s ("rápidos") y otros en
8–9 s ("lentos"), igual que el buzón del operador de un poste caído. Por eso la duración sola no basta. Cada vez que se
evalúa un poste se calcula su perfil con sus últimas `LlamadasPerfil` (20) llamadas contestadas de los últimos 30 días
(mínimo `MinLlamadasPerfil` = 5; con menos se usa la regla general):

- **VIVO_SIN_SMS** ("Vivo sin SMS", violeta): contesta en el rango del poste (≤ `DuracionMaxPosteSeg`) pero lleva más de
  `HorasSinSmsAviso` (24 h) sin SMS, o nunca mandó uno. El poste está vivo; hay que revisar el chip, el plan o el módulo.
  Cuenta como operativo para el porcentaje.
- **Poste lento** (ya mandó SMS alguna vez y menos de la mitad de sus llamadas son ≤ 7 s): mientras no pasen 24 h sin SMS,
  su llamada larga contestada cuenta como **ACTIVO_SIN_SMS** y no como "posible buzón". Pasadas las 24 h ya no se puede
  distinguir de un buzón y sigue la regla general (puede quedar en rojo "probable").
- **Menos llamadas a lo ya conocido**: un poste "vivo sin SMS" se vuelve a llamar cada `RecheckVivoSinSmsMin` (180 min) y
  uno sin comunicación con más de 24 h sin SMS cada `RecheckCaidoMin` (360 min). Los estados se mantienen entre llamadas.
- Cada SMS que llega se guarda en `PosteSosSms` (fecha, remitente, señal, batería, BatMin/BatMax) para medir SMS perdidos y
  la tendencia de batería (`migration_postes_sos_historial.sql`).

## Despliegue

1. `sqlserver/migration_postes_sos.sql` (crea `PosteSos`, `PosteSosLlamada` y los postes 1–49; si la tabla ya existía, le agrega `BatMax`/`BatMin`/`NoConfirmadoDesde`). Antes de desplegar el backend. Rollback: `migration_postes_sos_rollback.sql`.
2. Definir `POSTES_SOS_TOKEN` en el `.env` del servidor.
3. Desplegar backend y frontend.

## Probar de punta a punta

```bash
H=http://localhost:8090; K=<POSTES_SOS_TOKEN>

# 1) Un SMS de ejemplo → el poste 22 queda ACTIVO
curl -G "$H/api/postes-sos/heartbeat" --data-urlencode "k=$K" --data-urlencode "sender=+51987654321" \
  --data-urlencode $'mensaje=Reporte Periodico:\nPoste: 22 - AUNOR\nSgn:25\nHab:Si\nBat:13.7v'

# 2) Con el último SMS forzado a hace 3 h (en SQL: UPDATE PosteSos SET UltimoSms = DATEADD(HOUR,-3,GETDATE()) WHERE Numero = 22)
curl "$H/api/postes-sos/llamadas-pendientes?k=$K"          # aparece el 22
curl "$H/api/postes-sos/llamadas-resultado?poste=22&dur=6&k=$K"    # → ACTIVO_SIN_SMS (con dur=9 → NO_CONFIRMADO)

# 3) Sin token → 403
curl -i "$H/api/postes-sos/llamadas-pendientes"
```

Ojo: `GETDATE()` en SQL Server es UTC y las fechas de Sigma son hora de Lima; para forzar tiempos usar `DATEADD(HOUR,-8,GETDATE())`
o editar con la hora de Lima.
