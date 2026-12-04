using OpinionesClientes.Application.Models;

namespace OpinionesClientes.Worker;

/// <summary>Muestra en consola el resumen del lote en forma de tabla.</summary>
public static class ReporteConsola
{
    public static void Mostrar(ResumenExtraccion resumen)
    {
        const string linea = "+---------------------------+-----------+---------------------------+-----------+-----------+-----------+----------+--------+";
        Console.WriteLine();
        Console.WriteLine($"  RESUMEN DE EXTRACCIÓN  |  Lote {resumen.IdLote}  |  {resumen.Inicio:yyyy-MM-dd HH:mm:ss}");
        Console.WriteLine(linea);
        Console.WriteLine("| Fuente                    | Tipo      | Tabla staging             | Extraídos | Rechazad. | Guardados | Tiempo   | Estado |");
        Console.WriteLine(linea);

        foreach (var r in resumen.Resultados)
        {
            Console.WriteLine(
                $"| {r.Fuente,-25} | {r.TipoFuente,-9} | {r.TablaStaging,-25} | {r.RegistrosExtraidos,9} | {r.RegistrosRechazados,9} | {r.RegistrosGuardados,9} | {r.DuracionMs,5} ms | {r.Estado,-6} |");
        }

        Console.WriteLine(linea);
        Console.WriteLine(
            $"| {"TOTAL",-25} | {"",-9} | {"",-25} | {resumen.TotalExtraidos,9} | {resumen.TotalRechazados,9} | {resumen.TotalGuardados,9} | {resumen.DuracionTotalMs,5} ms | {(resumen.FuentesConError == 0 ? "OK" : "REVISAR"),-6} |");
        Console.WriteLine(linea);
        Console.WriteLine($"  Paralelismo: suma de tiempos individuales {resumen.SumaDuracionesMs} ms vs. tiempo total real {resumen.DuracionTotalMs} ms");

        foreach (var r in resumen.Resultados.Where(r => !r.Exitoso))
            Console.WriteLine($"  ERROR en {r.Fuente}: {r.MensajeError}");

        Console.WriteLine();
    }

    public static void MostrarDimensiones(ResumenCargaDimensiones resumen)
    {
        const string linea = "+---------------+---------------------+--------+-----------+-----------+-------------+-----------+--------+----------+--------+";
        Console.WriteLine();
        Console.WriteLine($"  CARGA DE DIMENSIONES (OpinionesDW)  |  Lote {resumen.IdLote}  |  {resumen.Inicio:yyyy-MM-dd HH:mm:ss}");
        Console.WriteLine(linea);
        Console.WriteLine("| Dimensión     | Tabla destino       | Leídos | Descartad | Insertad. | Actualizad. | Sin camb. | Total  | Tiempo   | Estado |");
        Console.WriteLine(linea);

        foreach (var r in resumen.Resultados)
        {
            Console.WriteLine(
                $"| {r.Dimension,-13} | {r.TablaDestino,-19} | {r.RegistrosLeidos,6} | {r.RegistrosDescartados,9} | {r.Insertados,9} | {r.Actualizados,11} | {r.SinCambios,9} | {r.TotalEnDimension,6} | {r.DuracionMs,5} ms | {r.Estado,-6} |");
        }

        Console.WriteLine(linea);
        Console.WriteLine(
            $"| {"TOTAL",-13} | {"",-19} | {resumen.TotalLeidos,6} | {resumen.TotalDescartados,9} | {resumen.TotalInsertados,9} | {resumen.TotalActualizados,11} | {resumen.TotalSinCambios,9} | {"",6} | {resumen.DuracionTotalMs,5} ms | {(resumen.DimensionesConError == 0 ? "OK" : "REVISAR"),-6} |");
        Console.WriteLine(linea);
        Console.WriteLine($"  Paralelismo: suma de tiempos individuales {resumen.SumaDuracionesMs} ms vs. tiempo total real {resumen.DuracionTotalMs} ms");

        foreach (var r in resumen.Resultados.Where(r => !r.Exitoso))
            Console.WriteLine($"  ERROR en {r.Dimension}: {r.MensajeError}");

        Console.WriteLine();
    }
    public static void MostrarHechos(IReadOnlyList<ResultadoCargaHechos> resultados)
    {
        foreach (var r in resultados)
        {
            const string linea = "+---------------------+-------------+--------+-----------+-----------+-----------+-------------+-----------+--------+----------+--------+";
            Console.WriteLine();
            Console.WriteLine($"  CARGA DE HECHOS (OpinionesDW)  |  Lote {r.IdLote}  |  {r.FechaInicio:yyyy-MM-dd HH:mm:ss}  |  Modo {r.Modo}");
            Console.WriteLine(linea);
            Console.WriteLine("| Tabla de hechos     | Modo        | Leídos | Rechazad. | Limpiados | Insertad. | Actualizad. | Sin camb. | Total  | Tiempo   | Estado |");
            Console.WriteLine(linea);
            Console.WriteLine(
                $"| {r.TablaDestino,-19} | {r.Modo,-11} | {r.RegistrosLeidos,6} | {r.RegistrosRechazados,9} | {r.Limpiados,9} | {r.Insertados,9} | {r.Actualizados,11} | {r.SinCambios,9} | {r.TotalEnTabla,6} | {r.DuracionMs,5} ms | {r.Estado,-6} |");
            Console.WriteLine(linea);

            if (!r.Exitoso)
            {
                Console.WriteLine($"  ERROR: {r.MensajeError}");
                Console.WriteLine();
                continue;
            }

            Console.WriteLine("  Por origen:");
            foreach (var o in r.PorOrigen)
                Console.WriteLine($"    {o.TipoOrigen,-17} leídas {o.Leidos,4}   válidas {o.Validos,4}   rechazadas {o.Rechazados,4}");

            if (r.Rechazos.Count > 0)
            {
                Console.WriteLine("  Motivos de rechazo (detalle en dbo.LogRechazoHechos):");
                foreach (var g in r.Rechazos.GroupBy(x => OpinionesClientes.Data.Loaders.FactOpinionesLoader.Resumir(x.Motivo))
                             .OrderByDescending(g => g.Count()).Take(5))
                    Console.WriteLine($"    {g.Count(),4}  {g.Key}");
            }

            Console.WriteLine($"  Control: leídas {r.RegistrosLeidos} = válidas {r.RegistrosLeidos - r.RegistrosRechazados} + rechazadas {r.RegistrosRechazados}");
            Console.WriteLine();
        }
    }
}
