-- ================================================
--  migration_aruba_central.sql
--  Aruba Central (New Central, en HPE GreenLake): claves para leer el estado de los switches.
--  Se llenan en Admin → Configuración → Aruba Central; aquí quedan vacías (el Client Secret nunca va en un script).
--  aruba_intervalo_min: cada cuántos minutos se consulta (por defecto 2). Idempotente.
-- ================================================
USE red;
GO
SET NOCOUNT ON;
INSERT INTO configuracion (clave, valor)
SELECT v.clave, v.valor FROM (VALUES
    (N'aruba_central_url',   N''),
    (N'aruba_client_id',     N''),
    (N'aruba_client_secret', N''),
    (N'aruba_intervalo_min', N'2')
) v (clave, valor)
WHERE NOT EXISTS (SELECT 1 FROM configuracion c WHERE c.clave = v.clave);
PRINT CONCAT('Claves de Aruba Central creadas: ', @@ROWCOUNT);
GO
