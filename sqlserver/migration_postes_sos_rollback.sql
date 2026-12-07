-- ================================================
--  migration_postes_sos_rollback.sql
--  Quita las tablas de postes SOS. SE PIERDE el historial de llamadas y los ultimos latidos.
--  Primero vuelve a desplegar el backend anterior. Idempotente.
-- ================================================
USE red;
GO
IF OBJECT_ID('dbo.PosteSosLlamada','U') IS NOT NULL DROP TABLE dbo.PosteSosLlamada;
GO
IF OBJECT_ID('dbo.PosteSos','U') IS NOT NULL DROP TABLE dbo.PosteSos;
GO
PRINT 'rollback postes SOS OK';
GO
