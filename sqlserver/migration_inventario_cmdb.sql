-- ================================================
--  migration_inventario_cmdb.sql   (Inventario -> CMDB de TI, fase 1)
--
--  MODO PRUEBA por defecto: con #cfg = 0 hace todo dentro de una transaccion, imprime el reporte
--  y al final DESHACE (ROLLBACK). Para ejecutar de verdad, cambiar el valor de #cfg (INSERT INTO #cfg VALUES (1)).
--
--  Que hace:
--    1. Tablas nuevas: InvClase (clases y definicion de atributos), InvRelacionTipo, InvRelacion, InvHistorial.
--    2. InvCategoria.ClaseId; InvActivo.ZonaTexto, Atributos (JSON), PosibleDuplicado, CustodioArea.
--    3. Siembra clases, tipos de relacion y asigna cada categoria a su clase.
--    4. Estado:      Active -> En uso, Inactive -> En stock, Under Maintenance -> En reparacion, Retired -> Retirado.
--       Criticidad:  Critical y High -> Alta, Medium -> Media, Low -> Baja.
--    5. Separa el nombre concatenado de los puntos de campo y de sus lineas ("Chip router MON 32 · km 530+350 · Centro")
--       en nombre + zona; quita el prefijo REPETIDO y marca PosibleDuplicado (tambien por numero de linea o serie iguales).
--    6. Los routers/modulos de un punto heredan la zona del punto.
--    7. Copia InstaladoEnId -> "instalado_en" y HostId -> "corre_en" a InvRelacion (las columnas se conservan).
--  No se renumeran codigos ni se borra nada. Idempotente (se puede correr varias veces).
--  Respaldar la base antes de ejecutar con #cfg = 1.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
-- <<<<<< 0 = prueba (deshace todo, tambien las tablas)    1 = ejecutar de verdad
CREATE TABLE #cfg (Aplicar BIT NOT NULL);
INSERT INTO #cfg VALUES (0);

BEGIN TRANSACTION;

-- ---------- 1. Tablas ----------
IF OBJECT_ID(N'dbo.InvClase') IS NULL
    CREATE TABLE dbo.InvClase (
        Id            INT IDENTITY PRIMARY KEY,
        Clave         NVARCHAR(20)  NOT NULL,
        Nombre        NVARCHAR(80)  NOT NULL,
        Orden         INT           NOT NULL DEFAULT 0,
        AtributosDef  NVARCHAR(MAX) NOT NULL CHECK (ISJSON(AtributosDef) = 1),
        Activo        BIT           NOT NULL DEFAULT 1
    );
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_InvClase_Clave')
    CREATE UNIQUE INDEX UX_InvClase_Clave ON dbo.InvClase (Clave);

IF OBJECT_ID(N'dbo.InvRelacionTipo') IS NULL
    CREATE TABLE dbo.InvRelacionTipo (
        Id       INT IDENTITY PRIMARY KEY,
        Clave    NVARCHAR(30) NOT NULL,
        Directo  NVARCHAR(60) NOT NULL,
        Inverso  NVARCHAR(60) NOT NULL
    );
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_InvRelacionTipo_Clave')
    CREATE UNIQUE INDEX UX_InvRelacionTipo_Clave ON dbo.InvRelacionTipo (Clave);

IF OBJECT_ID(N'dbo.InvRelacion') IS NULL
    CREATE TABLE dbo.InvRelacion (
        Id           INT IDENTITY PRIMARY KEY,
        OrigenId     INT NOT NULL REFERENCES dbo.InvActivo(Id),
        DestinoId    INT NULL REFERENCES dbo.InvActivo(Id),
        DestinoTexto NVARCHAR(150) NULL,
        TipoId       INT NOT NULL REFERENCES dbo.InvRelacionTipo(Id),
        CreadoEn     DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_InvRelacion_Origen')
    CREATE INDEX IX_InvRelacion_Origen ON dbo.InvRelacion (OrigenId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_InvRelacion_Destino')
    CREATE INDEX IX_InvRelacion_Destino ON dbo.InvRelacion (DestinoId);

IF OBJECT_ID(N'dbo.InvHistorial') IS NULL
    CREATE TABLE dbo.InvHistorial (
        Id        BIGINT IDENTITY PRIMARY KEY,
        ActivoId  INT NOT NULL REFERENCES dbo.InvActivo(Id),
        Usuario   NVARCHAR(80) NOT NULL,
        Accion    NVARCHAR(30) NOT NULL,       -- alta | edicion | cambio_estado | reasignacion | retiro
        Detalle   NVARCHAR(MAX) NULL,          -- JSON {campo: [antes, despues]}
        Fecha     DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_InvHistorial_Activo')
    CREATE INDEX IX_InvHistorial_Activo ON dbo.InvHistorial (ActivoId, Fecha DESC);

-- ---------- 2. Columnas nuevas ----------
IF COL_LENGTH(N'dbo.InvCategoria', N'ClaseId') IS NULL
    ALTER TABLE dbo.InvCategoria ADD ClaseId INT NULL;
IF COL_LENGTH(N'dbo.InvActivo', N'ZonaTexto') IS NULL
    ALTER TABLE dbo.InvActivo ADD ZonaTexto NVARCHAR(120) NULL;
IF COL_LENGTH(N'dbo.InvActivo', N'Atributos') IS NULL
    ALTER TABLE dbo.InvActivo ADD Atributos NVARCHAR(MAX) NULL;
IF COL_LENGTH(N'dbo.InvActivo', N'PosibleDuplicado') IS NULL
    ALTER TABLE dbo.InvActivo ADD PosibleDuplicado BIT NOT NULL CONSTRAINT DF_InvActivo_PosibleDuplicado DEFAULT 0;
IF COL_LENGTH(N'dbo.InvActivo', N'CustodioArea') IS NULL
    ALTER TABLE dbo.InvActivo ADD CustodioArea NVARCHAR(80) NULL;
GO
-- (otro lote: las columnas recien creadas ya se pueden usar; la transaccion sigue abierta)
EXEC (N'
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N''FK_InvCategoria_Clase'')
    ALTER TABLE dbo.InvCategoria ADD CONSTRAINT FK_InvCategoria_Clase FOREIGN KEY (ClaseId) REFERENCES dbo.InvClase(Id);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N''CK_InvActivo_Atributos'')
    ALTER TABLE dbo.InvActivo ADD CONSTRAINT CK_InvActivo_Atributos CHECK (Atributos IS NULL OR ISJSON(Atributos) = 1);
');

-- ---------- 3. Clases, tipos de relacion ----------
-- "origen": col = columna propia de InvActivo, json = dentro de Atributos, rel = sale de las relaciones.
-- "en_lista": posicion (1-4) de la columna en la vista por clase.
DECLARE @cmp NVARCHAR(MAX) = N'[
 {"clave":"modelo","etiqueta":"Modelo","tipo":"texto","origen":"col","en_lista":1,"orden":1},
 {"clave":"serie","etiqueta":"Serie","tipo":"texto","origen":"col","en_lista":2,"orden":2,"obligatorio":true},
 {"clave":"so","etiqueta":"Sistema op.","tipo":"lista","origen":"json","opciones":["Windows 11 Pro","Windows 10 IoT","Windows Server","Ubuntu"],"en_lista":3,"orden":3},
 {"clave":"garantiaFin","etiqueta":"Garantía","tipo":"fecha","origen":"col","en_lista":4,"orden":4},
 {"clave":"procesadorRam","etiqueta":"Procesador / RAM","tipo":"texto","origen":"json","orden":5},
 {"clave":"disco","etiqueta":"Disco","tipo":"texto","origen":"json","orden":6},
 {"clave":"hostname","etiqueta":"Hostname","tipo":"texto","origen":"col","orden":7},
 {"clave":"ip","etiqueta":"IP","tipo":"texto","origen":"col","orden":8},
 {"clave":"aplicacion","etiqueta":"Aplicación","tipo":"texto","origen":"json","orden":9},
 {"clave":"autologon","etiqueta":"Autologon","tipo":"bool","origen":"json","orden":10}]';
DECLARE @red NVARCHAR(MAX) = N'[
 {"clave":"marca","etiqueta":"Fabricante","tipo":"texto","origen":"col","en_lista":1,"orden":1},
 {"clave":"serie","etiqueta":"Serie","tipo":"texto","origen":"col","en_lista":2,"orden":2},
 {"clave":"ip","etiqueta":"IP gestión","tipo":"texto","origen":"col","en_lista":3,"orden":3},
 {"clave":"firmware","etiqueta":"Firmware","tipo":"texto","origen":"json","en_lista":4,"orden":4},
 {"clave":"modelo","etiqueta":"Modelo","tipo":"texto","origen":"col","orden":5},
 {"clave":"puertos","etiqueta":"Puertos","tipo":"texto","origen":"json","orden":6}]';
DECLARE @tel NVARCHAR(MAX) = N'[
 {"clave":"numeroLinea","etiqueta":"Número","tipo":"texto","origen":"col","en_lista":1,"orden":1,"obligatorio":true},
 {"clave":"operador","etiqueta":"Operador","tipo":"lista","origen":"col","opciones":["Bitel","Claro","Entel","Movistar"],"en_lista":2,"orden":2},
 {"clave":"planTarifario","etiqueta":"Plan","tipo":"texto","origen":"col","en_lista":3,"orden":3},
 {"clave":"instalado_en","etiqueta":"Instalado en","tipo":"texto","origen":"rel","en_lista":4,"orden":4},
 {"clave":"iccid","etiqueta":"ICCID","tipo":"texto","origen":"json","orden":5}]';
DECLARE @seg NVARCHAR(MAX) = N'[
 {"clave":"modelo","etiqueta":"Modelo","tipo":"texto","origen":"col","en_lista":1,"orden":1},
 {"clave":"funcion","etiqueta":"Función","tipo":"lista","origen":"json","opciones":["CCTV","OCR de placas","Lectura de tags"],"en_lista":2,"orden":2},
 {"clave":"ip","etiqueta":"IP","tipo":"texto","origen":"col","en_lista":3,"orden":3},
 {"clave":"grabacion","etiqueta":"Grabación","tipo":"texto","origen":"json","en_lista":4,"orden":4},
 {"clave":"serie","etiqueta":"Serie","tipo":"texto","origen":"col","orden":5}]';
DECLARE @sw NVARCHAR(MAX) = N'[
 {"clave":"tipoLicencia","etiqueta":"Tipo","tipo":"lista","origen":"json","opciones":["Licencia","Suscripción","Aplicación"],"en_lista":1,"orden":1},
 {"clave":"licenciasTotal","etiqueta":"Licencias (total)","tipo":"numero","origen":"json","en_lista":2,"orden":2},
 {"clave":"proveedor","etiqueta":"Proveedor","tipo":"texto","origen":"json","en_lista":3,"orden":3},
 {"clave":"renovacion","etiqueta":"Renovación","tipo":"fecha","origen":"json","en_lista":4,"orden":4}]';
DECLARE @cam NVARCHAR(MAX) = N'[
 {"clave":"marca","etiqueta":"Marca","tipo":"texto","origen":"col","en_lista":1,"orden":1},
 {"clave":"modelo","etiqueta":"Modelo","tipo":"texto","origen":"col","en_lista":2,"orden":2},
 {"clave":"serie","etiqueta":"Serie","tipo":"texto","origen":"col","en_lista":3,"orden":3},
 {"clave":"instalado_en","etiqueta":"Instalado en","tipo":"texto","origen":"rel","en_lista":4,"orden":4}]';

MERGE dbo.InvClase AS d
USING (VALUES
    (N'cmp', N'Cómputo',               1, @cmp),
    (N'red', N'Red',                   2, @red),
    (N'tel', N'Telecom',               3, @tel),
    (N'seg', N'Seguridad',             4, @seg),
    (N'sw',  N'Software y licencias',  5, @sw),
    (N'cam', N'Campo y energía',       6, @cam)
) AS o (Clave, Nombre, Orden, Def) ON d.Clave = o.Clave
WHEN NOT MATCHED THEN INSERT (Clave, Nombre, Orden, AtributosDef) VALUES (o.Clave, o.Nombre, o.Orden, o.Def);

INSERT INTO dbo.InvRelacionTipo (Clave, Directo, Inverso)
SELECT v.Clave, v.Directo, v.Inverso FROM (VALUES
    (N'instalado_en',      N'Instalado en',     N'Tiene instalado'),
    (N'corre_en',          N'Corre en',         N'Aloja'),
    (N'depende_de',        N'Depende de',       N'Es requerido por'),
    (N'conecta_a',         N'Conecta a',        N'Conectado desde'),
    (N'licencia_asignada', N'Licencia asignada a', N'Tiene licencia')
) v (Clave, Directo, Inverso)
WHERE NOT EXISTS (SELECT 1 FROM dbo.InvRelacionTipo t WHERE t.Clave = v.Clave);

-- Categoria -> clase (solo las que aun no tienen)
UPDATE c SET ClaseId = k.Id
FROM dbo.InvCategoria c
JOIN (VALUES
    (N'Hardware', N'SRV', N'cmp'), (N'Hardware', N'PC', N'cmp'), (N'Hardware', N'NB', N'cmp'), (N'Hardware', N'PRN', N'cmp'),
    (N'Network',  N'SW',  N'red'), (N'Network',  N'RTR', N'red'), (N'Network',  N'FW', N'red'), (N'Network', N'AP', N'red'), (N'Network', N'LNK', N'red'),
    (N'Service',  N'LM',  N'tel'),
    (N'Hardware', N'CAM', N'seg'), (N'Hardware', N'OCR', N'seg'),
    (N'License',  N'SW',  N'sw'),  (N'Service',  N'APP', N'sw'),
    (N'Hardware', N'SOS', N'cam'), (N'Hardware', N'BAR', N'cam'), (N'Hardware', N'DSP', N'cam'),
    (N'Hardware', N'PSOS', N'cam'), (N'Hardware', N'PMON', N'cam'), (N'Hardware', N'PTE', N'cam'), (N'Hardware', N'MSOS', N'cam'),
    (N'Power',    N'UPS', N'cam'), (N'Power',    N'GEN', N'cam')
) m (Tipo, Cat, Clase) ON m.Tipo = c.Tipo AND m.Cat = c.Codigo
JOIN dbo.InvClase k ON k.Clave = m.Clase
WHERE c.ClaseId IS NULL;

-- Las que se crearon en Ajustes y no estan en la lista: por su tipo (Hardware y Service se revisan a mano)
UPDATE c SET ClaseId = k.Id
FROM dbo.InvCategoria c
JOIN dbo.InvClase k ON k.Clave = CASE c.Tipo WHEN N'Network' THEN N'red' WHEN N'License' THEN N'sw' WHEN N'Power' THEN N'cam' END
WHERE c.ClaseId IS NULL;

-- ---------- 4. Estado y criticidad ----------
CREATE TABLE #antes (Que NVARCHAR(20), Antes NVARCHAR(40), Despues NVARCHAR(40), N INT);
INSERT INTO #antes
SELECT N'Estado', Estado, CASE Estado WHEN N'Active' THEN N'En uso' WHEN N'Inactive' THEN N'En stock'
                                      WHEN N'Under Maintenance' THEN N'En reparación' WHEN N'Retired' THEN N'Retirado' ELSE Estado END, COUNT(*)
FROM dbo.InvActivo GROUP BY Estado;
INSERT INTO #antes
SELECT N'Criticidad', Criticidad, CASE Criticidad WHEN N'Critical' THEN N'Alta' WHEN N'High' THEN N'Alta'
                                                  WHEN N'Medium' THEN N'Media' WHEN N'Low' THEN N'Baja' ELSE Criticidad END, COUNT(*)
FROM dbo.InvActivo GROUP BY Criticidad;

UPDATE dbo.InvActivo SET Estado = CASE Estado WHEN N'Active' THEN N'En uso' WHEN N'Inactive' THEN N'En stock'
                                              WHEN N'Under Maintenance' THEN N'En reparación' WHEN N'Retired' THEN N'Retirado' ELSE Estado END
WHERE Estado IN (N'Active', N'Inactive', N'Under Maintenance', N'Retired');
UPDATE dbo.InvActivo SET Criticidad = CASE Criticidad WHEN N'Critical' THEN N'Alta' WHEN N'High' THEN N'Alta'
                                                      WHEN N'Medium' THEN N'Media' WHEN N'Low' THEN N'Baja' ELSE Criticidad END
WHERE Criticidad IN (N'Critical', N'High', N'Medium', N'Low');

EXEC (N'
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N''CK_InvActivo_Estado'')
    ALTER TABLE dbo.InvActivo ADD CONSTRAINT CK_InvActivo_Estado CHECK (Estado IN (N''En uso'', N''En stock'', N''En reparación'', N''Retirado''));
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N''CK_InvActivo_Criticidad'')
    ALTER TABLE dbo.InvActivo ADD CONSTRAINT CK_InvActivo_Criticidad CHECK (Criticidad IN (N''Alta'', N''Media'', N''Baja''));
');

-- ---------- 5. Nombre concatenado -> nombre + zona ----------
-- Alcance: los puntos de campo (poste SOS, poste de monitoreo, puente) y las lineas de campo
-- ("Chip ..." / "REPETIDO ..." instaladas en un equipo). Nada mas se toca.
CREATE TABLE #parse (Id INT PRIMARY KEY, Codigo NVARCHAR(30), Antes NVARCHAR(150), Nombre NVARCHAR(150), Zona NVARCHAR(120), Repetido BIT, SinSeparador BIT);
INSERT INTO #parse (Id, Codigo, Antes, Nombre, Zona, Repetido, SinSeparador)
SELECT a.Id, a.Codigo, a.Nombre,
       CASE WHEN CHARINDEX(N' · ', b.Base) > 0 THEN LEFT(b.Base, CHARINDEX(N' · ', b.Base) - 1) ELSE b.Base END,
       CASE WHEN CHARINDEX(N' · ', b.Base) > 0 THEN SUBSTRING(b.Base, CHARINDEX(N' · ', b.Base) + 3, 120) END,
       b.Rep,
       CASE WHEN CHARINDEX(N' · ', b.Base) > 0 THEN 0 ELSE 1 END
FROM dbo.InvActivo a
JOIN dbo.InvCategoria c ON c.Id = a.CategoriaId
CROSS APPLY (SELECT CASE WHEN a.Nombre LIKE N'REPETIDO · %' THEN SUBSTRING(a.Nombre, LEN(N'REPETIDO · ') + 2, 150) ELSE a.Nombre END AS Base,
                    CASE WHEN a.Nombre LIKE N'REPETIDO · %' THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS Rep) b
WHERE a.Eliminado = 0
  AND (c.Codigo IN (N'PSOS', N'PMON', N'PTE')
       OR (a.NumeroLinea IS NOT NULL AND a.InstaladoEnId IS NOT NULL AND (a.Nombre LIKE N'Chip %' OR a.Nombre LIKE N'REPETIDO · %')));

UPDATE a SET Nombre = p.Nombre, ZonaTexto = ISNULL(p.Zona, a.ZonaTexto), PosibleDuplicado = CASE WHEN p.Repetido = 1 THEN 1 ELSE a.PosibleDuplicado END
FROM dbo.InvActivo a JOIN #parse p ON p.Id = a.Id
WHERE p.SinSeparador = 0 OR p.Repetido = 1;

-- Los routers y modulos de un punto heredan su zona
CREATE TABLE #hereda (Id INT PRIMARY KEY, Zona NVARCHAR(120));
INSERT INTO #hereda
SELECT h.Id, p.ZonaTexto
FROM dbo.InvActivo h
JOIN dbo.InvActivo p ON p.Id = h.InstaladoEnId AND p.Eliminado = 0
JOIN dbo.InvCategoria pc ON pc.Id = p.CategoriaId AND pc.Codigo IN (N'PSOS', N'PMON', N'PTE')
WHERE h.Eliminado = 0 AND h.NumeroLinea IS NULL AND h.ZonaTexto IS NULL AND p.ZonaTexto IS NOT NULL;
UPDATE a SET ZonaTexto = h.Zona FROM dbo.InvActivo a JOIN #hereda h ON h.Id = a.Id;

-- ---------- 6. Duplicados por numero de linea o serie ----------
UPDATE a SET PosibleDuplicado = 1
FROM dbo.InvActivo a
WHERE a.Eliminado = 0 AND a.PosibleDuplicado = 0
  AND ((a.NumeroLinea IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.InvActivo b WHERE b.Id <> a.Id AND b.Eliminado = 0 AND b.NumeroLinea = a.NumeroLinea))
    OR (a.Serie IS NOT NULL AND LTRIM(RTRIM(a.Serie)) <> N'' AND EXISTS (SELECT 1 FROM dbo.InvActivo b WHERE b.Id <> a.Id AND b.Eliminado = 0 AND b.Serie = a.Serie)));

-- ---------- 7. Relaciones desde InstaladoEnId y HostId ----------
INSERT INTO dbo.InvRelacion (OrigenId, DestinoId, TipoId)
SELECT a.Id, a.InstaladoEnId, t.Id
FROM dbo.InvActivo a CROSS JOIN dbo.InvRelacionTipo t
WHERE t.Clave = N'instalado_en' AND a.InstaladoEnId IS NOT NULL AND a.Eliminado = 0
  AND NOT EXISTS (SELECT 1 FROM dbo.InvRelacion r WHERE r.OrigenId = a.Id AND r.DestinoId = a.InstaladoEnId AND r.TipoId = t.Id);
INSERT INTO dbo.InvRelacion (OrigenId, DestinoId, TipoId)
SELECT a.Id, a.HostId, t.Id
FROM dbo.InvActivo a CROSS JOIN dbo.InvRelacionTipo t
WHERE t.Clave = N'corre_en' AND a.HostId IS NOT NULL AND a.Eliminado = 0
  AND NOT EXISTS (SELECT 1 FROM dbo.InvRelacion r WHERE r.OrigenId = a.Id AND r.DestinoId = a.HostId AND r.TipoId = t.Id);

-- ================== REPORTE ==================
PRINT N'=== 1. Resumen ===';
SELECT N'Activos vigentes' AS Concepto, COUNT(*) AS Cantidad FROM dbo.InvActivo WHERE Eliminado = 0
UNION ALL SELECT N'Activos eliminados (no se tocan)', COUNT(*) FROM dbo.InvActivo WHERE Eliminado = 1
UNION ALL SELECT N'Nombres separados en nombre + zona', COUNT(*) FROM #parse WHERE SinSeparador = 0
UNION ALL SELECT N'En alcance sin separador " · " (no se separan)', COUNT(*) FROM #parse WHERE SinSeparador = 1
UNION ALL SELECT N'Prefijo REPETIDO quitado', COUNT(*) FROM #parse WHERE Repetido = 1
UNION ALL SELECT N'Marcados posible duplicado (total)', COUNT(*) FROM dbo.InvActivo WHERE PosibleDuplicado = 1
UNION ALL SELECT N'Zona heredada del punto', COUNT(*) FROM #hereda
UNION ALL SELECT N'Relaciones instalado_en', COUNT(*) FROM dbo.InvRelacion r JOIN dbo.InvRelacionTipo t ON t.Id = r.TipoId WHERE t.Clave = N'instalado_en'
UNION ALL SELECT N'Relaciones corre_en', COUNT(*) FROM dbo.InvRelacion r JOIN dbo.InvRelacionTipo t ON t.Id = r.TipoId WHERE t.Clave = N'corre_en';

PRINT N'=== 2. Estado y criticidad: antes -> despues ===';
SELECT Que, Antes, Despues, N FROM #antes ORDER BY Que, N DESC;

PRINT N'=== 3. Activos por clase ===';
SELECT ISNULL(k.Nombre, N'(SIN CLASE)') AS Clase, COUNT(*) AS Activos
FROM dbo.InvActivo a JOIN dbo.InvCategoria c ON c.Id = a.CategoriaId LEFT JOIN dbo.InvClase k ON k.Id = c.ClaseId
WHERE a.Eliminado = 0 GROUP BY k.Nombre ORDER BY 2 DESC;

PRINT N'=== 4. Categorias SIN clase (solo salen en "Todos"; asignarlas en Ajustes o aqui) ===';
SELECT c.Tipo, c.Codigo, c.Nombre, (SELECT COUNT(*) FROM dbo.InvActivo a WHERE a.CategoriaId = c.Id AND a.Eliminado = 0) AS Activos
FROM dbo.InvCategoria c WHERE c.ClaseId IS NULL;

PRINT N'=== 5. No se pudo separar (en alcance, sin " · " en el nombre) ===';
SELECT Codigo, Antes AS Nombre FROM #parse WHERE SinSeparador = 1;

PRINT N'=== 6. Posibles duplicados ===';
SELECT a.Codigo, a.Nombre, a.NumeroLinea, a.Serie,
       CASE WHEN a.NumeroLinea IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.InvActivo b WHERE b.Id <> a.Id AND b.Eliminado = 0 AND b.NumeroLinea = a.NumeroLinea) THEN N'numero de linea repetido'
            WHEN a.Serie IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.InvActivo b WHERE b.Id <> a.Id AND b.Eliminado = 0 AND b.Serie = a.Serie) THEN N'serie repetida'
            ELSE N'marcado REPETIDO en el Excel de campo' END AS Motivo
FROM dbo.InvActivo a WHERE a.PosibleDuplicado = 1 AND a.Eliminado = 0 ORDER BY a.NumeroLinea, a.Serie, a.Codigo;

PRINT N'=== 7. Muestra de nombres separados (antes -> nombre | zona) ===';
SELECT TOP 40 Codigo, Antes, Nombre, Zona FROM #parse WHERE SinSeparador = 0 ORDER BY Codigo;

PRINT N'=== 8. Activos en alcance cuyo padre (InstaladoEnId) esta eliminado o no existe ===';
SELECT a.Codigo, a.Nombre FROM dbo.InvActivo a
WHERE a.Eliminado = 0 AND a.InstaladoEnId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.InvActivo p WHERE p.Id = a.InstaladoEnId AND p.Eliminado = 0);

DECLARE @Aplicar BIT = (SELECT Aplicar FROM #cfg);
IF @Aplicar = 1
BEGIN
    COMMIT;
    PRINT N'>>> APLICADO.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT N'>>> PRUEBA (dry-run): se deshizo todo. Para ejecutar de verdad, poner 1 en #cfg.';
END
GO
