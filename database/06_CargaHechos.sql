/* =====================================================================
   Script 06 - Preparación de OpinionesDW para la carga de hechos
   Proyecto: Sistema de Análisis de Opiniones de Clientes
   Actividad 3 - Carga de la tabla de hechos Fact_Opiniones

   Se ejecuta después de 03_CrearDataWarehouse.sql. No borra nada:
   solo crea lo que falta.
     - dbo.LogCargaHechos   : una fila por cada carga de la tabla de hechos
     - dbo.LogRechazoHechos : cada opinión que no se cargó y el motivo
     - vistas para revisar la última carga

   La carga la hace el Worker Service (.NET) a partir de las tablas
   staging de OpinionesStagingDB y de las llaves de las dimensiones.
   ===================================================================== */
USE OpinionesDW;
GO

IF OBJECT_ID(N'dbo.Fact_Opiniones', N'U') IS NULL
    THROW 50001, N'No existe dbo.Fact_Opiniones: ejecute primero 03_CrearDataWarehouse.sql.', 1;
GO

/* ------------------------ Bitácora de la carga -------------------------- */
IF OBJECT_ID(N'dbo.LogCargaHechos', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LogCargaHechos
    (
        IdLog               BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_LogCargaHechos PRIMARY KEY,
        IdLote              UNIQUEIDENTIFIER NOT NULL,
        TablaHechos         NVARCHAR(100)  NOT NULL,
        Modo                NVARCHAR(20)   NOT NULL,      -- Incremental | Completa
        TablaOrigen         NVARCHAR(200)  NOT NULL,
        RegistrosLeidos     INT            NOT NULL,      -- opiniones leídas de staging
        RegistrosRechazados INT            NOT NULL,      -- no se cargaron (ver LogRechazoHechos)
        Limpiados           INT            NOT NULL,      -- filas borradas antes de cargar (modo Completa)
        Insertados          INT            NOT NULL,
        Actualizados        INT            NOT NULL,
        SinCambios          INT            NOT NULL,      -- ya estaban iguales: no se volvieron a cargar
        TotalEnTabla        INT            NOT NULL,
        DuracionMs          BIGINT         NOT NULL,
        Estado              NVARCHAR(10)   NOT NULL CONSTRAINT CK_LogCargaHechos_Estado CHECK (Estado IN (N'OK', N'ERROR')),
        MensajeError        NVARCHAR(1000) NULL,
        FechaInicio         DATETIME2(3)   NOT NULL,
        FechaFin            DATETIME2(3)   NOT NULL
    );
END
GO

/* --------------------- Opiniones rechazadas ----------------------------- */
IF OBJECT_ID(N'dbo.LogRechazoHechos', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LogRechazoHechos
    (
        IdRechazo     BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_LogRechazoHechos PRIMARY KEY,
        IdLote        UNIQUEIDENTIFIER NOT NULL,
        TipoOrigen    NVARCHAR(20)   NOT NULL,
        CodigoOrigen  NVARCHAR(30)   NOT NULL,
        Motivo        NVARCHAR(400)  NOT NULL,
        FechaRegistro DATETIME2(0)   NOT NULL CONSTRAINT DF_LogRechazoHechos_Fecha DEFAULT (SYSDATETIME())
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LogRechazoHechos_Lote' AND object_id = OBJECT_ID(N'dbo.LogRechazoHechos'))
    CREATE INDEX IX_LogRechazoHechos_Lote ON dbo.LogRechazoHechos (IdLote);
GO

/* Vista: resultado de la última carga de hechos */
CREATE OR ALTER VIEW dbo.vw_UltimaCargaHechos
AS
SELECT  l.TablaHechos, l.Modo, l.RegistrosLeidos, l.RegistrosRechazados, l.Limpiados, l.Insertados,
        l.Actualizados, l.SinCambios, l.TotalEnTabla, l.DuracionMs, l.Estado, l.MensajeError,
        l.FechaInicio, l.IdLote
FROM    dbo.LogCargaHechos AS l
WHERE   l.IdLote = (SELECT TOP (1) IdLote FROM dbo.LogCargaHechos ORDER BY FechaInicio DESC);
GO

/* Vista: opiniones rechazadas en la última carga */
CREATE OR ALTER VIEW dbo.vw_RechazosUltimaCarga
AS
SELECT  r.TipoOrigen, r.CodigoOrigen, r.Motivo, r.FechaRegistro
FROM    dbo.LogRechazoHechos AS r
WHERE   r.IdLote = (SELECT TOP (1) IdLote FROM dbo.LogCargaHechos ORDER BY FechaInicio DESC);
GO

PRINT N'OpinionesDW lista para la carga de hechos: dbo.LogCargaHechos, dbo.LogRechazoHechos y sus vistas.';
GO
