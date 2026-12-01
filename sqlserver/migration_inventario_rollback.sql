-- ================================================
--  migration_inventario_rollback.sql
--  BORRA el módulo Inventario y TODOS sus datos. Haz un BACKUP antes.
--  Primero vuelve a desplegar el backend anterior. Idempotente.
-- ================================================
USE red;
GO
DROP TABLE IF EXISTS dbo.InvActivo;
DROP TABLE IF EXISTS dbo.InvPersona;
DROP TABLE IF EXISTS dbo.InvCategoria;
DROP TABLE IF EXISTS dbo.InvZona;
DROP TABLE IF EXISTS dbo.InvSede;
GO
PRINT 'rollback inventario OK';
GO
