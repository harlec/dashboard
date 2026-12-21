-- ================================================
--  migration_postes_sos_caidas.sql
--  Historial de caídas de los postes SOS: más de 150 min (PostesSos:UmbralCaidaMin, dos SMS seguidos) sin SMS.
--  Inicio = último SMS antes del silencio, Fin = primer SMS después (NULL mientras siga). Hora de Lima.
--  Tipo = Real | FallaLectura (ningún poste mandó SMS: falló el celular que los reenvía o Sigma)
--         | SoloSms (contestó la llamada de verificación: el poste estaba disponible, falló el SMS) | Mantenimiento.
--  Lo calcula PostesSosCaidasService a partir de PosteSosSms; al arrancar rellena la historia desde el primer SMS.
--  Idempotente. Correr ANTES de desplegar el backend. Rollback: migration_postes_sos_caidas_rollback.sql
-- ================================================
USE red;
GO
SET NOCOUNT ON;
IF OBJECT_ID('dbo.PosteSosCaida', 'U') IS NULL
CREATE TABLE dbo.PosteSosCaida (
    Id                   INT           NOT NULL IDENTITY(1,1) CONSTRAINT PK_PosteSosCaida PRIMARY KEY,
    PosteNumero          INT           NOT NULL CONSTRAINT FK_PosteSosCaida_Poste REFERENCES dbo.PosteSos(Numero) ON DELETE CASCADE,
    Inicio               DATETIME2     NOT NULL,
    Fin                  DATETIME2     NULL,
    Tipo                 NVARCHAR(20)  NOT NULL CONSTRAINT DF_PosteSosCaida_Tipo DEFAULT 'Real',
    Motivo               NVARCHAR(500) NULL,            -- nota manual (causa encontrada en campo)
    SenalInicio          INT           NULL,            -- del último SMS antes de caer
    BateriaInicio        DECIMAL(4,1)  NULL,
    SenalFin             INT           NULL,            -- del SMS de regreso
    BateriaFin           DECIMAL(4,1)  NULL,
    BatMinFin            DECIMAL(4,1)  NULL,
    LlamadasContestadas  INT           NOT NULL CONSTRAINT DF_PosteSosCaida_Contestadas DEFAULT 0,   -- durante la caída
    LlamadasSinRespuesta INT           NOT NULL CONSTRAINT DF_PosteSosCaida_SinRespuesta DEFAULT 0,
    Actualizado          DATETIME2     NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_PosteSosCaida_PosteNumero_Inicio' AND object_id = OBJECT_ID('dbo.PosteSosCaida'))
    CREATE UNIQUE INDEX IX_PosteSosCaida_PosteNumero_Inicio ON dbo.PosteSosCaida (PosteNumero, Inicio);
GO
PRINT 'PosteSosCaida lista';
GO
