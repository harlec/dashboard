-- ================================================
--  migration_inventario_grupos.sql
--  Inventario: responsables que son un puesto compartido. Solo agrega columnas.
--  Idempotente. Requiere migration_inventario.sql. Correr ANTES de desplegar el backend.
--  ROLLBACK: ver migration_inventario_grupos_rollback.sql
-- ================================================
USE red;
GO
IF COL_LENGTH('dbo.InvPersona','EsGrupo') IS NULL
    ALTER TABLE dbo.InvPersona ADD EsGrupo BIT NOT NULL CONSTRAINT DF_InvPersona_EsGrupo DEFAULT 0;
GO
IF COL_LENGTH('dbo.InvPersona','Integrantes') IS NULL
    ALTER TABLE dbo.InvPersona ADD Integrantes NVARCHAR(2000) NULL;
GO
PRINT 'migration_inventario_grupos.sql OK';
GO
