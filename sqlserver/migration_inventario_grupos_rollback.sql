-- ================================================
--  migration_inventario_grupos_rollback.sql
--  Quita las columnas de puestos compartidos. SE PIERDEN los integrantes anotados.
--  Primero vuelve a desplegar el backend anterior. Idempotente.
-- ================================================
USE red;
GO
IF OBJECT_ID('dbo.DF_InvPersona_EsGrupo') IS NOT NULL
    ALTER TABLE dbo.InvPersona DROP CONSTRAINT DF_InvPersona_EsGrupo;
GO
IF COL_LENGTH('dbo.InvPersona','EsGrupo') IS NOT NULL
    ALTER TABLE dbo.InvPersona DROP COLUMN EsGrupo;
GO
IF COL_LENGTH('dbo.InvPersona','Integrantes') IS NOT NULL
    ALTER TABLE dbo.InvPersona DROP COLUMN Integrantes;
GO
PRINT 'rollback puestos compartidos OK';
GO
