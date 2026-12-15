-- ================================================
--  fix_inventario_cruce_postes_sos.sql
--  Correcciones del inventario al cruzarlo con el modulo Postes SOS (el telefono que envia los SMS o
--  contesta la llamada de verificacion es el chip del modulo CAPE). El Excel de campo tenia:
--    Poste 25: modulo y router invertidos  -> 926843632 es del MODULO (de ahi llegan los SMS), 947115630 del router
--    Poste 23: modulo y router invertidos  -> 926825160 es del MODULO (contesta la verificacion), 905479150 del router
--    Poste 33: 926820719 es del modulo SOS 33 (de ahi llegan los SMS); la linea REPETIDO del router
--              CAM-PT-CH-02 con ese numero queda retirada (ese router sigue sin linea conocida)
--  Cada numero conserva su registro (plan, costo, centro de costo): solo cambia donde esta instalado y su nombre.
--  Deja constancia en InvHistorial. Idempotente.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @ahora DATETIME2 = SYSDATETIME();
DECLARE @nota NVARCHAR(200) = N'Corregido el ' + CONVERT(NVARCHAR(10), @ahora, 103) + N' al cruzar con Postes SOS.';

DECLARE @mover TABLE (Numero NVARCHAR(20), Nombre NVARCHAR(150), Equipo NVARCHAR(150));
INSERT INTO @mover VALUES
    (N'926843632', N'Chip módulo SOS 25', N'Módulo CAPE SOS 25'),
    (N'947115630', N'Chip router SOS 25', N'Router SOS 25'),
    (N'926825160', N'Chip módulo SOS 23', N'Módulo CAPE SOS 23'),
    (N'905479150', N'Chip router SOS 23', N'Router SOS 23');

DECLARE @cambios TABLE (ActivoId INT, Codigo NVARCHAR(30), Detalle NVARCHAR(MAX));
UPDATE a SET InstaladoEnId = e.Id, Nombre = m.Nombre, ModificadoEn = @ahora,
             Notas = LEFT(CONCAT(a.Notas, CASE WHEN a.Notas IS NULL THEN N'' ELSE N' ' END, @nota), 1000)
OUTPUT inserted.Id, inserted.Codigo,
       CONCAT(N'{"nombre":["', STRING_ESCAPE(deleted.Nombre, 'json'), N'","', STRING_ESCAPE(inserted.Nombre, 'json'),
              N'"],"instaladoEn":["', deleted.InstaladoEnId, N'","', inserted.InstaladoEnId, N'"],"motivo":["","cruce con Postes SOS"]}')
INTO @cambios
FROM dbo.InvActivo a
JOIN @mover m ON m.Numero = a.NumeroLinea
JOIN dbo.InvActivo e ON e.Nombre = m.Equipo AND e.Eliminado = 0 AND e.NumeroLinea IS NULL
WHERE a.Eliminado = 0 AND (ISNULL(a.InstaladoEnId, 0) <> e.Id OR a.Nombre <> m.Nombre);

-- Poste 33: la linea REPETIDO del router CAM-PT-CH-02 se retira; la del modulo SOS 33 deja de ser duplicado
UPDATE a SET Estado = N'Retirado', ModificadoEn = @ahora,
             Notas = LEFT(CONCAT(a.Notas, CASE WHEN a.Notas IS NULL THEN N'' ELSE N' ' END,
                     N'Retirada: el numero 926820719 es del modulo CAPE SOS 33 (de ahi llegan sus SMS). El router CAM-PT-CH-02 queda sin linea conocida. ', @nota), 1000)
OUTPUT inserted.Id, inserted.Codigo, N'{"estado":["En uso","Retirado"],"motivo":["","el numero es del modulo SOS 33 (cruce con Postes SOS)"]}'
INTO @cambios
FROM dbo.InvActivo a
JOIN dbo.InvActivo r ON r.Id = a.InstaladoEnId AND r.Nombre = N'Router CAM-PT-CH-02'
WHERE a.Eliminado = 0 AND a.NumeroLinea = N'926820719' AND a.Estado <> N'Retirado';

UPDATE a SET PosibleDuplicado = 0, ModificadoEn = @ahora
OUTPUT inserted.Id, inserted.Codigo, N'{"posibleDuplicado":["true","false"],"motivo":["","la otra linea con el mismo numero quedo retirada"]}'
INTO @cambios
FROM dbo.InvActivo a
JOIN dbo.InvActivo m ON m.Id = a.InstaladoEnId AND m.Nombre = N'Módulo CAPE SOS 33'
WHERE a.Eliminado = 0 AND a.NumeroLinea = N'926820719' AND a.PosibleDuplicado = 1;

INSERT INTO dbo.InvHistorial (ActivoId, Usuario, Accion, Detalle, Fecha)
SELECT ActivoId, N'Cruce con Postes SOS', N'edicion', Detalle, @ahora FROM @cambios;

SELECT Codigo, Detalle FROM @cambios ORDER BY Codigo;
DECLARE @n INT = (SELECT COUNT(*) FROM @cambios);
PRINT CONCAT('Cambios: ', @n);
COMMIT;
GO
