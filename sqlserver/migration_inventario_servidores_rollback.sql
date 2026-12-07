-- Revierte migration_inventario_servidores.sql. Borra dominio, tipo de servidor y host.
USE red;
GO
ALTER TABLE dbo.InvActivo DROP CONSTRAINT FK_InvActivo_Host;
GO
ALTER TABLE dbo.InvActivo DROP COLUMN Dominio, Virtualizacion, HostId;
GO
