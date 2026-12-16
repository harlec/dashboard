-- ================================================
--  migration_camaras_gmail.sql
--  Claves de Admin → Configuración → Cámaras (Gmail): la cuenta de Gmail que reciben los correos periódicos de las
--  cámaras de monitoreo ("CAM_MON_NN", asunto "Prueba_de_mantenimiento"). Antes solo se configuraba en el .env.
--  La contraseña (de aplicación de Gmail) se escribe desde Admin; aquí queda vacía. Idempotente.
-- ================================================
USE red;
GO
SET NOCOUNT ON;
INSERT INTO configuracion (clave, valor)
SELECT v.clave, v.valor FROM (VALUES
    (N'camaras_gmail_cuenta',        N'postesreporte@gmail.com'),
    (N'camaras_gmail_password',      N''),
    (N'camaras_gmail_ids',           N''),
    (N'camaras_gmail_cuenta2',       N''),
    (N'camaras_gmail_password2',     N''),
    (N'camaras_gmail_ids2',          N''),
    (N'camaras_gmail_asunto',        N'Prueba_de_mantenimiento'),
    (N'camaras_gmail_grupo',         N'monitoreo'),
    (N'camaras_gmail_intervalo_min', N'15')
) v (clave, valor)
WHERE NOT EXISTS (SELECT 1 FROM configuracion c WHERE c.clave = v.clave);
PRINT CONCAT('Claves de camaras creadas: ', @@ROWCOUNT);
GO
