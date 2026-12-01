-- ================================================
--  migration_inventario.sql
--  Módulo Inventario de activos. Solo crea tablas nuevas (Inv*); los catálogos iniciales
--  los siembra el backend al arrancar (InventarioSeed).
--  Idempotente. Correr ANTES de desplegar el backend.
--  ROLLBACK: ver migration_inventario_rollback.sql
-- ================================================
USE red;
GO
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.InvSede','U') IS NULL
CREATE TABLE dbo.InvSede (
    Id     INT           NOT NULL IDENTITY(1,1) CONSTRAINT PK_InvSede PRIMARY KEY,
    Codigo NVARCHAR(4)   NOT NULL CONSTRAINT UQ_InvSede_Codigo UNIQUE,
    Nombre NVARCHAR(100) NOT NULL,
    Activo BIT           NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID('dbo.InvZona','U') IS NULL
CREATE TABLE dbo.InvZona (
    Id     INT           NOT NULL IDENTITY(1,1) CONSTRAINT PK_InvZona PRIMARY KEY,
    SedeId INT           NOT NULL CONSTRAINT FK_InvZona_Sede REFERENCES dbo.InvSede(Id),
    Codigo NVARCHAR(4)   NOT NULL,
    Nombre NVARCHAR(100) NOT NULL,
    Activo BIT           NOT NULL DEFAULT 1,
    CONSTRAINT UQ_InvZona_Codigo UNIQUE (SedeId, Codigo)
);
GO

IF OBJECT_ID('dbo.InvCategoria','U') IS NULL
CREATE TABLE dbo.InvCategoria (
    Id     INT           NOT NULL IDENTITY(1,1) CONSTRAINT PK_InvCategoria PRIMARY KEY,
    Tipo   NVARCHAR(20)  NOT NULL,
    Codigo NVARCHAR(4)   NOT NULL,
    Nombre NVARCHAR(100) NOT NULL,
    Activo BIT           NOT NULL DEFAULT 1,
    CONSTRAINT UQ_InvCategoria_Codigo UNIQUE (Tipo, Codigo)
);
GO

IF OBJECT_ID('dbo.InvPersona','U') IS NULL
CREATE TABLE dbo.InvPersona (
    Id        INT           NOT NULL IDENTITY(1,1) CONSTRAINT PK_InvPersona PRIMARY KEY,
    Apellidos NVARCHAR(100) NOT NULL,
    Nombres   NVARCHAR(100) NOT NULL,
    CodigoSap NVARCHAR(100) NULL,
    Area      NVARCHAR(100) NULL,
    Puesto    NVARCHAR(100) NULL,
    Correo    NVARCHAR(100) NULL,
    SedeId    INT           NULL CONSTRAINT FK_InvPersona_Sede REFERENCES dbo.InvSede(Id),
    Activo    BIT           NOT NULL DEFAULT 1
);
GO

IF OBJECT_ID('dbo.InvActivo','U') IS NULL
CREATE TABLE dbo.InvActivo (
    Id                 INT            NOT NULL IDENTITY(1,1) CONSTRAINT PK_InvActivo PRIMARY KEY,
    Codigo             NVARCHAR(30)   NOT NULL CONSTRAINT UQ_InvActivo_Codigo UNIQUE,
    Nombre             NVARCHAR(150)  NOT NULL,
    CategoriaId        INT            NOT NULL CONSTRAINT FK_InvActivo_Categoria REFERENCES dbo.InvCategoria(Id),
    SedeId             INT            NOT NULL CONSTRAINT FK_InvActivo_Sede REFERENCES dbo.InvSede(Id),
    ZonaId             INT            NULL CONSTRAINT FK_InvActivo_Zona REFERENCES dbo.InvZona(Id),
    PersonaId          INT            NULL CONSTRAINT FK_InvActivo_Persona REFERENCES dbo.InvPersona(Id),
    Estado             NVARCHAR(20)   NOT NULL DEFAULT 'Active',
    Criticidad         NVARCHAR(10)   NOT NULL DEFAULT 'Medium',
    Marca              NVARCHAR(100)  NULL,
    Modelo             NVARCHAR(100)  NULL,
    Serie              NVARCHAR(100)  NULL,
    Hostname           NVARCHAR(100)  NULL,
    Ip                 NVARCHAR(45)   NULL,
    Mac                NVARCHAR(45)   NULL,
    CodigoInventario   NVARCHAR(100)  NULL,
    FechaCompra        DATETIME2      NULL,
    GarantiaFin        DATETIME2      NULL,
    Notas              NVARCHAR(1000) NULL,
    CreadoPorUsuarioId INT            NOT NULL,
    CreadoEn           DATETIME2      NOT NULL,
    ModificadoEn       DATETIME2      NOT NULL,
    Eliminado          BIT            NOT NULL DEFAULT 0
);
GO

PRINT 'migration_inventario.sql OK';
GO
