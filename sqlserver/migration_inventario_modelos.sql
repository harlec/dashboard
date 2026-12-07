-- ================================================
--  migration_inventario_modelos.sql
--  Inventario: catalogo de marcas y modelos. Idempotente. Correr ANTES de desplegar el backend,
--  que llena la tabla al arrancar si esta vacia.
--  ROLLBACK: ver migration_inventario_modelos_rollback.sql
-- ================================================
USE red;
GO
IF OBJECT_ID('dbo.InvModelo','U') IS NULL
    CREATE TABLE dbo.InvModelo (
        Id     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_InvModelo PRIMARY KEY,
        Marca  NVARCHAR(100) NOT NULL,
        Nombre NVARCHAR(100) NOT NULL,
        Activo BIT NOT NULL DEFAULT 1,
        CONSTRAINT UQ_InvModelo UNIQUE (Marca, Nombre)
    );
GO
PRINT 'migration_inventario_modelos.sql OK';
GO
