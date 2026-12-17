-- Deshace migration_camaras_puentes.sql
USE red;
GO
DELETE FROM configuracion WHERE clave LIKE N'camaras[_]puentes[_]%';
IF OBJECT_ID('dbo.camaras_puentes_heartbeat', 'U') IS NOT NULL DROP TABLE dbo.camaras_puentes_heartbeat;
GO
