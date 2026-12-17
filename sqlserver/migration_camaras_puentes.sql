-- ================================================
--  migration_camaras_puentes.sql
--  Cámaras de puentes por Gmail: cada cámara manda un correo periódico con su código (ej. PTE_CARRIZAL_01) a una de
--  dos cuentas de Gmail. Se configuran en Admin → Configuración → Cámaras (Gmail) (claves camaras_puentes_*), y el
--  último correo de cada cámara queda en camaras_puentes_heartbeat. Las contraseñas (de aplicación) se escriben
--  desde Admin; aquí quedan vacías. Idempotente.
-- ================================================
USE red;
GO
SET NOCOUNT ON;
IF OBJECT_ID('dbo.camaras_puentes_heartbeat', 'U') IS NULL
CREATE TABLE dbo.camaras_puentes_heartbeat (
    codigo       NVARCHAR(60)  NOT NULL,
    ultimo_email DATETIME2     NULL,
    asunto       NVARCHAR(255) NULL,
    remitente    NVARCHAR(150) NULL,
    actualizado  DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_camaras_puentes_heartbeat PRIMARY KEY (codigo)
);
GO
INSERT INTO configuracion (clave, valor)
SELECT v.clave, v.valor FROM (VALUES
    (N'camaras_puentes_cuenta',    N''),
    (N'camaras_puentes_password',  N''),
    (N'camaras_puentes_cuenta2',   N''),
    (N'camaras_puentes_password2', N''),
    (N'camaras_puentes_asunto',    N'')
) v (clave, valor)
WHERE NOT EXISTS (SELECT 1 FROM configuracion c WHERE c.clave = v.clave);
PRINT CONCAT('Claves de puentes creadas: ', @@ROWCOUNT);
GO
