using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpinionesClientes.Application.Interfaces;
using OpinionesClientes.Application.Models;
using OpinionesClientes.Application.Options;
using OpinionesClientes.Application.Transformaciones;
using OpinionesClientes.Data.Interfaces;

namespace OpinionesClientes.Data.Loaders;

/// <summary>
/// Carga de dbo.Fact_Opiniones. Pasos:
/// 1) lee las opiniones de las tres tablas staging,
/// 2) lee las llaves de las dimensiones,
/// 3) aplica ReglasHechos (lookup de llaves, medidas, clasificación y rechazos),
/// 4) guarda solo lo necesario en el Data Warehouse.
/// </summary>
public class FactOpinionesLoader : IFactLoader
{
    /// <summary>
    /// Une las tres fuentes de opiniones con la misma forma. Las reseñas no traen clasificación
    /// ni fuente; los comentarios sociales no traen puntaje.
    /// </summary>
    private const string ConsultaStaging = """
        SELECT N'Encuesta' AS TipoOrigen, IdOpinion AS CodigoOrigen, IdCliente, IdProducto, Fuente, Fecha,
               Comentario, Clasificacion, PuntajeSatisfaccion AS Puntaje, CAST(NULL AS INT) AS Rating
        FROM stg.Encuestas
        UNION ALL
        SELECT N'ReseñaWeb', IdReview, IdCliente, IdProducto, CAST(NULL AS NVARCHAR(50)), Fecha,
               Comentario, CAST(NULL AS NVARCHAR(50)), CAST(NULL AS INT), Rating
        FROM stg.ResenasWeb
        UNION ALL
        SELECT N'ComentarioSocial', IdComment, IdCliente, IdProducto, Fuente, Fecha,
               Comentario, CAST(NULL AS NVARCHAR(50)), CAST(NULL AS INT), CAST(NULL AS INT)
        FROM stg.ComentariosSociales
        """;

    private readonly IFileFactory _fileFactory;
    private readonly IFactTableRepository _repositorio;
    private readonly CargaHechosOptions _opciones;
    private readonly ILogger<FactOpinionesLoader> _logger;

    public FactOpinionesLoader(IFileFactory fileFactory, IFactTableRepository repositorio,
        IOptions<CargaHechosOptions> opciones, ILogger<FactOpinionesLoader> logger)
    {
        _fileFactory = fileFactory;
        _repositorio = repositorio;
        _opciones = opciones.Value;
        _logger = logger;
    }

    public string TablaHechos => "dbo.Fact_Opiniones";

    public async Task<ResultadoCargaHechos> CargarAsync(Guid idLote, CancellationToken cancellationToken)
    {
        var resultado = new ResultadoCargaHechos
        {
            IdLote = idLote,
            TablaDestino = TablaHechos,
            TablaOrigen = "stg.Encuestas, stg.ResenasWeb, stg.ComentariosSociales",
            Modo = _opciones.EsCompleta ? "Completa" : "Incremental",
            FechaInicio = DateTime.Now
        };

        var reloj = Stopwatch.StartNew();
        _logger.LogInformation("[Hechos] Inicio de carga de {Tabla} (modo {Modo})", TablaHechos, resultado.Modo);

        try
        {
            // 1. Opiniones de staging (mismo lector de base de datos que usan la extracción y las dimensiones)
            var lector = _fileFactory.CreateDatabaseReader<OpinionStaging>();
            var opiniones = (await lector.ReadDataAsync(_opciones.ConexionStaging, ConsultaStaging, cancellationToken)).ToList();
            resultado.RegistrosLeidos = opiniones.Count;

            // 2. Llaves de las dimensiones
            var llaves = await _repositorio.ObtenerLlavesAsync(cancellationToken);
            _logger.LogInformation(
                "[Hechos] {Opiniones} opiniones leídas de staging. Llaves en memoria: {Clientes} clientes, {Productos} productos, " +
                "{Fuentes} fuentes, {Dias} días, {Clasif} clasificaciones",
                opiniones.Count, llaves.Clientes.Count + (llaves.ClienteAnonimo is null ? 0 : 1), llaves.Productos.Count,
                llaves.Fuentes.Count, llaves.Tiempo.Count, llaves.Clasificaciones.Count);

            if (llaves.Tiempo.Count == 0 || llaves.Clientes.Count == 0 || llaves.Productos.Count == 0 || llaves.Fuentes.Count == 0)
                throw new InvalidOperationException("Las dimensiones están vacías: hay que cargarlas antes que los hechos.");

            // 3. Reglas: solo pasan las opiniones que encuentran todas sus llaves
            var (filas, rechazos) = ReglasHechos.Transformar(opiniones, llaves);
            resultado.RegistrosRechazados = rechazos.Count;
            resultado.Rechazos.AddRange(rechazos);

            foreach (var grupo in opiniones.GroupBy(o => ReglasHechos.NormalizarTipo(o.TipoOrigen) ?? o.TipoOrigen ?? "?"))
            {
                var validos = filas.Count(f => f.TipoOrigen == grupo.Key);
                resultado.PorOrigen.Add(new ConteoPorOrigen
                {
                    TipoOrigen = grupo.Key,
                    Leidos = grupo.Count(),
                    Validos = validos,
                    Rechazados = grupo.Count() - validos
                });
            }

            if (rechazos.Count > 0)
                _logger.LogWarning("[Hechos] {Cantidad} opiniones rechazadas (no se cargan). Motivo más frecuente: {Motivo}",
                    rechazos.Count, rechazos.GroupBy(r => Resumir(r.Motivo)).OrderByDescending(g => g.Count()).First().Key);

            // 4. Guardado: limpieza (modo Completa) + solo lo nuevo o lo que cambió
            var guardado = await _repositorio.GuardarHechosAsync(filas, _opciones.EsCompleta, cancellationToken);
            resultado.Limpiados = guardado.Limpiados;
            resultado.Insertados = guardado.Insertados;
            resultado.Actualizados = guardado.Actualizados;
            resultado.SinCambios = guardado.SinCambios;
            resultado.TotalEnTabla = guardado.TotalEnTabla;
            resultado.Exitoso = true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            resultado.Exitoso = false;
            resultado.MensajeError = ex.Message;
            _logger.LogError(ex, "[Hechos] Error en la carga de {Tabla}", TablaHechos);
        }
        finally
        {
            reloj.Stop();
            resultado.DuracionMs = reloj.ElapsedMilliseconds;
            resultado.FechaFin = DateTime.Now;
        }

        if (resultado.Exitoso)
            _logger.LogInformation(
                "[Hechos] Fin: {Leidos} leídos, {Rechazados} rechazados, {Limpiados} borrados en la limpieza, {Ins} insertados, " +
                "{Act} actualizados, {Igual} sin cambios. Total en {Tabla}: {Total}. {Ms} ms",
                resultado.RegistrosLeidos, resultado.RegistrosRechazados, resultado.Limpiados, resultado.Insertados,
                resultado.Actualizados, resultado.SinCambios, TablaHechos, resultado.TotalEnTabla, resultado.DuracionMs);

        return resultado;
    }

    /// <summary>Quita el id del motivo para agrupar ("Cliente 8537 no existe..." → "Cliente no existe...").</summary>
    public static string Resumir(string motivo) =>
        string.Join("; ", motivo.Split("; ").Select(m =>
            System.Text.RegularExpressions.Regex.Replace(m, @" [A-Za-z]?\d+ | '[^']*' | \d{4}-\d{2}-\d{2} ", " ")));
}
