-- Deshace migration_camaras_caidas.sql (borra el historial de caídas y el registro de correos)
USE red;
GO
IF OBJECT_ID('dbo.camaras_caidas', 'U') IS NOT NULL DROP TABLE dbo.camaras_caidas;
IF OBJECT_ID('dbo.camaras_correos', 'U') IS NOT NULL DROP TABLE dbo.camaras_correos;
GO
