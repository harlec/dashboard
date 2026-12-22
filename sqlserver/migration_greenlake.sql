-- ================================================
--  migration_greenlake.sql
--  HPE GreenLake (API de dispositivos): garantía, fecha de fabricación, número de pieza y suscripción de los equipos.
--  1) Claves de la credencial de la plataforma GreenLake (se llenan en Admin → Configuración → Aruba Central).
--  2) Atributos nuevos de la clase Red: fabricacion, numeroParte, suscripcion, suscripcionVence (la garantía y la fecha de
--     compra ya son columnas). Idempotente.
-- ================================================
USE red;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
GO
INSERT INTO configuracion (clave, valor)
SELECT v.clave, v.valor FROM (VALUES
    (N'greenlake_emisor',        N''),
    (N'greenlake_client_id',     N''),
    (N'greenlake_client_secret', N'')
) v (clave, valor)
WHERE NOT EXISTS (SELECT 1 FROM configuracion c WHERE c.clave = v.clave);
PRINT CONCAT('Claves de GreenLake creadas: ', @@ROWCOUNT);
GO
DECLARE @nuevos TABLE (Orden INT, Def NVARCHAR(400), Clave NVARCHAR(40));
INSERT INTO @nuevos VALUES
 (1, N'{"clave":"fabricacion","etiqueta":"Fecha de fabricación","tipo":"fecha","origen":"json","orden":13}', N'fabricacion'),
 (2, N'{"clave":"numeroParte","etiqueta":"Número de pieza","tipo":"texto","origen":"json","orden":14}', N'numeroParte'),
 (3, N'{"clave":"suscripcion","etiqueta":"Suscripción Central","tipo":"texto","origen":"json","orden":15}', N'suscripcion'),
 (4, N'{"clave":"suscripcionVence","etiqueta":"Vence la suscripción","tipo":"fecha","origen":"json","orden":16}', N'suscripcionVence');
DECLARE @orden INT = 1, @def NVARCHAR(400), @clave NVARCHAR(40);
WHILE @orden <= 4
BEGIN
    SELECT @def = Def, @clave = Clave FROM @nuevos WHERE Orden = @orden;
    UPDATE dbo.InvClase SET AtributosDef = JSON_MODIFY(AtributosDef, 'append $', JSON_QUERY(@def))
    WHERE Clave = N'red' AND NOT EXISTS (SELECT 1 FROM OPENJSON(AtributosDef) j WHERE JSON_VALUE(j.value, '$.clave') = @clave);
    SET @orden += 1;
END
SELECT JSON_VALUE(j.value, '$.clave') clave, JSON_VALUE(j.value, '$.etiqueta') etiqueta, JSON_VALUE(j.value, '$.orden') orden
FROM dbo.InvClase c CROSS APPLY OPENJSON(c.AtributosDef) j WHERE c.Clave = N'red' AND CAST(JSON_VALUE(j.value, '$.orden') AS INT) >= 12;
GO
