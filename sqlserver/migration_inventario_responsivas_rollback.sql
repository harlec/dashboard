-- Deshace migration_inventario_responsivas.sql. OJO: borra el historial y los documentos firmados.
-- Desplegar antes el backend anterior.
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF OBJECT_ID('dbo.InvDocumento','U') IS NOT NULL DROP TABLE dbo.InvDocumento;
IF OBJECT_ID('dbo.InvAsignacion','U') IS NOT NULL DROP TABLE dbo.InvAsignacion;
GO
IF COL_LENGTH('dbo.InvActivo','EnResponsiva') IS NOT NULL
    ALTER TABLE dbo.InvActivo DROP COLUMN EnResponsiva;
GO
IF COL_LENGTH('dbo.InvCategoria','EnResponsiva') IS NOT NULL
BEGIN
    ALTER TABLE dbo.InvCategoria DROP CONSTRAINT DF_InvCategoria_EnResponsiva;
    ALTER TABLE dbo.InvCategoria DROP COLUMN EnResponsiva;
END
GO
PRINT 'migration_inventario_responsivas_rollback.sql OK';
GO
