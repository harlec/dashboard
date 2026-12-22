-- ================================================
--  migration_meraki.sql
--  Cisco Meraki Dashboard API: claves para leer equipos, estado y licencias. Se llenan en Admin → Configuración → Meraki
--  (la API key nunca va en un script). meraki_org_id vacío = todas las organizaciones de la API key.
--  meraki_intervalo_min: cada cuántos minutos se consulta (por defecto 5). Idempotente.
-- ================================================
USE red;
GO
SET NOCOUNT ON;
INSERT INTO configuracion (clave, valor)
SELECT v.clave, v.valor FROM (VALUES
    (N'meraki_api_key',      N''),
    (N'meraki_org_id',       N''),
    (N'meraki_intervalo_min', N'5')
) v (clave, valor)
WHERE NOT EXISTS (SELECT 1 FROM configuracion c WHERE c.clave = v.clave);
PRINT CONCAT('Claves de Meraki creadas: ', @@ROWCOUNT);
GO
