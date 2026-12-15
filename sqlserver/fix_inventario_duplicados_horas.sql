-- ================================================
--  fix_inventario_duplicados_horas.sql
--  1. Recalcula PosibleDuplicado ("REPETIDO") con la regla de la aplicacion: otro CI vigente (no retirado ni
--     eliminado) con el mismo numero de linea o la misma serie. Antes era una marca fija de la migracion.
--  2. Restaura la ubicacion de SRV-LM-326, que se borro al editarla con la pantalla anterior en cache.
--  3. Los scripts de correccion guardaron la hora del SQL Server (UTC); la aplicacion usa la hora de Peru (-5).
--     Se corrigen las fechas que quedaron en el futuro: historial del cruce con Postes SOS y ModificadoEn.
--  Idempotente.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @ahoraPeru DATETIME2 = DATEADD(HOUR, -5, SYSUTCDATETIME());

UPDATE dbo.InvHistorial SET Fecha = DATEADD(HOUR, -5, Fecha) WHERE Usuario = N'Cruce con Postes SOS' AND Fecha > @ahoraPeru;
PRINT CONCAT('Historial con hora corregida: ', @@ROWCOUNT);
UPDATE dbo.InvActivo SET ModificadoEn = DATEADD(HOUR, -5, ModificadoEn) WHERE ModificadoEn > @ahoraPeru;
PRINT CONCAT('Activos con fecha de modificacion corregida: ', @@ROWCOUNT);

UPDATE dbo.InvActivo SET ZonaTexto = N'Pte Chao 02 · km 224+360'
WHERE Codigo = N'SRV-LM-326' AND ZonaTexto IS NULL;
PRINT CONCAT('Ubicacion restaurada: ', @@ROWCOUNT);

UPDATE a SET PosibleDuplicado = d.Dup
FROM dbo.InvActivo a
CROSS APPLY (SELECT CAST(CASE WHEN a.Eliminado = 0 AND a.Estado <> N'Retirado' AND EXISTS (
        SELECT 1 FROM dbo.InvActivo o WHERE o.Id <> a.Id AND o.Eliminado = 0 AND o.Estado <> N'Retirado'
          AND ((a.NumeroLinea IS NOT NULL AND o.NumeroLinea = a.NumeroLinea)
            OR (a.Serie IS NOT NULL AND LTRIM(RTRIM(a.Serie)) <> N'' AND o.Serie = a.Serie))) THEN 1 ELSE 0 END AS BIT) AS Dup) d
WHERE a.PosibleDuplicado <> d.Dup;
PRINT CONCAT('Marcas REPETIDO recalculadas: ', @@ROWCOUNT);

SELECT Codigo, Nombre, NumeroLinea, Serie FROM dbo.InvActivo WHERE PosibleDuplicado = 1 AND Eliminado = 0;
COMMIT;
GO
