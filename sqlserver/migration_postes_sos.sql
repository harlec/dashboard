-- ================================================
--  migration_postes_sos.sql
--  Postes SOS: heartbeat por SMS + verificacion por llamada. Crea PosteSos y PosteSosLlamada y da de alta
--  los postes 1 a 49 (sin telefono: se llenan solos con el primer SMS, o desde la pantalla). Idempotente.
--  Correr ANTES de desplegar el backend. ROLLBACK: ver migration_postes_sos_rollback.sql
-- ================================================
USE red;
GO
IF OBJECT_ID('dbo.PosteSos','U') IS NULL
CREATE TABLE dbo.PosteSos (
    Numero             INT           NOT NULL CONSTRAINT PK_PosteSos PRIMARY KEY,   -- el de "Poste: 22" en el SMS
    TelefonoSms        NVARCHAR(20)  NULL,
    NumeroLlamada      NVARCHAR(20)  NULL,
    Activo             BIT           NOT NULL CONSTRAINT DF_PosteSos_Activo DEFAULT 1,
    UltimoSms          DATETIME2     NULL,                                           -- hora de Lima, como el resto de Sigma
    UltimoSmsTexto     NVARCHAR(MAX) NULL,
    Senal              INT           NULL,
    Bateria            DECIMAL(4,1)  NULL,
    BatMax             DECIMAL(4,1)  NULL,
    BatMin             DECIMAL(4,1)  NULL,
    LlamadaFecha       DATETIME2     NULL,
    LlamadaOk          BIT           NULL,
    LlamadaDuracionSeg INT           NULL,
    LlamadaIntentos    TINYINT       NOT NULL CONSTRAINT DF_PosteSos_Intentos DEFAULT 0,
    NoConfirmadoDesde  DATETIME2     NULL
);
GO
-- Para instalaciones donde PosteSos ya existia sin estas columnas
IF COL_LENGTH('dbo.PosteSos','NoConfirmadoDesde') IS NULL ALTER TABLE dbo.PosteSos ADD NoConfirmadoDesde DATETIME2 NULL;
IF COL_LENGTH('dbo.PosteSos','BatMax') IS NULL ALTER TABLE dbo.PosteSos ADD BatMax DECIMAL(4,1) NULL;
IF COL_LENGTH('dbo.PosteSos','BatMin') IS NULL ALTER TABLE dbo.PosteSos ADD BatMin DECIMAL(4,1) NULL;
GO
IF OBJECT_ID('dbo.PosteSosLlamada','U') IS NULL
CREATE TABLE dbo.PosteSosLlamada (
    Id          INT       NOT NULL IDENTITY(1,1) CONSTRAINT PK_PosteSosLlamada PRIMARY KEY,
    PosteNumero INT       NOT NULL CONSTRAINT FK_PosteSosLlamada_Poste REFERENCES dbo.PosteSos(Numero) ON DELETE CASCADE,
    Fecha       DATETIME2 NOT NULL,
    DuracionSeg INT       NOT NULL,
    Ok          BIT       NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_PosteSosLlamada_PosteNumero_Fecha' AND object_id = OBJECT_ID('dbo.PosteSosLlamada'))
    CREATE INDEX IX_PosteSosLlamada_PosteNumero_Fecha ON dbo.PosteSosLlamada (PosteNumero, Fecha);
GO
;WITH n AS (SELECT TOP (49) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS Numero FROM sys.all_objects)
INSERT INTO dbo.PosteSos (Numero) SELECT n.Numero FROM n WHERE NOT EXISTS (SELECT 1 FROM dbo.PosteSos p WHERE p.Numero = n.Numero);
GO
PRINT 'migration_postes_sos.sql OK';
GO
