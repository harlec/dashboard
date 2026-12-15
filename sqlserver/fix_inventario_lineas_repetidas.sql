-- ================================================
--  fix_inventario_lineas_repetidas.sql
--  El Excel de campo trae 2 numeros que ya pertenecen a otro equipo. Se registran igual, marcados
--  REPETIDO en el nombre, para revisarlos despues (hay que confirmar a que equipo va cada chip):
--    934118029  Router MON 30 (ya en Router MON 29)
--    926820719  Router CAM-PT-CH-02 (ya en Modulo SOS 33)
--  Idempotente.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @ahora DATETIME2 = SYSUTCDATETIME();
DECLARE @cat INT = (SELECT Id FROM dbo.InvCategoria WHERE Tipo = N'Service' AND Codigo = N'LM');
DECLARE @sede INT = (SELECT Id FROM dbo.InvSede WHERE Codigo = N'VIA');
DECLARE @usuario INT = (SELECT TOP 1 CreadoPorUsuarioId FROM dbo.InvActivo WHERE NumeroLinea = N'934118029' AND Eliminado = 0);
DECLARE @x TABLE (Nombre NVARCHAR(150), Numero NVARCHAR(20), Operador NVARCHAR(50), Padre NVARCHAR(150), Nota NVARCHAR(1000));
INSERT INTO @x VALUES
 (N'REPETIDO · Chip router MON 30 · km 491+000 · S-N', N'934118029', N'Entel', N'Router MON 30',
  N'REPETIDO: el Excel de campo da este mismo número al router MON 29. Verificar cuál chip lleva cada uno.'),
 (N'REPETIDO · Chip router CAM-PT-CH-02 · Pte Chao 02 · km 224+360', N'926820719', N'Entel', N'Router CAM-PT-CH-02',
  N'REPETIDO: el Excel de campo da este mismo número al módulo SOS 33. Verificar cuál chip lleva cada uno.');

DECLARE @max INT = (SELECT ISNULL(MAX(TRY_CAST(SUBSTRING(Codigo, LEN(Codigo) - CHARINDEX(N'-', REVERSE(Codigo)) + 2, 10) AS INT)), 0)
                    FROM dbo.InvActivo WHERE Codigo LIKE N'SRV-LM-%');
INSERT INTO dbo.InvActivo (Codigo, Nombre, CategoriaId, SedeId, InstaladoEnId, Estado, Criticidad, NumeroLinea, Operador, Moneda,
                           Notas, CreadoPorUsuarioId, CreadoEn, ModificadoEn, Eliminado)
SELECT N'SRV-LM-' + RIGHT(N'00' + CAST(@max + ROW_NUMBER() OVER (ORDER BY x.Nombre) AS NVARCHAR(10)), 3),
       x.Nombre, @cat, @sede, p.Id, N'Active', N'Medium', x.Numero, x.Operador, N'PEN', x.Nota, @usuario, @ahora, @ahora, 0
FROM @x x
JOIN dbo.InvActivo p ON p.Nombre = x.Padre AND p.Eliminado = 0 AND p.NumeroLinea IS NULL
WHERE NOT EXISTS (SELECT 1 FROM dbo.InvActivo a WHERE a.Eliminado = 0 AND a.Nombre = x.Nombre);
PRINT CONCAT('Lineas repetidas registradas: ', @@ROWCOUNT);
COMMIT;
