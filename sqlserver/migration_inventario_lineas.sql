-- ================================================
--  migration_inventario_lineas.sql
--  Inventario: campos visibles por categoria y datos de lineas moviles. Idempotente.
--  Requiere migration_inventario.sql. Correr ANTES de desplegar el backend.
--  ROLLBACK: ver migration_inventario_lineas_rollback.sql
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF COL_LENGTH('dbo.InvCategoria','Campos') IS NULL
    ALTER TABLE dbo.InvCategoria ADD Campos NVARCHAR(400) NULL;
GO
IF COL_LENGTH('dbo.InvActivo','CentroCosto') IS NULL
    ALTER TABLE dbo.InvActivo ADD CentroCosto NVARCHAR(50) NULL;
GO
IF COL_LENGTH('dbo.InvActivo','NumeroLinea') IS NULL
    ALTER TABLE dbo.InvActivo ADD NumeroLinea NVARCHAR(20) NULL;
GO
IF COL_LENGTH('dbo.InvActivo','PlanTarifario') IS NULL
    ALTER TABLE dbo.InvActivo ADD PlanTarifario NVARCHAR(100) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM dbo.InvCategoria WHERE Tipo = N'Service' AND Codigo = N'LM')
    INSERT INTO dbo.InvCategoria (Tipo, Codigo, Nombre, Activo, Campos)
    VALUES (N'Service', N'LM', N'Línea móvil', 1, N'responsable,numeroLinea,plan,centroCosto,costo');
GO
PRINT 'migration_inventario_lineas.sql OK';
GO
