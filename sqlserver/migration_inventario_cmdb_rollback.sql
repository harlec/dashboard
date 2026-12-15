-- ================================================
--  migration_inventario_cmdb_rollback.sql
--  Deshace la estructura de migration_inventario_cmdb.sql y regresa estado/criticidad a los valores en ingles.
--  OJO: no recompone los nombres separados (nombre + zona) ni el prefijo REPETIDO: para eso, restaurar el
--  respaldo tomado antes de aplicar (red_pre_cmdb.bak). "Alta" vuelve como Critical (High se habia unido a Alta).
--  Requiere desplegar antes el backend anterior (el nuevo espera estos campos).
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_InvActivo_Estado')     ALTER TABLE dbo.InvActivo DROP CONSTRAINT CK_InvActivo_Estado;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_InvActivo_Criticidad') ALTER TABLE dbo.InvActivo DROP CONSTRAINT CK_InvActivo_Criticidad;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_InvActivo_Atributos')  ALTER TABLE dbo.InvActivo DROP CONSTRAINT CK_InvActivo_Atributos;

UPDATE dbo.InvActivo SET Estado = CASE Estado WHEN N'En uso' THEN N'Active' WHEN N'En stock' THEN N'Inactive'
                                              WHEN N'En reparación' THEN N'Under Maintenance' WHEN N'Retirado' THEN N'Retired' ELSE Estado END;
UPDATE dbo.InvActivo SET Criticidad = CASE Criticidad WHEN N'Alta' THEN N'Critical' WHEN N'Media' THEN N'Medium' WHEN N'Baja' THEN N'Low' ELSE Criticidad END;

IF OBJECT_ID(N'dbo.InvHistorial') IS NOT NULL    DROP TABLE dbo.InvHistorial;
IF OBJECT_ID(N'dbo.InvRelacion') IS NOT NULL     DROP TABLE dbo.InvRelacion;
IF OBJECT_ID(N'dbo.InvRelacionTipo') IS NOT NULL DROP TABLE dbo.InvRelacionTipo;
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_InvCategoria_Clase') ALTER TABLE dbo.InvCategoria DROP CONSTRAINT FK_InvCategoria_Clase;
IF COL_LENGTH(N'dbo.InvCategoria', N'ClaseId') IS NOT NULL ALTER TABLE dbo.InvCategoria DROP COLUMN ClaseId;
IF OBJECT_ID(N'dbo.InvClase') IS NOT NULL        DROP TABLE dbo.InvClase;

IF EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_InvActivo_PosibleDuplicado') ALTER TABLE dbo.InvActivo DROP CONSTRAINT DF_InvActivo_PosibleDuplicado;
IF COL_LENGTH(N'dbo.InvActivo', N'PosibleDuplicado') IS NOT NULL ALTER TABLE dbo.InvActivo DROP COLUMN PosibleDuplicado;
IF COL_LENGTH(N'dbo.InvActivo', N'ZonaTexto') IS NOT NULL        ALTER TABLE dbo.InvActivo DROP COLUMN ZonaTexto;
IF COL_LENGTH(N'dbo.InvActivo', N'Atributos') IS NOT NULL        ALTER TABLE dbo.InvActivo DROP COLUMN Atributos;
IF COL_LENGTH(N'dbo.InvActivo', N'CustodioArea') IS NOT NULL     ALTER TABLE dbo.InvActivo DROP COLUMN CustodioArea;

COMMIT;
PRINT N'Rollback CMDB aplicado.';
GO
