-- ================================================
--  migration_inventario_alertas_rollback.sql
--  Quita las alertas del inventario. Primero vuelve a desplegar el backend anterior. Idempotente.
--  Las categorias STO y KVM y la sede ALC solo se quitan si ningun activo, zona o persona las usa.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF COL_LENGTH('dbo.InvActivo','Pendientes') IS NOT NULL ALTER TABLE dbo.InvActivo DROP COLUMN Pendientes;
GO
IF COL_LENGTH('dbo.InvActivo','Revision') IS NOT NULL ALTER TABLE dbo.InvActivo DROP COLUMN Revision;
GO
DELETE c FROM dbo.InvCategoria c WHERE c.Tipo = N'Hardware' AND c.Codigo IN (N'STO', N'KVM') AND NOT EXISTS (SELECT 1 FROM dbo.InvActivo a WHERE a.CategoriaId = c.Id);
DELETE s FROM dbo.InvSede s WHERE s.Codigo = N'ALC'
  AND NOT EXISTS (SELECT 1 FROM dbo.InvActivo a WHERE a.SedeId = s.Id) AND NOT EXISTS (SELECT 1 FROM dbo.InvZona z WHERE z.SedeId = s.Id) AND NOT EXISTS (SELECT 1 FROM dbo.InvPersona p WHERE p.SedeId = s.Id);
GO
PRINT 'rollback alertas OK';
GO
