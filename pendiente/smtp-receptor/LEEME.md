# Receptor SMTP propio para las cámaras (en pausa, 2026-12-22)

Alternativa a Gmail: las cámaras mandan su correo (CAM_MON_NN / PTE_NOMBRE_NN) a un servidor SMTP nuestro en vez de a
Gmail. Quedó programado y probado localmente, pero **se decidió seguir con Gmail** porque el servidor solo tiene
abiertos el 80 y el 443 desde la IP pública (190.187.104.75 → fen.aunor.pe / waze.aunor.pe), y abrir el 465 requiere
pedírselo a redes.

## Qué hay aquí
- `SmtpReceptor/`: contenedor .NET 8 (librería SmtpServer + MimeKit). Solo recibe (nunca reenvía), exige usuario y
  contraseña sobre TLS (465 SSL / 587 STARTTLS), bloquea por 60 min la IP con 5 contraseñas fallidas, descarta correos
  sin código de cámara y entrega el texto al backend por POST con clave compartida. No tiene acceso a la base de datos.
- `CamarasCorreoController.cs`: va en `backend/AunorApi/Controllers/`. `POST /api/interno/camaras/correo` (header
  `X-Api-Key` = `SMTP_RECEPTOR_KEY`). Usa `CamaraWorkerService.RegistrarCorreoAsync`, que ya está en el backend (es la
  misma función que usa el lector de Gmail).
- `CamarasCorreoSmtpTests.cs`: va en `backend/AunorApi.Tests/`.
- `docker-compose.server.yml.patch`: servicio `smtp-receptor` (puertos 465→2465 y 587→2587, red propia `receptor`
  solo con el backend, solo lectura, sin capacidades) y `SMTP_RECEPTOR_KEY` en el backend.

## Para retomarlo
1. Mover los archivos a su lugar, mover `SmtpReceptor/` a `backend/SmtpReceptor/` y aplicar el patch
   (`git apply pendiente/smtp-receptor/docker-compose.server.yml.patch`).
2. En el `.env` del servidor: `SMTP_RECEPTOR_USUARIO`, `SMTP_RECEPTOR_CLAVE` (12+ caracteres) y `SMTP_RECEPTOR_KEY`
   (`openssl rand -hex 32`). Sin ellos el receptor no arranca.
3. Exponerlo, una de dos:
   - Pedir a redes que reenvíen el 465 (y el 587 si alguna cámara solo hace STARTTLS) de 190.187.104.75 a 10.15.112.132.
   - Sin abrir puertos: correr el receptor en un VPS en la nube y que entregue a
     `https://fen.aunor.pe/api/interno/camaras/correo` por Traefik (443), con allowlist de la IP del VPS.
4. En las cámaras: servidor `fen.aunor.pe`, puerto 465 SSL, el usuario/contraseña del paso 2. Migrar primero una sola.

Pendiente si se retoma: el certificado es autofirmado (reutilizar el de Let's Encrypt de Traefik si alguna cámara lo
valida), y si el receptor se cae las cámaras migradas se ven como caídas (no hay respaldo como en Gmail).
