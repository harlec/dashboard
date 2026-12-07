-- ================================================
--  migration_inventario_areas_rollback.sql
--  Quita el catalogo de areas. Las personas conservan el nombre de su area (InvPersona.Area no cambia).
--  Primero vuelve a desplegar el backend anterior. Idempotente.
-- ================================================
USE red;
GO
IF OBJECT_ID('dbo.InvArea','U') IS NOT NULL DROP TABLE dbo.InvArea;
GO
PRINT 'rollback areas OK';
GO
