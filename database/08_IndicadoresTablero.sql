/* =====================================================================
   Script 08 - Indicadores del tablero de Power BI
   Proyecto: Sistema de Análisis de Opiniones de Clientes
   Actividad 4 - Tablero de opiniones y clientes (Power BI)

   El informe de Power BI (Tablero_Opiniones_GregoryMota.pbix) se conecta
   a .\SQLEXPRESS, base OpinionesDW, en modo Import, y usa el modelo
   estrella: Fact_Opiniones + Dim_Tiempo, Dim_Cliente, Dim_Producto,
   Dim_Fuente y Dim_Clasificacion.

   Cada consulta de este script devuelve los mismos números que muestra
   un visual del tablero, para poder cuadrar el informe contra SQL Server.

   Medidas DAX usadas en el informe:
     Total Opiniones       = COUNTROWS(Fact_Opiniones)
     Satisfaccion Promedio = AVERAGE(Fact_Opiniones[Calificacion])
     Positivas             = SUM(Fact_Opiniones[EsPositiva])
     Neutras               = SUM(Fact_Opiniones[EsNeutra])
     Negativas             = SUM(Fact_Opiniones[EsNegativa])
     % Positivas           = DIVIDE([Positivas], [Total Opiniones])
     Total Clientes        = CALCULATE(DISTINCTCOUNT(Fact_Opiniones[ClienteKey]),
                                       NOT ISBLANK(Dim_Cliente[IdClienteOrigen]))
     Opiniones Anonimas    = CALCULATE([Total Opiniones],
                                       ISBLANK(Dim_Cliente[IdClienteOrigen]))
     Opiniones por Cliente = DIVIDE([Total Opiniones] - [Opiniones Anonimas],
                                    [Total Clientes])
   ===================================================================== */
USE OpinionesDW;
GO

/* ===================== Página 1: Tablero de Opiniones ===================== */

-- Tarjetas: total, satisfacción, % positivas y opiniones por clasificación
SELECT  COUNT(*)                                                    AS TotalOpiniones,
        CAST(AVG(CAST(Calificacion AS DECIMAL(5,2))) AS DECIMAL(5,2)) AS SatisfaccionPromedio,
        CAST(100.0 * SUM(EsPositiva) / COUNT(*) AS DECIMAL(5,1))     AS PorcentajePositivas,
        SUM(EsPositiva)                                             AS Positivas,
        SUM(EsNeutra)                                               AS Neutras,
        SUM(EsNegativa)                                             AS Negativas
FROM    dbo.Fact_Opiniones;

-- Gráfico de columnas: opiniones por fuente
SELECT  d.NombreFuente, d.Canal, COUNT(*) AS TotalOpiniones
FROM    dbo.Fact_Opiniones f
JOIN    dbo.Dim_Fuente d ON d.FuenteKey = f.FuenteKey
GROUP BY d.NombreFuente, d.Canal
ORDER BY TotalOpiniones DESC;

-- Gráfico de anillo: opiniones por clasificación
SELECT  k.Nombre AS Clasificacion, COUNT(*) AS TotalOpiniones,
        CAST(100.0 * COUNT(*) / SUM(COUNT(*)) OVER () AS DECIMAL(5,2)) AS Porcentaje
FROM    dbo.Fact_Opiniones f
JOIN    dbo.Dim_Clasificacion k ON k.ClasificacionKey = f.ClasificacionKey
GROUP BY k.Nombre
ORDER BY TotalOpiniones DESC;

-- Gráfico de columnas: opiniones por categoría de producto
SELECT  p.Categoria, COUNT(*) AS TotalOpiniones
FROM    dbo.Fact_Opiniones f
JOIN    dbo.Dim_Producto p ON p.ProductoKey = f.ProductoKey
GROUP BY p.Categoria
ORDER BY TotalOpiniones DESC;

-- Gráfico de línea: tendencia mensual de opiniones
SELECT  t.AnioMes, COUNT(*) AS TotalOpiniones
FROM    dbo.Fact_Opiniones f
JOIN    dbo.Dim_Tiempo t ON t.TiempoKey = f.TiempoKey
GROUP BY t.AnioMes
ORDER BY t.AnioMes;

/* ===================== Página 2: Tablero de Clientes ====================== */

-- Tarjetas: clientes identificados, opiniones anónimas y opiniones por cliente
SELECT  COUNT(DISTINCT CASE WHEN c.IdClienteOrigen IS NOT NULL THEN f.ClienteKey END) AS TotalClientes,
        SUM(CASE WHEN c.IdClienteOrigen IS NULL THEN 1 ELSE 0 END)                    AS OpinionesAnonimas,
        CAST(1.0 * SUM(CASE WHEN c.IdClienteOrigen IS NOT NULL THEN 1 ELSE 0 END)
             / NULLIF(COUNT(DISTINCT CASE WHEN c.IdClienteOrigen IS NOT NULL THEN f.ClienteKey END), 0)
             AS DECIMAL(6,2))                                                         AS OpinionesPorCliente
FROM    dbo.Fact_Opiniones f
JOIN    dbo.Dim_Cliente c ON c.ClienteKey = f.ClienteKey;

-- Tabla: opiniones por cliente (ordenada de mayor a menor)
SELECT  c.Nombre, COUNT(*) AS TotalOpiniones,
        CAST(AVG(CAST(f.Calificacion AS DECIMAL(5,2))) AS DECIMAL(5,2)) AS SatisfaccionPromedio,
        SUM(f.EsPositiva) AS Positivas, SUM(f.EsNegativa) AS Negativas
FROM    dbo.Fact_Opiniones f
JOIN    dbo.Dim_Cliente c ON c.ClienteKey = f.ClienteKey
GROUP BY c.Nombre
ORDER BY TotalOpiniones DESC, c.Nombre;

-- Gráfico circular: clientes identificados por fuente
-- (un cliente que opinó en varias fuentes cuenta en cada una)
SELECT  d.NombreFuente, COUNT(DISTINCT f.ClienteKey) AS TotalClientes
FROM    dbo.Fact_Opiniones f
JOIN    dbo.Dim_Cliente c ON c.ClienteKey = f.ClienteKey
JOIN    dbo.Dim_Fuente d  ON d.FuenteKey  = f.FuenteKey
WHERE   c.IdClienteOrigen IS NOT NULL
GROUP BY d.NombreFuente
ORDER BY TotalClientes DESC;

-- Gráfico de barras: clientes según la clasificación de sus opiniones
-- (un cliente con opiniones positivas y negativas cuenta en ambas)
SELECT  k.Nombre AS Clasificacion, COUNT(DISTINCT f.ClienteKey) AS TotalClientes
FROM    dbo.Fact_Opiniones f
JOIN    dbo.Dim_Cliente c       ON c.ClienteKey       = f.ClienteKey
JOIN    dbo.Dim_Clasificacion k ON k.ClasificacionKey = f.ClasificacionKey
WHERE   c.IdClienteOrigen IS NOT NULL
GROUP BY k.Nombre
ORDER BY TotalClientes DESC;
GO
