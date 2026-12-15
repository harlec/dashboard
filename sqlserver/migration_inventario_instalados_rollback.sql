-- Revierte migration_inventario_instalados.sql. Borra las relaciones "Instalado en" y los operadores.
-- Las categorias nuevas solo se eliminan si no tienen activos.
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF COL_LENGTH('dbo.InvActivo','InstaladoEnId') IS NOT NULL
BEGIN
    DROP INDEX IF EXISTS IX_InvActivo_InstaladoEn ON dbo.InvActivo;
    ALTER TABLE dbo.InvActivo DROP CONSTRAINT IF EXISTS FK_InvActivo_InstaladoEn;
    ALTER TABLE dbo.InvActivo DROP COLUMN InstaladoEnId;
END
GO
IF COL_LENGTH('dbo.InvActivo','Operador') IS NOT NULL
    ALTER TABLE dbo.InvActivo DROP COLUMN Operador;
GO
UPDATE dbo.InvCategoria SET Campos = REPLACE(REPLACE(REPLACE(Campos, N'instaladoEn,', N''), N',instaladoEn', N''), N',operador', N'')
WHERE Campos IS NOT NULL;
GO
DELETE c FROM dbo.InvCategoria c
WHERE c.Tipo = N'Hardware' AND c.Codigo IN (N'PSOS', N'PMON', N'PTE', N'MSOS')
  AND NOT EXISTS (SELECT 1 FROM dbo.InvActivo a WHERE a.CategoriaId = c.Id);
GO
