-- ================================================
--  migration_inventario_cmdb_atributos.sql   (CMDB fase 4)
--  Amplia los atributos de cada clase con los mas usados en un inventario de TI y renombra
--  la clase "Campo y energia" a "ITS y energia". Solo cambia
--  InvClase.AtributosDef (que se ve en el formulario, el detalle y las columnas); no toca los activos.
--  Las 4 columnas de la vista por clase (en_lista) no cambian. Idempotente: reescribe la definicion.
--  "origen": col = columna propia de InvActivo, json = InvActivo.Atributos, rel = relacion.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @d TABLE (Clave NVARCHAR(20), Def NVARCHAR(MAX));
INSERT INTO @d VALUES
(N'cmp', N'[
 {"clave":"modelo","etiqueta":"Modelo","tipo":"texto","origen":"col","en_lista":1,"orden":1},
 {"clave":"serie","etiqueta":"Serie","tipo":"texto","origen":"col","en_lista":2,"orden":2,"obligatorio":true},
 {"clave":"so","etiqueta":"Sistema op.","tipo":"lista","origen":"json","opciones":["Windows 11 Pro","Windows 10 Pro","Windows 10 IoT","Windows Server 2022","Windows Server 2019","Ubuntu","Otro"],"en_lista":3,"orden":3},
 {"clave":"garantiaFin","etiqueta":"Garantía","tipo":"fecha","origen":"col","en_lista":4,"orden":4},
 {"clave":"marca","etiqueta":"Marca","tipo":"texto","origen":"col","orden":5},
 {"clave":"procesador","etiqueta":"Procesador","tipo":"texto","origen":"json","orden":6},
 {"clave":"ram","etiqueta":"RAM","tipo":"lista","origen":"json","opciones":["4 GB","8 GB","16 GB","32 GB","64 GB","128 GB"],"orden":7},
 {"clave":"disco","etiqueta":"Disco","tipo":"texto","origen":"json","orden":8},
 {"clave":"hostname","etiqueta":"Hostname","tipo":"texto","origen":"col","orden":9},
 {"clave":"ip","etiqueta":"IP","tipo":"texto","origen":"col","orden":10},
 {"clave":"mac","etiqueta":"MAC","tipo":"texto","origen":"col","orden":11},
 {"clave":"dominio","etiqueta":"Dominio","tipo":"texto","origen":"col","orden":12},
 {"clave":"aplicacion","etiqueta":"Aplicación principal","tipo":"texto","origen":"json","orden":13},
 {"clave":"ofimatica","etiqueta":"Ofimática","tipo":"lista","origen":"json","opciones":["Microsoft 365","Office 2021","Office 2019","LibreOffice","Ninguna"],"orden":14},
 {"clave":"antivirus","etiqueta":"Antivirus / EDR","tipo":"texto","origen":"json","orden":15},
 {"clave":"autologon","etiqueta":"Autologon","tipo":"bool","origen":"json","orden":16},
 {"clave":"fechaCompra","etiqueta":"Fecha de compra","tipo":"fecha","origen":"col","orden":17}]'),
(N'red', N'[
 {"clave":"marca","etiqueta":"Fabricante","tipo":"texto","origen":"col","en_lista":1,"orden":1},
 {"clave":"serie","etiqueta":"Serie","tipo":"texto","origen":"col","en_lista":2,"orden":2},
 {"clave":"ip","etiqueta":"IP gestión","tipo":"texto","origen":"col","en_lista":3,"orden":3},
 {"clave":"firmware","etiqueta":"Firmware","tipo":"texto","origen":"json","en_lista":4,"orden":4},
 {"clave":"modelo","etiqueta":"Modelo","tipo":"texto","origen":"col","orden":5},
 {"clave":"tipoEquipo","etiqueta":"Tipo de equipo","tipo":"lista","origen":"json","opciones":["Router 4G","Router","Switch L2","Switch L3","Firewall","Access point","Enlace / radio"],"orden":6},
 {"clave":"mac","etiqueta":"MAC","tipo":"texto","origen":"col","orden":7},
 {"clave":"puertos","etiqueta":"Puertos","tipo":"texto","origen":"json","orden":8},
 {"clave":"vlanGestion","etiqueta":"VLAN de gestión","tipo":"texto","origen":"json","orden":9},
 {"clave":"instalado_en","etiqueta":"Instalado en","tipo":"texto","origen":"rel","orden":10},
 {"clave":"fechaCompra","etiqueta":"Fecha de compra","tipo":"fecha","origen":"col","orden":11},
 {"clave":"garantiaFin","etiqueta":"Garantía","tipo":"fecha","origen":"col","orden":12}]'),
(N'tel', N'[
 {"clave":"numeroLinea","etiqueta":"Número","tipo":"texto","origen":"col","en_lista":1,"orden":1,"obligatorio":true},
 {"clave":"operador","etiqueta":"Operador","tipo":"lista","origen":"col","opciones":["Bitel","Claro","Entel","Movistar"],"en_lista":2,"orden":2},
 {"clave":"planTarifario","etiqueta":"Plan","tipo":"texto","origen":"col","en_lista":3,"orden":3},
 {"clave":"instalado_en","etiqueta":"Instalado en","tipo":"texto","origen":"rel","en_lista":4,"orden":4},
 {"clave":"iccid","etiqueta":"ICCID (chip)","tipo":"texto","origen":"json","orden":5},
 {"clave":"tipoLinea","etiqueta":"Tipo de línea","tipo":"lista","origen":"json","opciones":["Datos","Voz y datos","M2M / IoT"],"orden":6},
 {"clave":"centroCosto","etiqueta":"Centro de costo","tipo":"texto","origen":"col","orden":7},
 {"clave":"costo","etiqueta":"Costo mensual","tipo":"numero","origen":"col","orden":8},
 {"clave":"fechaActivacion","etiqueta":"Fecha de activación","tipo":"fecha","origen":"json","orden":9},
 {"clave":"finContrato","etiqueta":"Fin de contrato","tipo":"fecha","origen":"json","orden":10}]'),
(N'seg', N'[
 {"clave":"modelo","etiqueta":"Modelo","tipo":"texto","origen":"col","en_lista":1,"orden":1},
 {"clave":"funcion","etiqueta":"Función","tipo":"lista","origen":"json","opciones":["CCTV","OCR de placas","Lectura de tags","Conteo / clasificación"],"en_lista":2,"orden":2},
 {"clave":"ip","etiqueta":"IP","tipo":"texto","origen":"col","en_lista":3,"orden":3},
 {"clave":"grabacion","etiqueta":"Grabación","tipo":"texto","origen":"json","en_lista":4,"orden":4},
 {"clave":"marca","etiqueta":"Marca","tipo":"texto","origen":"col","orden":5},
 {"clave":"serie","etiqueta":"Serie","tipo":"texto","origen":"col","orden":6},
 {"clave":"mac","etiqueta":"MAC","tipo":"texto","origen":"col","orden":7},
 {"clave":"resolucion","etiqueta":"Resolución","tipo":"lista","origen":"json","opciones":["2 MP","4 MP","5 MP","8 MP / 4K"],"orden":8},
 {"clave":"firmware","etiqueta":"Firmware","tipo":"texto","origen":"json","orden":9},
 {"clave":"instalado_en","etiqueta":"Instalado en","tipo":"texto","origen":"rel","orden":10},
 {"clave":"garantiaFin","etiqueta":"Garantía","tipo":"fecha","origen":"col","orden":11}]'),
(N'sw', N'[
 {"clave":"tipoLicencia","etiqueta":"Tipo","tipo":"lista","origen":"json","opciones":["Licencia perpetua","Suscripción","Aplicación interna","Software libre"],"en_lista":1,"orden":1},
 {"clave":"licenciasTotal","etiqueta":"Licencias (total)","tipo":"numero","origen":"json","en_lista":2,"orden":2},
 {"clave":"proveedor","etiqueta":"Proveedor","tipo":"texto","origen":"json","en_lista":3,"orden":3},
 {"clave":"renovacion","etiqueta":"Renovación","tipo":"fecha","origen":"json","en_lista":4,"orden":4},
 {"clave":"version","etiqueta":"Versión","tipo":"texto","origen":"json","orden":5},
 {"clave":"modalidad","etiqueta":"Modalidad","tipo":"lista","origen":"json","opciones":["Por usuario","Por equipo","Por servidor / núcleo","Concurrente","Corporativa"],"orden":6},
 {"clave":"contrato","etiqueta":"N.º de contrato / pedido","tipo":"texto","origen":"json","orden":7},
 {"clave":"costo","etiqueta":"Costo","tipo":"numero","origen":"col","orden":8},
 {"clave":"centroCosto","etiqueta":"Centro de costo","tipo":"texto","origen":"col","orden":9}]'),
(N'cam', N'[
 {"clave":"marca","etiqueta":"Marca","tipo":"texto","origen":"col","en_lista":1,"orden":1},
 {"clave":"modelo","etiqueta":"Modelo","tipo":"texto","origen":"col","en_lista":2,"orden":2},
 {"clave":"serie","etiqueta":"Serie","tipo":"texto","origen":"col","en_lista":3,"orden":3},
 {"clave":"instalado_en","etiqueta":"Instalado en","tipo":"texto","origen":"rel","en_lista":4,"orden":4},
 {"clave":"imei","etiqueta":"IMEI","tipo":"texto","origen":"json","orden":5},
 {"clave":"firmware","etiqueta":"Firmware","tipo":"texto","origen":"json","orden":6},
 {"clave":"capacidad","etiqueta":"Capacidad (kVA / Ah)","tipo":"texto","origen":"json","orden":7},
 {"clave":"autonomia","etiqueta":"Autonomía","tipo":"texto","origen":"json","orden":8},
 {"clave":"alimentacion","etiqueta":"Alimentación","tipo":"lista","origen":"json","opciones":["Red eléctrica","Solar","Solar + batería","Batería"],"orden":9},
 {"clave":"fechaInstalacion","etiqueta":"Fecha de instalación","tipo":"fecha","origen":"json","orden":10},
 {"clave":"garantiaFin","etiqueta":"Garantía","tipo":"fecha","origen":"col","orden":11}]');

UPDATE k SET AtributosDef = d.Def
FROM dbo.InvClase k JOIN @d d ON d.Clave = k.Clave
WHERE k.AtributosDef <> d.Def;
PRINT CONCAT('Clases actualizadas: ', @@ROWCOUNT);

-- "Campo y energía" pasa a llamarse "ITS y energía" (postes SOS, cámaras de puente, módulos CAPE, UPS…)
UPDATE dbo.InvClase SET Nombre = N'ITS y energía' WHERE Clave = N'cam' AND Nombre <> N'ITS y energía';

SELECT k.Nombre, (SELECT COUNT(*) FROM OPENJSON(k.AtributosDef)) AS Atributos FROM dbo.InvClase k ORDER BY k.Orden;
COMMIT;
GO
