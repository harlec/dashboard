-- ================================================
--  migration_inventario_alertas.sql
--  Inventario: alertas que se quitan solas al corregir, y catalogos para cargar el inventario de computo.
--    1. InvActivo.Pendientes (datos que faltan, separados por coma) y InvActivo.Revision (avisos, JSON [{campos, nota}]).
--    2. Categorias "Storage / NAS" (HW-STO) y "KVM" (HW-KVM), clase Computo; sede "Almacen Central" (ALC).
--    3. Sistemas operativos que faltaban en la lista de la clase Computo (Server 2016, 2012 R2, 2008 R2 y VMware ESXi).
--  No marca los activos que ya existian: se evaluan la proxima vez que se guarden.
--  Idempotente. Correr ANTES de desplegar el backend. ROLLBACK: migration_inventario_alertas_rollback.sql
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF COL_LENGTH('dbo.InvActivo','Pendientes') IS NULL ALTER TABLE dbo.InvActivo ADD Pendientes NVARCHAR(200) NULL;
GO
IF COL_LENGTH('dbo.InvActivo','Revision') IS NULL ALTER TABLE dbo.InvActivo ADD Revision NVARCHAR(MAX) NULL;
GO
INSERT INTO dbo.InvCategoria (Tipo, Codigo, Nombre, ClaseId, Activo)
SELECT N'Hardware', v.Codigo, v.Nombre, (SELECT Id FROM dbo.InvClase WHERE Clave = N'cmp'), 1
FROM (VALUES (N'STO', N'Storage / NAS'), (N'KVM', N'KVM')) v(Codigo, Nombre)
WHERE NOT EXISTS (SELECT 1 FROM dbo.InvCategoria c WHERE c.Tipo = N'Hardware' AND c.Codigo = v.Codigo);

IF NOT EXISTS (SELECT 1 FROM dbo.InvSede WHERE Codigo = N'ALC')
    INSERT INTO dbo.InvSede (Codigo, Nombre, Activo) VALUES (N'ALC', N'Almacén Central', 1);

UPDATE dbo.InvClase
SET AtributosDef = REPLACE(AtributosDef, N'"Windows Server 2019","Ubuntu"', N'"Windows Server 2019","Windows Server 2016","Windows Server 2012 R2","Windows Server 2008 R2","VMware ESXi","Ubuntu"')
WHERE Clave = N'cmp' AND AtributosDef NOT LIKE N'%VMware ESXi%';
GO
PRINT 'migration_inventario_alertas.sql OK';
GO
