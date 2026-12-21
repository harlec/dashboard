-- ================================================
--  fix_inventario_servidor_sigma.sql
--  Registra el servidor de Sigma (an-vsrvapp06, 10.15.112.132), que no venia en el Excel de inventario, y quita esa IP
--  a los dos servidores de archivos retirados que la tenian (HW-SRV-027 y HW-SRV-028); con eso se cierran sus avisos.
--  Requiere seed_inventario_computo_etapa1.sql. Idempotente: no hace nada si la IP ya es de un activo vigente.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ahora DATETIME2 = DATEADD(HOUR, -5, SYSUTCDATETIME()), @ip NVARCHAR(45) = N'10.15.112.132', @num INT, @id INT;

IF EXISTS (SELECT 1 FROM dbo.InvActivo WHERE Eliminado = 0 AND Estado <> N'Retirado' AND Ip = @ip)
    PRINT 'La IP ya es de un activo vigente: no se cambia nada';
ELSE
BEGIN
    BEGIN TRANSACTION;
    DECLARE @viejos TABLE (Id INT);
    UPDATE dbo.InvActivo SET Ip = NULL, Revision = NULL, ModificadoEn = @ahora
    OUTPUT inserted.Id INTO @viejos
    WHERE Codigo IN (N'HW-SRV-027', N'HW-SRV-028') AND Estado = N'Retirado' AND Ip = @ip;
    INSERT INTO dbo.InvHistorial (ActivoId, Usuario, Accion, Detalle, Fecha)
    SELECT Id, N'hugo.romero', N'edicion', N'{"ip":["10.15.112.132",null]}', @ahora FROM @viejos;

    SELECT @num = ISNULL(MAX(TRY_CONVERT(INT, SUBSTRING(Codigo, 8, 10))), 0) + 1 FROM dbo.InvActivo WHERE Codigo LIKE N'HW-SRV-%';
    INSERT INTO dbo.InvActivo (Codigo, Nombre, CategoriaId, SedeId, Estado, Criticidad, Hostname, Ip, Mac, Virtualizacion, ZonaTexto, Atributos, Notas, Pendientes,
                               Moneda, PosibleDuplicado, CreadoPorUsuarioId, CreadoEn, ModificadoEn, Eliminado)
    SELECT CONCAT(N'HW-SRV-', FORMAT(@num, '000')), N'AN-vSRVAPP06', c.Id, s.Id, N'En uso', N'Alta', N'an-vsrvapp06', @ip, N'00:50:56:93:82:00', N'VMware', N'Datacenter',
           N'{"so":"Ubuntu","procesador":"Intel Xeon Gold 5118 @ 2.30GHz (8 vCPU)","ram":"32 GB","disco":"146 GB","aplicacion":"Sigma (pulso-vial)"}',
           N'Servidor de Sigma. SO: Ubuntu 22.04.5 LTS', N'host', N'USD', 0, (SELECT id FROM dbo.usuarios WHERE username = N'hugo.romero'), @ahora, @ahora, 0
    FROM dbo.InvCategoria c CROSS JOIN dbo.InvSede s WHERE c.Tipo = N'Hardware' AND c.Codigo = N'SRV' AND s.Codigo = N'LIM';
    SET @id = SCOPE_IDENTITY();
    INSERT INTO dbo.InvHistorial (ActivoId, Usuario, Accion, Detalle, Fecha) VALUES (@id, N'hugo.romero', N'alta', NULL, @ahora);
    COMMIT;
    PRINT 'fix_inventario_servidor_sigma.sql OK';
END
SELECT a.Codigo, a.Nombre, a.Estado, a.Ip, a.Pendientes, a.Revision, ISJSON(a.Atributos) AS JsonOk, (SELECT COUNT(*) FROM dbo.InvHistorial h WHERE h.ActivoId = a.Id) AS Historial
FROM dbo.InvActivo a WHERE a.Codigo IN (N'HW-SRV-027', N'HW-SRV-028') OR a.Ip = @ip;
SELECT COUNT(*) AS Activos, SUM(IIF(Revision IS NULL, 0, 1)) AS PorRevisar FROM dbo.InvActivo WHERE Eliminado = 0;
GO
