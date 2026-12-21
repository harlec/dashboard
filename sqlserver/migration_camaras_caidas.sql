-- ================================================
--  migration_camaras_caidas.sql
--  Historial de caídas de las cámaras por correo (monitoreo y puentes): más de 90 min sin correo.
--    camaras_correos: cada correo recibido (hora del evento). De aquí se calculan las caídas.
--    camaras_caidas:  inicio = último correo antes del silencio, fin = primer correo después (NULL mientras siga).
--                     tipo = Real | FallaLectura (todo el grupo sin correo: p. ej. límite diario de Gmail) | Mantenimiento
--  Horas en UTC. Lo llena CamaraWorkerService. Idempotente. Correr ANTES de desplegar el backend.
-- ================================================
USE red;
GO
SET NOCOUNT ON;
IF OBJECT_ID('dbo.camaras_correos', 'U') IS NULL
CREATE TABLE dbo.camaras_correos (
    id      BIGINT        NOT NULL IDENTITY(1,1),
    grupo   NVARCHAR(20)  NOT NULL,   -- monitoreo | puentes
    camara  NVARCHAR(60)  NOT NULL,   -- monitoreo: '05' (CAM_MON_05) · puentes: 'CARRIZAL_01' (PTE_CARRIZAL_01)
    fecha   DATETIME2     NOT NULL,
    CONSTRAINT PK_camaras_correos PRIMARY KEY (id),
    CONSTRAINT UQ_camaras_correos UNIQUE (grupo, camara, fecha)
);
GO
IF OBJECT_ID('dbo.camaras_caidas', 'U') IS NULL
CREATE TABLE dbo.camaras_caidas (
    id      INT           NOT NULL IDENTITY(1,1),
    grupo   NVARCHAR(20)  NOT NULL,
    camara  NVARCHAR(60)  NOT NULL,
    inicio  DATETIME2     NOT NULL,
    fin     DATETIME2     NULL,
    tipo    NVARCHAR(20)  NOT NULL CONSTRAINT DF_camaras_caidas_tipo DEFAULT 'Real',
    motivo  NVARCHAR(500) NULL,       -- nota manual (causa encontrada)
    creado  DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_camaras_caidas PRIMARY KEY (id),
    CONSTRAINT UQ_camaras_caidas UNIQUE (grupo, camara, inicio)
);
GO
-- Para una instalación donde camaras_caidas ya existía sin tipo ni motivo
IF COL_LENGTH('dbo.camaras_caidas', 'tipo') IS NULL
    ALTER TABLE dbo.camaras_caidas ADD tipo NVARCHAR(20) NOT NULL CONSTRAINT DF_camaras_caidas_tipo DEFAULT 'Real';
IF COL_LENGTH('dbo.camaras_caidas', 'motivo') IS NULL
    ALTER TABLE dbo.camaras_caidas ADD motivo NVARCHAR(500) NULL;
GO
PRINT 'camaras_correos y camaras_caidas listas';
GO
