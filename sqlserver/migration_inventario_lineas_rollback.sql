-- Revierte migration_inventario_lineas.sql. Borra los datos de centro de costo, linea y plan.
-- La categoria "Linea movil" se conserva (puede tener activos).
USE red;
GO
ALTER TABLE dbo.InvActivo DROP COLUMN CentroCosto, NumeroLinea, PlanTarifario;
GO
ALTER TABLE dbo.InvCategoria DROP COLUMN Campos;
GO
