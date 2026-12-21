-- Deshace migration_postes_sos_caidas.sql (borra el historial de caídas de postes SOS; se puede recalcular desde PosteSosSms)
-- Primero vuelve a desplegar el backend anterior.
USE red;
GO
IF OBJECT_ID('dbo.PosteSosCaida', 'U') IS NOT NULL DROP TABLE dbo.PosteSosCaida;
GO
