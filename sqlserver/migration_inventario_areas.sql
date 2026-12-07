-- ================================================
--  migration_inventario_areas.sql
--  Inventario: catalogo de areas (Ajustes > Areas). Crea la tabla y la llena con las areas que ya usan las personas.
--  Idempotente. Requiere migration_inventario.sql. Correr ANTES de desplegar el backend.
--  ROLLBACK: ver migration_inventario_areas_rollback.sql
-- ================================================
USE red;
GO
IF OBJECT_ID('dbo.InvArea','U') IS NULL
CREATE TABLE dbo.InvArea (
    Id     INT           NOT NULL IDENTITY(1,1) CONSTRAINT PK_InvArea PRIMARY KEY,
    Nombre NVARCHAR(100) NOT NULL,
    Activo BIT           NOT NULL CONSTRAINT DF_InvArea_Activo DEFAULT 1,
    CONSTRAINT UQ_InvArea_Nombre UNIQUE (Nombre)
);
GO
INSERT INTO dbo.InvArea (Nombre)
SELECT DISTINCT LTRIM(RTRIM(p.Area)) FROM dbo.InvPersona p
WHERE p.Area IS NOT NULL AND LTRIM(RTRIM(p.Area)) <> ''
  AND NOT EXISTS (SELECT 1 FROM dbo.InvArea a WHERE a.Nombre = LTRIM(RTRIM(p.Area)));
PRINT 'migration_inventario_areas.sql OK';
GO
