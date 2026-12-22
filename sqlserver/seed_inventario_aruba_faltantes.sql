-- ================================================
--  seed_inventario_aruba_faltantes.sql
--  Da de alta en el inventario los equipos que están en Aruba Central (us5, 22/12/2026) y no estaban en el inventario:
--  los 4 switches Aruba de Nuevo Chimbote (el core y SW1-SW3; en el inventario solo había Cisco retirados con esas IP)
--  y los 3 access points AP-515 de Santa. Datos tal como los reporta Aruba (nombre, serie, MAC, IP, modelo, firmware).
--  Idempotente: no da de alta una serie que ya está en un CI no eliminado.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ahora DATETIME2 = DATEADD(HOUR, -5, SYSUTCDATETIME());
DECLARE @usuario INT = (SELECT id FROM dbo.usuarios WHERE username = N'hugo.romero');

DECLARE @t TABLE (Orden INT, Cat NVARCHAR(10), Sede NVARCHAR(10), Nombre NVARCHAR(150), Criticidad NVARCHAR(10), Modelo NVARCHAR(100),
                  Serie NVARCHAR(100), Mac NVARCHAR(45), Ip NVARCHAR(45), Ubic NVARCHAR(200), Atributos NVARCHAR(MAX));
INSERT INTO @t VALUES
 (1, N'SWTC', N'NCH', N'SWC-NUEVOCHIMBOTE-6200F-48G', N'Alta',  N'CX-6200F', N'VN64MXB067', N'9c:37:08:f7:86:40', N'10.15.60.1',  N'Datacenter', N'{"firmware":"ML.10.16.1040"}'),
 (2, N'SWT',  N'NCH', N'SW1-NUEVOCHIMBOTE-6000-48G',  N'Alta',  N'CX-6000',  N'VN63MSP0HG', N'00:c8:4e:b6:0b:00', N'10.15.60.11', N'Datacenter', N'{"firmware":"PL.10.16.1040"}'),
 (3, N'SWT',  N'NCH', N'SW2-NUEVOCHIMBOTE-6000-48G',  N'Alta',  N'CX-6000',  N'VN63MSP0FD', N'00:c8:4e:b6:c8:40', N'10.15.60.12', N'Datacenter', N'{"firmware":"PL.10.16.1040"}'),
 (4, N'SWT',  N'NCH', N'SW3-NUEVOCHIMBOTE-6000-24G',  N'Alta',  N'CX-6000',  N'VN63MSM0S6', N'00:c8:4e:ae:cd:c0', N'10.15.60.13', N'Datacenter', N'{"firmware":"PL.10.16.1040"}'),
 (5, N'AP',   N'SAN', N'Santa_02', N'Media', N'AP-515', N'PHR6LBN5ML', N'68:28:cf:cf:ba:14', N'10.18.108.8',  NULL, N'{"tipoEquipo":"Access point","firmware":"10.6.0.3_90581"}'),
 (6, N'AP',   N'SAN', N'Santa_03', N'Media', N'AP-515', N'PHR6LBN5M3', N'68:28:cf:cf:9f:06', N'10.18.108.9',  NULL, N'{"tipoEquipo":"Access point","firmware":"10.6.0.3_90581"}'),
 (7, N'AP',   N'SAN', N'Santa_04', N'Media', N'AP-515', N'PHR6LBN4JD', N'68:28:cf:cf:ac:ea', N'10.18.108.10', NULL, N'{"tipoEquipo":"Access point","firmware":"10.6.0.3_90581"}');

BEGIN TRANSACTION;
DECLARE @nuevos TABLE (Id INT, Codigo NVARCHAR(30));
DECLARE @orden INT = 1, @cat NVARCHAR(10), @catId INT, @sedeId INT, @prefijo NVARCHAR(20), @num INT, @codigo NVARCHAR(30);
WHILE @orden <= 7
BEGIN
    SELECT @cat = Cat FROM @t WHERE Orden = @orden;
    IF NOT EXISTS (SELECT 1 FROM dbo.InvActivo a JOIN @t t ON t.Orden = @orden AND a.Serie = t.Serie WHERE a.Eliminado = 0)
    BEGIN
        SELECT @catId = k.Id, @prefijo = CONCAT(N'NET-', k.Codigo) FROM dbo.InvCategoria k WHERE k.Tipo = N'Network' AND k.Codigo = @cat;
        SELECT @sedeId = s.Id FROM dbo.InvSede s JOIN @t t ON t.Orden = @orden AND s.Codigo = t.Sede;
        -- Siguiente correlativo del prefijo, contando los eliminados (un código no se reutiliza)
        SELECT @num = ISNULL(MAX(TRY_CONVERT(INT, SUBSTRING(Codigo, LEN(@prefijo) + 2, 10))), 0) + 1 FROM dbo.InvActivo WHERE Codigo LIKE @prefijo + N'-%';
        SET @codigo = CONCAT(@prefijo, N'-', FORMAT(@num, '000'));
        INSERT INTO dbo.InvActivo (Codigo, Nombre, CategoriaId, SedeId, Estado, Criticidad, Marca, Modelo, Serie, Mac, Ip, Hostname, ZonaTexto,
                                   Atributos, Notas, Moneda, PosibleDuplicado, CreadoPorUsuarioId, CreadoEn, ModificadoEn, Eliminado)
        OUTPUT inserted.Id, inserted.Codigo INTO @nuevos
        SELECT @codigo, t.Nombre, @catId, @sedeId, N'En uso', t.Criticidad, N'HPE Aruba', t.Modelo, t.Serie, t.Mac, t.Ip, t.Nombre, t.Ubic,
               t.Atributos, N'Alta desde Aruba Central (22/12/2026)', N'USD', 0, @usuario, @ahora, @ahora, 0
        FROM @t t WHERE t.Orden = @orden;
    END
    SET @orden += 1;
END
INSERT INTO dbo.InvHistorial (ActivoId, Usuario, Accion, Detalle, Fecha) SELECT Id, N'hugo.romero', N'alta', NULL, @ahora FROM @nuevos;
COMMIT;

SELECT a.Codigo, a.Nombre, s.Codigo AS Sede, k.Nombre AS Categoria, a.Modelo, a.Serie, a.Mac, a.Ip, a.Atributos
FROM dbo.InvActivo a JOIN @nuevos n ON n.Id = a.Id JOIN dbo.InvSede s ON s.Id = a.SedeId JOIN dbo.InvCategoria k ON k.Id = a.CategoriaId
ORDER BY a.Codigo;
GO
