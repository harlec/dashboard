-- ================================================
--  migration_inventario_costo_rollback.sql
--  Quita costo y moneda de los activos. SE PIERDEN los costos capturados.
--  Primero vuelve a desplegar el backend anterior. Idempotente.
-- ================================================
USE red;
GO
IF OBJECT_ID('dbo.DF_InvActivo_Moneda') IS NOT NULL
    ALTER TABLE dbo.InvActivo DROP CONSTRAINT DF_InvActivo_Moneda;
GO
IF COL_LENGTH('dbo.InvActivo','Moneda') IS NOT NULL ALTER TABLE dbo.InvActivo DROP COLUMN Moneda;
GO
IF COL_LENGTH('dbo.InvActivo','Costo') IS NOT NULL ALTER TABLE dbo.InvActivo DROP COLUMN Costo;
GO
PRINT 'rollback costo OK';
GO
