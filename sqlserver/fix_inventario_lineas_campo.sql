-- ================================================
--  fix_inventario_lineas_campo.sql
--  Alinea las 141 lineas de postes SOS, monitoreo y puentes con el Excel
--  "Registro de comunicaciones de campo" (fuente real): nombre con ubicacion, operador y equipo donde van.
--  Solo cambia Nombre, Operador e InstaladoEnId. No toca plan, costo, responsable ni estado.
--  Ademas: las lineas "Camara puente" cuyo numero no figura en el Excel se renombran para revisarlas,
--  y a las lineas personales sin operador se les pone el del plan (los planes Empresa CORP/Plus/+ son de Entel).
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
DECLARE @x TABLE (Nombre NVARCHAR(200), Numero NVARCHAR(20), Operador NVARCHAR(50), Padre NVARCHAR(200));
INSERT INTO @x VALUES
  (N'Chip módulo SOS 01 · km 206+700 · S/N-S',N'926828740',N'Entel',N'Módulo CAPE SOS 01'),
  (N'Chip router SOS 01 · km 206+700 · S/N-S',N'934212253',N'Entel',N'Router SOS 01'),
  (N'Chip módulo SOS 02 · km 214+800 · S/N-S',N'926805109',N'Entel',N'Módulo CAPE SOS 02'),
  (N'Chip router SOS 02 · km 214+800 · S/N-S',N'934229486',N'Entel',N'Router SOS 02'),
  (N'Chip módulo SOS 03 · km 225+500 · N/S-N',N'926838476',N'Entel',N'Módulo CAPE SOS 03'),
  (N'Chip router SOS 03 · km 225+500 · N/S-N',N'934211191',N'Entel',N'Router SOS 03'),
  (N'Chip módulo SOS 04 · km 235+000 · N/S-N',N'957075019',N'Claro',N'Módulo CAPE SOS 04'),
  (N'Chip router SOS 04 · km 235+000 · N/S-N',N'934213892',N'Entel',N'Router SOS 04'),
  (N'Chip módulo SOS 05 · km 245+000 · N/S-N',N'936947679',N'Entel',N'Módulo CAPE SOS 05'),
  (N'Chip router SOS 05 · km 245+000 · N/S-N',N'934228714',N'Entel',N'Router SOS 05'),
  (N'Chip módulo SOS 06 · km 254+000 · S/N-S',N'926834778',N'Entel',N'Módulo CAPE SOS 06'),
  (N'Chip router SOS 06 · km 254+000 · S/N-S',N'936859079',N'Entel',N'Router SOS 06'),
  (N'Chip módulo SOS 07 · km 265+800 · N/S-N',N'957074996',N'Claro',N'Módulo CAPE SOS 07'),
  (N'Chip router SOS 07 · km 265+800 · N/S-N',N'934241976',N'Entel',N'Router SOS 07'),
  (N'Chip módulo SOS 08 · km 275+000 · N/S-N',N'957074998',N'Claro',N'Módulo CAPE SOS 08'),
  (N'Chip router SOS 08 · km 275+000 · N/S-N',N'934246244',N'Entel',N'Router SOS 08'),
  (N'Chip módulo SOS 09 · km 285+700 · N/S-N',N'926839549',N'Entel',N'Módulo CAPE SOS 09'),
  (N'Chip router SOS 09 · km 285+700 · N/S-N',N'934110293',N'Entel',N'Router SOS 09'),
  (N'Chip módulo SOS 10 · km 295+000 · N/S-N',N'936796856',N'Entel',N'Módulo CAPE SOS 10'),
  (N'Chip router SOS 10 · km 295+000 · N/S-N',N'934175587',N'Entel',N'Router SOS 10'),
  (N'Chip módulo SOS 11 · km 305+000 · N/S-N',N'926830954',N'Entel',N'Módulo CAPE SOS 11'),
  (N'Chip router SOS 11 · km 305+000 · N/S-N',N'934139821',N'Entel',N'Router SOS 11'),
  (N'Chip módulo SOS 12 · km 315+000 · S/N-S',N'953760073',N'Claro',N'Módulo CAPE SOS 12'),
  (N'Chip router SOS 12 · km 315+000 · S/N-S',N'934179371',N'Entel',N'Router SOS 12'),
  (N'Chip módulo SOS 13 · km 325+000 · N/S-N',N'936868818',N'Entel',N'Módulo CAPE SOS 13'),
  (N'Chip router SOS 13 · km 325+000 · N/S-N',N'934170024',N'Entel',N'Router SOS 13'),
  (N'Chip módulo SOS 14 · km 335+000 · N/S-N',N'936808250',N'Entel',N'Módulo CAPE SOS 14'),
  (N'Chip router SOS 14 · km 335+000 · N/S-N',N'934195009',N'Entel',N'Router SOS 14'),
  (N'Chip módulo SOS 15 · km 345+000 · N/S-N',N'936858859',N'Entel',N'Módulo CAPE SOS 15'),
  (N'Chip router SOS 15 · km 345+000 · N/S-N',N'934156199',N'Entel',N'Router SOS 15'),
  (N'Chip módulo SOS 16 · km 355+000 · S/N-S',N'936826367',N'Entel',N'Módulo CAPE SOS 16'),
  (N'Chip router SOS 16 · km 355+000 · S/N-S',N'934144385',N'Entel',N'Router SOS 16'),
  (N'Chip módulo SOS 17 · km 365+000 · N/S-N',N'937214805',N'Entel',N'Módulo CAPE SOS 17'),
  (N'Chip router SOS 17 · km 365+000 · N/S-N',N'934134355',N'Entel',N'Router SOS 17'),
  (N'Chip módulo SOS 18 · km 375+000 · N/S-N',N'936852705',N'Entel',N'Módulo CAPE SOS 18'),
  (N'Chip router SOS 18 · km 375+000 · N/S-N',N'934175022',N'Entel',N'Router SOS 18'),
  (N'Chip módulo SOS 19 · km 385+000 · N/S-N',N'926802784',N'Entel',N'Módulo CAPE SOS 19'),
  (N'Chip router SOS 19 · km 385+000 · N/S-N',N'934157961',N'Entel',N'Router SOS 19'),
  (N'Chip módulo SOS 20 · km 395+500 · S/N-S',N'926815509',N'Entel',N'Módulo CAPE SOS 20'),
  (N'Chip router SOS 20 · km 395+500 · S/N-S',N'934135997',N'Entel',N'Router SOS 20'),
  (N'Chip módulo SOS 21 · km 405+800 · N/S-N',N'937063249',N'Entel',N'Módulo CAPE SOS 21'),
  (N'Chip router SOS 21 · km 405+800 · N/S-N',N'934223463',N'Entel',N'Router SOS 21'),
  (N'Chip módulo SOS 22 · km 415+000 · S/N-S',N'936918313',N'Entel',N'Módulo CAPE SOS 22'),
  (N'Chip router SOS 22 · km 415+000 · S/N-S',N'934176801',N'Entel',N'Router SOS 22'),
  (N'Chip módulo SOS 48 · km 425+150 · N/S-N',N'937122898',N'Entel',N'Módulo CAPE SOS 48'),
  (N'Chip router SOS 48 · km 425+150 · N/S-N',N'936785799',N'Entel',N'Router SOS 48'),
  (N'Chip módulo SOS 23 · VECH 09+700 · S/N-S',N'905479150',N'Entel',N'Módulo CAPE SOS 23'),
  (N'Chip router SOS 23 · VECH 09+700 · S/N-S',N'926825160',N'Entel',N'Router SOS 23'),
  (N'Chip módulo SOS 24 · VECH 19+700 · S/N-S',N'926805512',N'Entel',N'Módulo CAPE SOS 24'),
  (N'Chip router SOS 24 · VECH 19+700 · S/N-S',N'980026276',N'Entel',N'Router SOS 24'),
  (N'Chip módulo SOS 25 · VECH 29+700 · N/S-N',N'947115630',N'Entel',N'Módulo CAPE SOS 25'),
  (N'Chip router SOS 25 · VECH 29+700 · N/S-N',N'926843632',N'Entel',N'Router SOS 25'),
  (N'Chip módulo SOS 26 · VECH 39+280 · S/N-S',N'936828570',N'Entel',N'Módulo CAPE SOS 26'),
  (N'Chip router SOS 26 · VECH 39+280 · S/N-S',N'936769250',N'Entel',N'Router SOS 26'),
  (N'Chip módulo SOS 49 · km 440+000 · S/N-S',N'937047509',N'Entel',N'Módulo CAPE SOS 49'),
  (N'Chip router SOS 49 · km 440+000 · S/N-S',N'980026125',N'Entel',N'Router SOS 49'),
  (N'Chip módulo SOS 27 · km 455+000 · N/S-S',N'965374108',N'Claro',N'Módulo CAPE SOS 27'),
  (N'Chip router SOS 27 · km 455+000 · N/S-S',N'905479342',N'Entel',N'Router SOS 27'),
  (N'Chip módulo SOS 28 · km 465+100 · N/S-N',N'937069153',N'Entel',N'Módulo CAPE SOS 28'),
  (N'Chip router SOS 28 · km 465+100 · N/S-N',N'934148010',N'Entel',N'Router SOS 28'),
  (N'Chip módulo SOS 29 · km 475+500 · N/S-N',N'936959274',N'Entel',N'Módulo CAPE SOS 29'),
  (N'Chip router SOS 29 · km 475+500 · N/S-N',N'934142130',N'Entel',N'Router SOS 29'),
  (N'Chip módulo SOS 30 · km 486+200 · N/S-N',N'940009749',N'Claro',N'Módulo CAPE SOS 30'),
  (N'Chip router SOS 30 · km 486+200 · N/S-N',N'934169882',N'Entel',N'Router SOS 30'),
  (N'Chip módulo SOS 31 · km 494+900 · S/N-S',N'926833282',N'Entel',N'Módulo CAPE SOS 31'),
  (N'Chip router SOS 31 · km 494+900 · S/N-S',N'934161300',N'Entel',N'Router SOS 31'),
  (N'Chip módulo SOS 32 · km 505+000 · N/S-S',N'926807326',N'Entel',N'Módulo CAPE SOS 32'),
  (N'Chip router SOS 32 · km 505+000 · N/S-S',N'934178143',N'Entel',N'Router SOS 32'),
  (N'Chip módulo SOS 33 · km 510+000 · N/S-N',N'926820719',N'Entel',N'Módulo CAPE SOS 33'),
  (N'Chip router SOS 33 · km 510+000 · N/S-N',N'934132542',N'Entel',N'Router SOS 33'),
  (N'Chip módulo SOS 34 · km 526+300 · S/N-S',N'936829899',N'Entel',N'Módulo CAPE SOS 34'),
  (N'Chip router SOS 34 · km 526+300 · S/N-S',N'981102716',N'Entel',N'Router SOS 34'),
  (N'Chip módulo SOS 35 · km 535+000 · S/N-S',N'926830438',N'Entel',N'Módulo CAPE SOS 35'),
  (N'Chip router SOS 35 · km 535+000 · S/N-S',N'934224672',N'Entel',N'Router SOS 35'),
  (N'Chip módulo SOS 36 · km 545+000 · S/N-S',N'937038635',N'Entel',N'Módulo CAPE SOS 36'),
  (N'Chip router SOS 36 · km 545+000 · S/N-S',N'934187314',N'Entel',N'Router SOS 36'),
  (N'Chip módulo SOS 37 · km 555+100 · S/N-S',N'936828624',N'Entel',N'Módulo CAPE SOS 37'),
  (N'Chip router SOS 37 · km 555+100 · S/N-S',N'936786010',N'Entel',N'Router SOS 37'),
  (N'Chip router MON 01 · km 207+400 · S-N',N'934216575',N'Entel',N'Router MON 01'),
  (N'Chip router MON 02 · km 207+500 · Centro del ovalo',N'934191988',N'Entel',N'Router MON 02'),
  (N'Chip router MON 03 · km 207+600 · N-S',N'934245500',N'Entel',N'Router MON 03'),
  (N'Chip router MON 04 · km 209+300 · S-N',N'934213357',N'Entel',N'Router MON 04'),
  (N'Chip router MON 05 · km 209+500 · Centro del ovalo',N'934249840',N'Entel',N'Router MON 05'),
  (N'Chip router MON 06 · km 210+000 · N-S',N'934248425',N'Entel',N'Router MON 06'),
  (N'Chip router MON 07 · km 212+900 · S-N',N'934198277',N'Entel',N'Router MON 07'),
  (N'Chip router MON 08 · km 213+000 · N-S',N'934247476',N'Entel',N'Router MON 08'),
  (N'Chip router MON 09 · km 230+000 · S-N',N'934210680',N'Entel',N'Router MON 09'),
  (N'Chip router MON 10 · km 240+000 · S-N',N'934197718',N'Entel',N'Router MON 10'),
  (N'Chip router MON 11 · km 250+000 · S-N',N'934243721',N'Entel',N'Router MON 11'),
  (N'Chip router MON 12 · km 270+000 · S-N',N'934173880',N'Entel',N'Router MON 12'),
  (N'Chip router MON 13 · km 280+000 · S-N',N'934228414',N'Entel',N'Router MON 13'),
  (N'Chip router MON 14 · km 330+000 · S-N',N'934112459',N'Entel',N'Router MON 14'),
  (N'Chip router MON 15 · km 340+000 · S-N',N'934158517',N'Entel',N'Router MON 15'),
  (N'Chip router MON 16 · km 390+000 · N-S',N'934206454',N'Entel',N'Router MON 16'),
  (N'Chip router MON 17 · km 395+500 · Centro del ovalo',N'934240097',N'Entel',N'Router MON 17'),
  (N'Chip router MON 18 · km 395+600 · N-S',N'934116848',N'Entel',N'Router MON 18'),
  (N'Chip router MON 19 · km 407+800 · S-N',N'934144652',N'Entel',N'Router MON 19'),
  (N'Chip router MON 20 · km 408+100 · Centro del ovalo',N'934215477',N'Entel',N'Router MON 20'),
  (N'Chip router MON 21 · km 408+300 · N-S',N'934131959',N'Entel',N'Router MON 21'),
  (N'Chip router MON 22 · km 409+500 · S-N',N'934148881',N'Entel',N'Router MON 22'),
  (N'Chip router MON 23 · km 409+000 · Centro del ovalo',N'934119147',N'Entel',N'Router MON 23'),
  (N'Chip router MON 24 · km 409+600 · N-S',N'934224961',N'Entel',N'Router MON 24'),
  (N'Chip router MON 25 · km 460+100 · S-N',N'934166102',N'Entel',N'Router MON 25'),
  (N'Chip router MON 26 · km 470+000 · N-S',N'934201633',N'Entel',N'Router MON 26'),
  (N'Chip router MON 27 · km 480+100 · S-N',N'934208206',N'Entel',N'Router MON 27'),
  (N'Chip router MON 28 · km 486+250 · Centro del ovalo',N'934141337',N'Entel',N'Router MON 28'),
  (N'Chip router MON 29 · km 486+260 · S-N',N'934118029',N'Entel',N'Router MON 29'),
  (N'Chip router MON 31 · km 530+300 · S-N',N'934205017',N'Entel',N'Router MON 31'),
  (N'Chip router MON 32 · km 530+350 · Centro del ovalo',N'934175379',N'Entel',N'Router MON 32'),
  (N'Chip router MON 33 · km 530+400 · N-S',N'934189336',N'Entel',N'Router MON 33'),
  (N'Chip router MON 34 · km 550+000 · S-N',N'934188749',N'Entel',N'Router MON 34'),
  (N'Chip router CAM-PT-CA-01 · Pte. Carrizal · km 212+900',N'934243340',N'Entel',N'Router CAM-PT-CA-01'),
  (N'Chip router CAM-PT-CA-02 · Pte. Carrizal · km 212+900',N'922005139',N'Entel',N'Router CAM-PT-CA-02'),
  (N'Chip router CAM-PT-CA-03 · Pte. Carrizal · km 212+900',N'922004132',N'Entel',N'Router CAM-PT-CA-03'),
  (N'Chip router CAM-PT-CA-04 · Pte. Carrizal · km 212+900',N'922004531',N'Entel',N'Router CAM-PT-CA-04'),
  (N'Chip router CAM-PT-CH-01 · Pte Chao 01 · km 212+900',N'908688720',N'Entel',N'Router CAM-PT-CH-01'),
  (N'Chip router CAM-PT-CU-01 · Culebras 01 · km 224+360',N'905479393',N'Entel',N'Router CAM-PT-CU-01'),
  (N'Chip router CAM-PT-CU-02 · Culebras 02 · km 295+420',N'905479286',N'Entel',N'Router CAM-PT-CU-02'),
  (N'Chip router CAM-PT-CU-03 · Culebras 03 · km 295+420',N'905479379',N'Entel',N'Router CAM-PT-CU-03'),
  (N'Chip router CAM-PT-CU-04 · Culebras 04 · km 295+420',N'905479305',N'Entel',N'Router CAM-PT-CU-04'),
  (N'Chip router CAM-PT-FO-01 · Fortaleza · km 295+420',N'905479350',N'Entel',N'Router CAM-PT-FO-01'),
  (N'Chip router CAM-PT-FO-02 · Fortaleza · km 312+500',N'905479357',N'Entel',N'Router CAM-PT-FO-02'),
  (N'Chip router CAM-PT-FO-03 · Fortaleza · km 312+500',N'905479214',N'Entel',N'Router CAM-PT-FO-03'),
  (N'Chip router CAM-PT-FO-04 · Fortaleza · km 312+500',N'957074951',N'Claro',N'Router CAM-PT-FO-04'),
  (N'Chip router CAM-PT-FO-05 · Fortaleza · km 312+500',N'926845687',N'Entel',N'Router CAM-PT-FO-05'),
  (N'Chip router CAM-PT-HZ-01 · Huamanzaña · km 370+200',N'905479369',N'Entel',N'Router CAM-PT-HZ-01'),
  (N'Chip router CAM-PT-HZ-02 · Huamanzaña · km 370+200',N'908598122',N'Entel',N'Router CAM-PT-HZ-02'),
  (N'Chip router CAM-PT-HB-01 · Huambacho · km 370+200',N'905479198',N'Entel',N'Router CAM-PT-HB-01'),
  (N'Chip router CAM-PT-HB-02 · Huambacho · km 370+200',N'905479428',N'Entel',N'Router CAM-PT-HB-02'),
  (N'Chip router CAM-PT-HB-03 · Huambacho · km 376+400',N'905479229',N'Entel',N'Router CAM-PT-HB-03'),
  (N'Chip router CAM-PT-HB-04 · Huambacho · km 407+500',N'905479433',N'Entel',N'Router CAM-PT-HB-04'),
  (N'Chip router CAM-PT-HB-05 · Huambacho · km 407+500',N'905479183',N'Entel',N'Router CAM-PT-HB-05'),
  (N'Chip router CAM-PT-HU-01 · Huarmey · km 407+500',N'905479397',N'Entel',N'Router CAM-PT-HU-01'),
  (N'Chip router CAM-PT-HU-02 · Huarmey · km 407+500',N'905479389',N'Entel',N'Router CAM-PT-HU-02'),
  (N'Chip router CAM-PT-HU-03 · Huarmey · km 407+500',N'905479330',N'Entel',N'Router CAM-PT-HU-03'),
  (N'Chip router CAM-PT-HU-04 · Huarmey · km 498+720',N'905479374',N'Entel',N'Router CAM-PT-HU-04'),
  (N'Chip router CAM-PT-RS-01 · Rio Seco · km 498+720',N'905479385',N'Entel',N'Router CAM-PT-RS-01'),
  (N'Chip router CAM-PT-RS-02 · Rio Seco · km 501+300',N'905479402',N'Entel',N'Router CAM-PT-RS-02'),
  (N'Chip router CAM-PT-SE-01 · Sechin · km 501+300',N'905479364',N'Entel',N'Router CAM-PT-SE-01'),
  (N'Chip router CAM-PT-VI-01 · Viru · km 519+100',N'905479437',N'Entel',N'Router CAM-PT-VI-01'),
  (N'Chip router CAM-PT-VI-02 · Viru · km 519+100',N'905479160',N'Entel',N'Router CAM-PT-VI-02');

UPDATE a SET Nombre = x.Nombre,
             Operador = ISNULL(x.Operador, a.Operador),
             InstaladoEnId = ISNULL(p.Id, a.InstaladoEnId),
             ModificadoEn = @ahora
FROM dbo.InvActivo a
JOIN @x x ON x.Numero = a.NumeroLinea
LEFT JOIN dbo.InvActivo p ON p.Nombre = x.Padre AND p.Eliminado = 0 AND p.NumeroLinea IS NULL
WHERE a.Eliminado = 0
  AND (a.Nombre <> x.Nombre OR ISNULL(a.Operador, N'') <> ISNULL(x.Operador, ISNULL(a.Operador, N''))
       OR ISNULL(a.InstaladoEnId, 0) <> ISNULL(p.Id, ISNULL(a.InstaladoEnId, 0)));
PRINT CONCAT('Lineas alineadas con el Excel: ', @@ROWCOUNT);

-- "Camara puente" que no figura en el Excel: no se sabe donde va
UPDATE a SET Nombre = N'Línea sin ubicar (no figura en el Excel de campo)', InstaladoEnId = NULL, ModificadoEn = @ahora
FROM dbo.InvActivo a
WHERE a.Eliminado = 0 AND a.Nombre LIKE N'C%mara puente%' AND a.NumeroLinea IS NOT NULL
  AND a.NumeroLinea NOT IN (SELECT Numero FROM @x);
PRINT CONCAT('Lineas sin ubicar: ', @@ROWCOUNT);

-- operador de lineas personales segun su plan
UPDATE a SET Operador = N'Entel', ModificadoEn = @ahora
FROM dbo.InvActivo a JOIN dbo.InvCategoria c ON c.Id = a.CategoriaId
WHERE c.Codigo = N'LM' AND a.Eliminado = 0 AND a.Operador IS NULL
  AND (a.PlanTarifario LIKE N'Empresa CORP 2.0%' OR a.PlanTarifario LIKE N'Empresa Plus%' OR a.PlanTarifario LIKE N'Empresa+%');
PRINT CONCAT('Operador completado por plan: ', @@ROWCOUNT);

COMMIT;
