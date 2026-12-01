-- ================================================
--  migration_bitacora_itil_rollback.sql
--  Quita el tipo ITIL y la solución aplicada. SE PIERDE lo escrito en esas columnas: haz un BACKUP antes.
--  Primero vuelve a desplegar el backend anterior. Idempotente.
-- ================================================
USE red;
GO
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name='CK_BitRegistro_TipoItil')
    ALTER TABLE dbo.BitRegistro DROP CONSTRAINT CK_BitRegistro_TipoItil;
GO
IF COL_LENGTH('dbo.BitRegistro','TipoItil') IS NOT NULL
    ALTER TABLE dbo.BitRegistro DROP COLUMN TipoItil;
GO
IF COL_LENGTH('dbo.BitRegistro','Solucion') IS NOT NULL
    ALTER TABLE dbo.BitRegistro DROP COLUMN Solucion;
GO
PRINT 'rollback bitacora ITIL OK';
GO
