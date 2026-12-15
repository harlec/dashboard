-- ================================================
--  migration_inventario_instalados.sql
--  Inventario: "Instalado en" (chip en router o modulo, equipo en poste o puente), operador de la linea
--  y categorias de puntos en carretera. Idempotente.
--  Requiere migration_inventario_lineas.sql. Correr ANTES de desplegar el backend.
--  ROLLBACK: ver migration_inventario_instalados_rollback.sql
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF COL_LENGTH('dbo.InvActivo','Operador') IS NULL
    ALTER TABLE dbo.InvActivo ADD Operador NVARCHAR(50) NULL;
GO
IF COL_LENGTH('dbo.InvActivo','InstaladoEnId') IS NULL
BEGIN
    ALTER TABLE dbo.InvActivo ADD InstaladoEnId INT NULL CONSTRAINT FK_InvActivo_InstaladoEn REFERENCES dbo.InvActivo(Id);
    EXEC(N'CREATE INDEX IX_InvActivo_InstaladoEn ON dbo.InvActivo (InstaladoEnId)');
    -- Categorias ya configuradas en Ajustes: se les agregan los campos nuevos (las demas los toman por defecto)
    UPDATE dbo.InvCategoria SET Campos = Campos + N',instaladoEn'
    WHERE Campos IS NOT NULL AND Tipo IN (N'Hardware', N'Network', N'Power') AND Campos NOT LIKE N'%instaladoEn%';
    UPDATE dbo.InvCategoria SET Campos = Campos + N',instaladoEn,operador'
    WHERE Campos IS NOT NULL AND Tipo = N'Service' AND Codigo = N'LM' AND Campos NOT LIKE N'%operador%';
    UPDATE dbo.InvCategoria SET Campos = N'instaladoEn,responsable,numeroLinea,operador,plan,centroCosto,costo'
    WHERE Campos IS NULL AND Tipo = N'Service' AND Codigo = N'LM';
END
GO
-- Puntos en carretera y modulo SOS. No piden fecha de compra, garantia ni costo
INSERT INTO dbo.InvCategoria (Tipo, Codigo, Nombre, Activo, Campos)
SELECT v.Tipo, v.Codigo, v.Nombre, 1, v.Campos
FROM (VALUES
    (N'Hardware', N'PSOS', N'Poste SOS',           N'zona,criticidad'),
    (N'Hardware', N'PMON', N'Poste de monitoreo',  N'zona,criticidad'),
    (N'Hardware', N'PTE',  N'Puente (punto de cámara)', N'zona,criticidad'),
    (N'Hardware', N'MSOS', N'Módulo SOS',          N'instaladoEn,criticidad,marca,modelo,serie,codigoInventario')
) v (Tipo, Codigo, Nombre, Campos)
WHERE NOT EXISTS (SELECT 1 FROM dbo.InvCategoria c WHERE c.Tipo = v.Tipo AND c.Codigo = v.Codigo);
GO
PRINT 'migration_inventario_instalados.sql OK';
GO
