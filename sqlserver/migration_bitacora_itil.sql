-- ================================================
--  migration_bitacora_itil.sql
--  Bitácora: tipo de registro (ITIL) y solución aplicada. Solo agrega columnas.
--  Los registros existentes quedan "Sin clasificar" (NULL).
--  Idempotente. Requiere migration_bitacora.sql. Correr ANTES de desplegar el backend.
--  ROLLBACK: ver migration_bitacora_itil_rollback.sql
-- ================================================
USE red;
GO

IF COL_LENGTH('dbo.BitRegistro','TipoItil') IS NULL
    ALTER TABLE dbo.BitRegistro ADD TipoItil TINYINT NULL;   -- 1 Incidente, 2 Solicitud, 3 Cambio, 4 Problema, 5 Operación
GO
IF COL_LENGTH('dbo.BitRegistro','Solucion') IS NULL
    ALTER TABLE dbo.BitRegistro ADD Solucion NVARCHAR(1000) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name='CK_BitRegistro_TipoItil')
    ALTER TABLE dbo.BitRegistro ADD CONSTRAINT CK_BitRegistro_TipoItil CHECK (TipoItil BETWEEN 1 AND 5);
GO

PRINT 'migration_bitacora_itil.sql OK';
GO
