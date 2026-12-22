-- ================================================
--  seed_equipos_switches_via.sql
--  Da de alta en Equipos (Admin) el switch de cada vía de peaje, tomado del inventario: los HPE Aruba CX 6000
--  "401-FORTALEZA-6000-12G"... cuya zona es la vía ("Via 401"). Tipo de equipo "Switch", monitoreo por ping.
--  801 Santa (10.20.108.11) y 704 Virú (10.20.111.14) no respondían al ping el 22/12/2026: quedan sin monitorear
--  hasta confirmar su IP (se activan desde Admin > Equipos).
--  Idempotente: no duplica si la vía ya tiene un equipo de tipo Switch.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ahora DATETIME2 = DATEADD(HOUR, -5, SYSUTCDATETIME());
DECLARE @tipo INT = (SELECT id FROM dbo.tipos_equipo WHERE nombre = N'Switch');
IF @tipo IS NULL THROW 50000, 'No existe el tipo de equipo Switch', 1;

DECLARE @sedes TABLE (Sede NVARCHAR(10), Estacion NVARCHAR(50));
INSERT INTO @sedes VALUES (N'FOR', N'Fortaleza'), (N'HUA', N'Huarmey'), (N'402', N'KM 402'), (N'SAN', N'Santa'), (N'VIR', N'Viru');

BEGIN TRANSACTION;
INSERT INTO dbo.equipos (via_id, tipo_equipo_id, nombre, ip, descripcion, check_port, monitorear, es_critico, agente_instalado, activo, creado_en)
SELECT v.id, @tipo, CONCAT(N'Switch ', v.numero), a.Ip,
       CONCAT(a.Nombre, N' · ', ISNULL(a.Marca + N' ', N''), ISNULL(a.Modelo, N''), N' · inventario ', a.Codigo, ISNULL(N' · serie ' + a.Serie, N'')),
       NULL, IIF(a.Ip IN (N'10.20.108.11', N'10.20.111.14'), 0, 1), 0, 0, 1, @ahora
FROM dbo.InvActivo a
JOIN dbo.InvSede s ON s.Id = a.SedeId
JOIN @sedes m ON m.Sede = s.Codigo
JOIN dbo.estaciones es ON es.nombre = m.Estacion
JOIN dbo.vias v ON v.estacion_id = es.id AND v.numero = LEFT(a.Nombre, 3) AND v.activo = 1
WHERE a.Eliminado = 0 AND a.Estado <> N'Retirado' AND a.Nombre LIKE N'[4-8][0-9][0-9]-%-6000-12G' AND a.Ip IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM dbo.equipos e WHERE e.via_id = v.id AND e.tipo_equipo_id = @tipo);
DECLARE @n INT = @@ROWCOUNT;
COMMIT;
PRINT CONCAT('Switches de via dados de alta: ', @n);

SELECT es.nombre AS Estacion, COUNT(*) AS Switches, SUM(IIF(e.monitorear = 1, 1, 0)) AS Monitoreados
FROM dbo.equipos e JOIN dbo.vias v ON v.id = e.via_id JOIN dbo.estaciones es ON es.id = v.estacion_id
WHERE e.tipo_equipo_id = @tipo GROUP BY es.nombre ORDER BY es.nombre;
GO
