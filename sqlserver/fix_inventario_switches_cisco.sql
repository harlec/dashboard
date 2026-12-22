-- ================================================
--  fix_inventario_switches_cisco.sql
--  Da de baja (Retirado) los 30 switches Cisco que vinieron del Excel de inventario: ya no existen.
--  Los reales son los de Lima registrados a mano (NET-SWTC-001, NET-SWTC-002, NET-SWT-001..003) y no se tocan.
--  Se retiran (no se eliminan): conservan historial y se ven con el filtro Estado = Retirado.
--  Idempotente: solo cambia los que siguen vigentes.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ahora DATETIME2 = DATEADD(HOUR, -5, SYSUTCDATETIME());
DECLARE @codigos TABLE (Codigo NVARCHAR(30) PRIMARY KEY);
INSERT INTO @codigos VALUES
 (N'NET-SWT-044'),(N'NET-SWT-045'),(N'NET-SWT-046'),                                                   -- Lima (Excel)
 (N'NET-SWT-047'),(N'NET-SWT-048'),(N'NET-SWT-049'),(N'NET-SWT-050'),(N'NET-SWT-051'),                 -- Nuevo Chimbote
 (N'NET-SWT-067'),(N'NET-SWT-068'),(N'NET-SWT-069'),(N'NET-SWT-070'),(N'NET-SWT-072'),(N'NET-SWT-073'),
 (N'NET-SWT-074'),(N'NET-SWT-076'),(N'NET-SWT-077'),(N'NET-SWT-078'),(N'NET-SWT-090'),(N'NET-SWT-091'),
 (N'NET-SWT-079'),(N'NET-SWT-081'),                                                                    -- Fortaleza
 (N'NET-SWT-082'),(N'NET-SWT-083'),(N'NET-SWT-084'),                                                   -- Huarmey
 (N'NET-SWT-085'),(N'NET-SWT-086'),(N'NET-SWT-087'),                                                   -- km 402
 (N'NET-SWT-088'),(N'NET-SWT-089');                                                                    -- Virú

BEGIN TRANSACTION;
DECLARE @retirados TABLE (Id INT, Antes NVARCHAR(30));
UPDATE a SET Estado = N'Retirado', Pendientes = NULL, Revision = NULL, PosibleDuplicado = 0, ModificadoEn = @ahora
OUTPUT inserted.Id, deleted.Estado INTO @retirados
FROM dbo.InvActivo a JOIN @codigos c ON c.Codigo = a.Codigo
WHERE a.Eliminado = 0 AND a.Marca = N'Cisco' AND a.Estado <> N'Retirado';

INSERT INTO dbo.InvHistorial (ActivoId, Usuario, Accion, Detalle, Fecha)
SELECT Id, N'hugo.romero', N'retiro', CONCAT(N'{"estado":["', Antes, N'","Retirado"]}'), @ahora FROM @retirados;
COMMIT;
DECLARE @n INT = (SELECT COUNT(*) FROM @retirados);
PRINT CONCAT('Switches Cisco retirados: ', @n);

-- Switches Cisco que quedan vigentes: deben ser solo los de Lima registrados a mano
SELECT a.Codigo, a.Nombre, s.Codigo AS Sede, a.Modelo, a.Estado
FROM dbo.InvActivo a JOIN dbo.InvCategoria k ON k.Id = a.CategoriaId JOIN dbo.InvSede s ON s.Id = a.SedeId
WHERE a.Eliminado = 0 AND a.Estado <> N'Retirado' AND a.Marca = N'Cisco' AND (k.Codigo LIKE N'SWT%' OR a.Nombre LIKE N'%switch%');
GO
