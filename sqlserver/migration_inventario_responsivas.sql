-- ================================================
--  migration_inventario_responsivas.sql
--  Inventario: historial de responsables, responsivas y actas de entrega. Idempotente.
--  Requiere migration_inventario_lineas.sql. Correr ANTES de desplegar el backend.
--  ROLLBACK: ver migration_inventario_responsivas_rollback.sql
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO
-- Que equipos salen en la responsiva: lo define la categoria (los personales) y cada activo puede cambiarlo
IF COL_LENGTH('dbo.InvCategoria','EnResponsiva') IS NULL
BEGIN
    ALTER TABLE dbo.InvCategoria ADD EnResponsiva BIT NOT NULL CONSTRAINT DF_InvCategoria_EnResponsiva DEFAULT 0;
    EXEC(N'UPDATE dbo.InvCategoria SET EnResponsiva = 1
           WHERE (Tipo = N''Hardware'' AND Codigo IN (N''PC'', N''NB''))
              OR (Tipo = N''Service'' AND Codigo = N''LM'')
              OR Nombre LIKE N''%celular%'' OR Nombre LIKE N''%laptop%'' OR Nombre LIKE N''%notebook%'' OR Nombre LIKE N''%tablet%''');
END
GO
IF COL_LENGTH('dbo.InvActivo','EnResponsiva') IS NULL
    ALTER TABLE dbo.InvActivo ADD EnResponsiva BIT NULL;   -- NULL = lo que diga la categoria
GO

IF OBJECT_ID('dbo.InvAsignacion','U') IS NULL
BEGIN
    CREATE TABLE dbo.InvAsignacion (
        Id          INT           NOT NULL IDENTITY(1,1) CONSTRAINT PK_InvAsignacion PRIMARY KEY,
        ActivoId    INT           NOT NULL CONSTRAINT FK_InvAsignacion_Activo REFERENCES dbo.InvActivo(Id),
        PersonaId   INT           NOT NULL CONSTRAINT FK_InvAsignacion_Persona REFERENCES dbo.InvPersona(Id),
        Desde       DATETIME2     NULL,       -- NULL = ya lo tenia antes de llevar historial
        Hasta       DATETIME2     NULL,       -- NULL = lo tiene ahora
        MotivoFin   NVARCHAR(30)  NULL,
        Observacion NVARCHAR(300) NULL,
        UsuarioId   INT           NOT NULL
    );
    CREATE INDEX IX_InvAsignacion_Activo ON dbo.InvAsignacion (ActivoId);
    CREATE INDEX IX_InvAsignacion_Persona ON dbo.InvAsignacion (PersonaId);
END
GO

IF OBJECT_ID('dbo.InvDocumento','U') IS NULL
BEGIN
    CREATE TABLE dbo.InvDocumento (
        Id                 INT            NOT NULL IDENTITY(1,1) CONSTRAINT PK_InvDocumento PRIMARY KEY,
        Tipo               NVARCHAR(12)   NOT NULL,   -- Responsiva | Entrega
        Numero             INT            NOT NULL,
        Version            INT            NOT NULL,
        PersonaId          INT            NOT NULL CONSTRAINT FK_InvDocumento_Persona REFERENCES dbo.InvPersona(Id),
        Fecha              DATETIME2      NOT NULL,
        Equipos            NVARCHAR(MAX)  NOT NULL,   -- foto de los equipos al generarlo (JSON)
        Observaciones      NVARCHAR(1000) NULL,
        Cerrada            BIT            NOT NULL DEFAULT 0,
        CreadoPorUsuarioId INT            NOT NULL,
        Firmado            VARBINARY(MAX) NULL,       -- PDF firmado
        FirmadoNombre      NVARCHAR(200)  NULL,
        CONSTRAINT UQ_InvDocumento_Numero UNIQUE (Tipo, Numero, Version)
    );
    CREATE INDEX IX_InvDocumento_Persona ON dbo.InvDocumento (PersonaId);
END
GO

-- Punto de partida del historial: lo que hoy esta asignado, sin fecha de inicio
INSERT INTO dbo.InvAsignacion (ActivoId, PersonaId, Desde, UsuarioId)
SELECT a.Id, a.PersonaId, NULL, a.CreadoPorUsuarioId
FROM dbo.InvActivo a
WHERE a.PersonaId IS NOT NULL AND a.Eliminado = 0
  AND NOT EXISTS (SELECT 1 FROM dbo.InvAsignacion h WHERE h.ActivoId = a.Id);
GO
PRINT 'migration_inventario_responsivas.sql OK';
GO
