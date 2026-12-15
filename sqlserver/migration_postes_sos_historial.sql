-- ================================================
--  migration_postes_sos_historial.sql
--  Crea PosteSosSms: cada SMS (heartbeat) que llega, con señal y batería. Hasta ahora solo se guardaba el ultimo,
--  asi que no se podia medir cuantos SMS se pierden ni ver la tendencia de bateria. Empieza a llenarse al desplegar.
--  Idempotente. Rollback: DROP TABLE dbo.PosteSosSms.
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF OBJECT_ID(N'dbo.PosteSosSms') IS NULL
BEGIN
    CREATE TABLE dbo.PosteSosSms (
        Id          BIGINT IDENTITY PRIMARY KEY,
        PosteNumero INT NOT NULL REFERENCES dbo.PosteSos(Numero) ON DELETE CASCADE,
        Fecha       DATETIME2 NOT NULL,
        Telefono    NVARCHAR(20) NULL,
        Senal       INT NULL,
        Bateria     DECIMAL(4,1) NULL,
        BatMin      DECIMAL(4,1) NULL,
        BatMax      DECIMAL(4,1) NULL
    );
    CREATE INDEX IX_PosteSosSms_Poste_Fecha ON dbo.PosteSosSms (PosteNumero, Fecha);
    PRINT 'PosteSosSms creada';
END
ELSE PRINT 'PosteSosSms ya existia';
GO
