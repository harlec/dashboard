-- ================================================
--  migration_inventario_costo.sql
--  Inventario: costo y moneda del activo (junto a fecha de compra y fin de garantia, que ya existian). Idempotente.
--  Requiere migration_inventario.sql. Correr ANTES de desplegar el backend.
--  ROLLBACK: ver migration_inventario_costo_rollback.sql
-- ================================================
USE red;
GO
IF COL_LENGTH('dbo.InvActivo','Costo') IS NULL
    ALTER TABLE dbo.InvActivo ADD Costo DECIMAL(12,2) NULL;
GO
IF COL_LENGTH('dbo.InvActivo','Moneda') IS NULL
    ALTER TABLE dbo.InvActivo ADD Moneda NVARCHAR(3) NOT NULL CONSTRAINT DF_InvActivo_Moneda DEFAULT 'USD';
GO
PRINT 'migration_inventario_costo.sql OK';
GO
