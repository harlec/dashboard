-- ================================================
--  migration_inventario_servidores.sql
--  Inventario: dominio, tipo de servidor (fisico/virtual) y host fisico. Idempotente.
--  Correr ANTES de desplegar el backend. ROLLBACK: migration_inventario_servidores_rollback.sql
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF COL_LENGTH('dbo.InvActivo','Dominio') IS NULL
    ALTER TABLE dbo.InvActivo ADD Dominio NVARCHAR(100) NULL;
GO
IF COL_LENGTH('dbo.InvActivo','Virtualizacion') IS NULL
    ALTER TABLE dbo.InvActivo ADD Virtualizacion NVARCHAR(10) NULL;
GO
IF COL_LENGTH('dbo.InvActivo','HostId') IS NULL
    ALTER TABLE dbo.InvActivo ADD HostId INT NULL CONSTRAINT FK_InvActivo_Host REFERENCES dbo.InvActivo(Id);
GO
-- Categorias ya configuradas en Ajustes: se les agregan los campos nuevos (las demas los toman por defecto)
UPDATE dbo.InvCategoria SET Campos = Campos + N',dominio'
 WHERE Campos IS NOT NULL AND Tipo IN (N'Hardware', N'Network') AND Campos NOT LIKE N'%dominio%';
UPDATE dbo.InvCategoria SET Campos = Campos + N',virtualizacion'
 WHERE Campos IS NOT NULL AND Tipo = N'Hardware' AND Codigo = N'SRV' AND Campos NOT LIKE N'%virtualizacion%';
GO
PRINT 'migration_inventario_servidores.sql OK';
GO
