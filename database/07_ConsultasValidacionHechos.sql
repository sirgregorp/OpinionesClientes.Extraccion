/* =====================================================================
   Script 07 - Validación de la carga de Fact_Opiniones
   Proyecto: Sistema de Análisis de Opiniones de Clientes
   Actividad 3 - Carga de la tabla de hechos
   ===================================================================== */
USE OpinionesDW;
GO

-- 1. Resultado de las cargas de hechos (la más reciente primero)
SELECT TOP (10) FechaInicio, Modo, RegistrosLeidos, RegistrosRechazados, Limpiados,
       Insertados, Actualizados, SinCambios, TotalEnTabla, DuracionMs, Estado
FROM dbo.LogCargaHechos
ORDER BY FechaInicio DESC;

-- 2. Hechos por origen y fuente
SELECT f.TipoOrigen, d.NombreFuente, d.Canal, COUNT(*) AS Opiniones
FROM dbo.Fact_Opiniones AS f
JOIN dbo.Dim_Fuente AS d ON d.FuenteKey = f.FuenteKey
GROUP BY f.TipoOrigen, d.NombreFuente, d.Canal
ORDER BY f.TipoOrigen, d.NombreFuente;

-- 3. Cuadre con staging: leídas = cargadas + rechazadas (por origen)
WITH Staging AS (
    SELECT N'Encuesta' AS TipoOrigen, COUNT(*) AS Leidas FROM OpinionesStagingDB.stg.Encuestas
    UNION ALL SELECT N'ReseñaWeb', COUNT(*) FROM OpinionesStagingDB.stg.ResenasWeb
    UNION ALL SELECT N'ComentarioSocial', COUNT(*) FROM OpinionesStagingDB.stg.ComentariosSociales
),
Cargadas AS (SELECT TipoOrigen, COUNT(*) AS Cargadas FROM dbo.Fact_Opiniones GROUP BY TipoOrigen),
Rechazadas AS (SELECT TipoOrigen, COUNT(*) AS Rechazadas FROM dbo.vw_RechazosUltimaCarga GROUP BY TipoOrigen)
SELECT s.TipoOrigen, s.Leidas, ISNULL(c.Cargadas, 0) AS Cargadas, ISNULL(r.Rechazadas, 0) AS Rechazadas,
       s.Leidas - ISNULL(c.Cargadas, 0) - ISNULL(r.Rechazadas, 0) AS Diferencia      -- debe ser 0
FROM Staging AS s
LEFT JOIN Cargadas AS c ON c.TipoOrigen = s.TipoOrigen
LEFT JOIN Rechazadas AS r ON r.TipoOrigen = s.TipoOrigen;

-- 4. Motivos de rechazo de la última carga
SELECT TipoOrigen, Motivo, COUNT(*) AS Cantidad
FROM (SELECT TipoOrigen,
             CASE WHEN Motivo LIKE N'Cliente%' AND Motivo LIKE N'%Producto%' THEN N'Cliente y producto no existen en las dimensiones'
                  WHEN Motivo LIKE N'Cliente%' THEN N'Cliente no existe en Dim_Cliente'
                  WHEN Motivo LIKE N'Producto%' THEN N'Producto no existe en Dim_Producto'
                  ELSE Motivo END AS Motivo
      FROM dbo.vw_RechazosUltimaCarga) AS r
GROUP BY TipoOrigen, Motivo
ORDER BY Cantidad DESC;

-- 5. Controles de calidad (todos deben dar 0)
SELECT 'Hechos duplicados por opinión' AS Control,
       (SELECT COUNT(*) FROM (SELECT TipoOrigen, CodigoOrigen FROM dbo.Fact_Opiniones
                              GROUP BY TipoOrigen, CodigoOrigen HAVING COUNT(*) > 1) AS d) AS Resultado
UNION ALL
SELECT 'Hechos sin día en Dim_Tiempo',
       (SELECT COUNT(*) FROM dbo.Fact_Opiniones f WHERE NOT EXISTS (SELECT 1 FROM dbo.Dim_Tiempo d WHERE d.TiempoKey = f.TiempoKey))
UNION ALL
SELECT 'Hechos sin cliente en Dim_Cliente',
       (SELECT COUNT(*) FROM dbo.Fact_Opiniones f WHERE NOT EXISTS (SELECT 1 FROM dbo.Dim_Cliente d WHERE d.ClienteKey = f.ClienteKey))
UNION ALL
SELECT 'Hechos sin producto en Dim_Producto',
       (SELECT COUNT(*) FROM dbo.Fact_Opiniones f WHERE NOT EXISTS (SELECT 1 FROM dbo.Dim_Producto d WHERE d.ProductoKey = f.ProductoKey))
UNION ALL
SELECT 'Clasificación distinta a las banderas',
       (SELECT COUNT(*) FROM dbo.Fact_Opiniones
        WHERE (ClasificacionKey = 1 AND EsPositiva = 0) OR (ClasificacionKey = 2 AND EsNeutra = 0) OR (ClasificacionKey = 3 AND EsNegativa = 0))
UNION ALL
SELECT 'Calificación fuera de 1-5',
       (SELECT COUNT(*) FROM dbo.Fact_Opiniones WHERE Calificacion NOT BETWEEN 1 AND 5);

-- 6. Indicadores generales con el modelo estrella
SELECT COUNT(*) AS TotalOpiniones,
       CAST(AVG(CAST(Calificacion AS DECIMAL(5,2))) AS DECIMAL(5,2)) AS SatisfaccionPromedio,
       SUM(EsPositiva) AS Positivas, SUM(EsNeutra) AS Neutras, SUM(EsNegativa) AS Negativas,
       CAST(100.0 * SUM(EsPositiva) / COUNT(*) AS DECIMAL(5,2)) AS PctPositivas
FROM dbo.Fact_Opiniones;

-- 7. Opiniones por canal y clasificación
SELECT d.Canal, c.Nombre AS Clasificacion, COUNT(*) AS Opiniones
FROM dbo.Fact_Opiniones AS f
JOIN dbo.Dim_Fuente AS d ON d.FuenteKey = f.FuenteKey
JOIN dbo.Dim_Clasificacion AS c ON c.ClasificacionKey = f.ClasificacionKey
GROUP BY d.Canal, c.Nombre, c.ClasificacionKey
ORDER BY d.Canal, c.ClasificacionKey;

-- 8. Los 5 productos con más opiniones
SELECT TOP (5) p.Nombre, p.Categoria, COUNT(*) AS Opiniones,
       CAST(AVG(CAST(f.Calificacion AS DECIMAL(5,2))) AS DECIMAL(5,2)) AS CalificacionPromedio,
       SUM(f.EsNegativa) AS Negativas
FROM dbo.Fact_Opiniones AS f
JOIN dbo.Dim_Producto AS p ON p.ProductoKey = f.ProductoKey
GROUP BY p.Nombre, p.Categoria
ORDER BY Opiniones DESC, p.Nombre;

-- 9. Opiniones por año y trimestre
SELECT t.Anio, t.Trimestre, COUNT(*) AS Opiniones, SUM(f.EsPositiva) AS Positivas, SUM(f.EsNegativa) AS Negativas
FROM dbo.Fact_Opiniones AS f
JOIN dbo.Dim_Tiempo AS t ON t.TiempoKey = f.TiempoKey
GROUP BY t.Anio, t.Trimestre
ORDER BY t.Anio, t.Trimestre;
GO
