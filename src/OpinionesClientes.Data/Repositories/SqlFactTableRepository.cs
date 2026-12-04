using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpinionesClientes.Application.Interfaces;
using OpinionesClientes.Application.Models;
using OpinionesClientes.Application.Options;
using OpinionesClientes.Data.Utils;
using OpinionesClientes.Domain.Entities.Hechos;

namespace OpinionesClientes.Data.Repositories;

/// <summary>
/// Carga de la tabla de hechos dbo.Fact_Opiniones en OpinionesDW.
/// Antes de insertar se asegura de cargar solo lo necesario: las opiniones que ya están
/// iguales en la tabla no se vuelven a cargar, las que cambiaron se actualizan y solo
/// las nuevas se insertan. Todo ocurre en una transacción.
/// </summary>
public class SqlFactTableRepository : IFactTableRepository
{
    private const string TablaHechos = "dbo.Fact_Opiniones";

    /// <summary>Llave de la opinión original: con ella se compara contra la tabla de hechos.</summary>
    private static readonly string[] ColumnasLlave = { nameof(FactOpinion.TipoOrigen), nameof(FactOpinion.CodigoOrigen) };

    private readonly string _cadenaConexion;
    private readonly CargaHechosOptions _opciones;
    private readonly ILogger<SqlFactTableRepository> _logger;

    public SqlFactTableRepository(IConfiguration configuracion, IOptions<CargaHechosOptions> opciones,
        ILogger<SqlFactTableRepository> logger)
    {
        _opciones = opciones.Value;
        _logger = logger;
        _cadenaConexion = configuracion.GetConnectionString(_opciones.ConexionDataWarehouse)
            ?? throw new InvalidOperationException($"No existe la cadena de conexión '{_opciones.ConexionDataWarehouse}'.");
    }

    public async Task<LlavesDimensiones> ObtenerLlavesAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT IdClienteOrigen, ClienteKey FROM dbo.Dim_Cliente;
            SELECT IdProductoOrigen, ProductoKey FROM dbo.Dim_Producto;
            SELECT NombreFuente, FuenteKey FROM dbo.Dim_Fuente;
            SELECT TiempoKey FROM dbo.Dim_Tiempo;
            SELECT ClasificacionKey FROM dbo.Dim_Clasificacion;
            """;

        var llaves = new LlavesDimensiones();
        await using var conexion = new SqlConnection(_cadenaConexion);
        await conexion.OpenAsync(cancellationToken);
        await using var comando = new SqlCommand(sql, conexion) { CommandTimeout = _opciones.TimeoutSegundos };
        await using var lector = await comando.ExecuteReaderAsync(cancellationToken);

        while (await lector.ReadAsync(cancellationToken))            // Dim_Cliente
        {
            if (lector.IsDBNull(0)) llaves.ClienteAnonimo = lector.GetInt32(1);
            else llaves.Clientes[lector.GetInt32(0)] = lector.GetInt32(1);
        }

        await lector.NextResultAsync(cancellationToken);              // Dim_Producto
        while (await lector.ReadAsync(cancellationToken))
            llaves.Productos[lector.GetInt32(0)] = lector.GetInt32(1);

        await lector.NextResultAsync(cancellationToken);              // Dim_Fuente
        while (await lector.ReadAsync(cancellationToken))
            llaves.Fuentes[lector.GetString(0)] = lector.GetInt32(1);

        await lector.NextResultAsync(cancellationToken);              // Dim_Tiempo
        while (await lector.ReadAsync(cancellationToken))
            llaves.Tiempo.Add(lector.GetInt32(0));

        await lector.NextResultAsync(cancellationToken);              // Dim_Clasificacion
        while (await lector.ReadAsync(cancellationToken))
            llaves.Clasificaciones.Add(lector.GetInt32(0));

        return llaves;
    }

    public async Task<ResultadoGuardadoHechos> GuardarHechosAsync(IReadOnlyCollection<FactOpinion> filas, bool cargaCompleta,
        CancellationToken cancellationToken)
    {
        var propiedades = ObjectMapper.Propiedades(typeof(FactOpinion));
        var columnas = propiedades.Select(p => p.Name).ToList();
        using var datos = CrearDataTable(filas, propiedades);

        await using var conexion = new SqlConnection(_cadenaConexion);
        await conexion.OpenAsync(cancellationToken);

        // Si algo falla, la tabla de hechos queda exactamente como estaba
        await using var transaccion = (SqlTransaction)await conexion.BeginTransactionAsync(cancellationToken);

        // 0. Modo Completa: limpieza total de la tabla de hechos antes de cargar
        var limpiados = 0;
        if (cargaCompleta)
        {
            await using var limpiar = new SqlCommand(
                $"DECLARE @n INT = (SELECT COUNT(*) FROM {TablaHechos}); TRUNCATE TABLE {TablaHechos}; SELECT @n;",
                conexion, transaccion) { CommandTimeout = _opciones.TimeoutSegundos };
            limpiados = (int)(await limpiar.ExecuteScalarAsync(cancellationToken) ?? 0);
            _logger.LogInformation("[Hechos] Limpieza previa (modo Completa): {Filas} filas borradas de {Tabla}", limpiados, TablaHechos);
        }

        // 1. Tabla temporal con las columnas de la tabla de hechos y carga masiva
        var lista = string.Join(", ", columnas.Select(c => $"[{c}]"));
        await using (var crear = new SqlCommand($"SELECT TOP (0) {lista} INTO #hechos FROM {TablaHechos};", conexion, transaccion))
            await crear.ExecuteNonQueryAsync(cancellationToken);

        using (var bulk = new SqlBulkCopy(conexion, SqlBulkCopyOptions.Default, transaccion))
        {
            bulk.DestinationTableName = "#hechos";
            bulk.BulkCopyTimeout = _opciones.TimeoutSegundos;
            foreach (DataColumn columna in datos.Columns)
                bulk.ColumnMappings.Add(columna.ColumnName, columna.ColumnName);
            await bulk.WriteToServerAsync(datos, cancellationToken);
        }

        // 2-4. Solo lo necesario: fuera lo que ya está igual, se actualiza lo que cambió y se inserta lo nuevo
        await using var cargar = new SqlCommand(ConstruirCarga(columnas), conexion, transaccion)
        {
            CommandTimeout = _opciones.TimeoutSegundos
        };
        await using var lector = await cargar.ExecuteReaderAsync(cancellationToken);

        int sinCambios = 0, actualizados = 0, insertados = 0, total = 0;
        if (await lector.ReadAsync(cancellationToken))
        {
            sinCambios = lector.GetInt32(0);
            actualizados = lector.GetInt32(1);
            insertados = lector.GetInt32(2);
            total = lector.GetInt32(3);
        }
        await lector.CloseAsync();
        await transaccion.CommitAsync(cancellationToken);

        return new ResultadoGuardadoHechos(limpiados, insertados, actualizados, sinCambios, total);
    }

    /// <summary>
    /// SQL que compara #hechos con la tabla de hechos por TipoOrigen + CodigoOrigen.
    /// El EXCEPT detecta si una fila cambió aunque haya columnas en NULL.
    /// </summary>
    internal static string ConstruirCarga(IReadOnlyList<string> columnas)
    {
        var union = string.Join(" AND ", ColumnasLlave.Select(c => $"t.[{c}] = s.[{c}]"));
        var noLlave = columnas.Where(c => !ColumnasLlave.Contains(c)).ToList();
        string Lista(string alias, IEnumerable<string> cols) => string.Join(", ", cols.Select(c => $"{alias}.[{c}]"));

        return $"""
            DECLARE @sinCambios INT, @actualizados INT, @insertados INT;

            -- 2. Las opiniones que ya están iguales en la tabla de hechos no se vuelven a cargar
            DELETE s
            FROM #hechos AS s
            JOIN {TablaHechos} AS t ON {union}
            WHERE NOT EXISTS (SELECT {Lista("s", noLlave)} EXCEPT SELECT {Lista("t", noLlave)});
            SET @sinCambios = @@ROWCOUNT;

            -- 3. Las que cambiaron en el origen se actualizan (la llave OpinionKey se conserva)
            UPDATE t
            SET {string.Join(", ", noLlave.Select(c => $"t.[{c}] = s.[{c}]"))}, t.[FechaCarga] = SYSDATETIME()
            FROM {TablaHechos} AS t
            JOIN #hechos AS s ON {union};
            SET @actualizados = @@ROWCOUNT;

            -- 4. Solo las opiniones nuevas se insertan
            INSERT INTO {TablaHechos} ({string.Join(", ", columnas.Select(c => $"[{c}]"))})
            SELECT {Lista("s", columnas)}
            FROM #hechos AS s
            WHERE NOT EXISTS (SELECT 1 FROM {TablaHechos} AS t WHERE {union});
            SET @insertados = @@ROWCOUNT;

            SELECT @sinCambios, @actualizados, @insertados, (SELECT COUNT(*) FROM {TablaHechos});
            """;
    }

    public async Task RegistrarResultadoAsync(ResultadoCargaHechos r, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.LogCargaHechos
                (IdLote, TablaHechos, Modo, TablaOrigen, RegistrosLeidos, RegistrosRechazados, Limpiados,
                 Insertados, Actualizados, SinCambios, TotalEnTabla, DuracionMs, Estado, MensajeError, FechaInicio, FechaFin)
            VALUES
                (@IdLote, @Tabla, @Modo, @Origen, @Leidos, @Rechazados, @Limpiados,
                 @Insertados, @Actualizados, @SinCambios, @Total, @Duracion, @Estado, @Error, @Inicio, @Fin);
            """;

        await using var conexion = new SqlConnection(_cadenaConexion);
        await conexion.OpenAsync(cancellationToken);

        await using (var comando = new SqlCommand(sql, conexion))
        {
            comando.Parameters.Add("@IdLote", SqlDbType.UniqueIdentifier).Value = r.IdLote;
            comando.Parameters.Add("@Tabla", SqlDbType.NVarChar, 100).Value = r.TablaDestino;
            comando.Parameters.Add("@Modo", SqlDbType.NVarChar, 20).Value = r.Modo;
            comando.Parameters.Add("@Origen", SqlDbType.NVarChar, 200).Value = Recortar(r.TablaOrigen, 200);
            comando.Parameters.Add("@Leidos", SqlDbType.Int).Value = r.RegistrosLeidos;
            comando.Parameters.Add("@Rechazados", SqlDbType.Int).Value = r.RegistrosRechazados;
            comando.Parameters.Add("@Limpiados", SqlDbType.Int).Value = r.Limpiados;
            comando.Parameters.Add("@Insertados", SqlDbType.Int).Value = r.Insertados;
            comando.Parameters.Add("@Actualizados", SqlDbType.Int).Value = r.Actualizados;
            comando.Parameters.Add("@SinCambios", SqlDbType.Int).Value = r.SinCambios;
            comando.Parameters.Add("@Total", SqlDbType.Int).Value = r.TotalEnTabla;
            comando.Parameters.Add("@Duracion", SqlDbType.BigInt).Value = r.DuracionMs;
            comando.Parameters.Add("@Estado", SqlDbType.NVarChar, 10).Value = r.Estado;
            comando.Parameters.Add("@Error", SqlDbType.NVarChar, 1000).Value = (object?)Recortar(r.MensajeError, 1000) ?? DBNull.Value;
            comando.Parameters.Add("@Inicio", SqlDbType.DateTime2).Value = r.FechaInicio;
            comando.Parameters.Add("@Fin", SqlDbType.DateTime2).Value = r.FechaFin;
            await comando.ExecuteNonQueryAsync(cancellationToken);
        }

        // Cada opinión rechazada queda registrada con su motivo
        if (!_opciones.GuardarRechazos || r.Rechazos.Count == 0) return;

        using var rechazos = new DataTable();
        rechazos.Columns.Add("IdLote", typeof(Guid));
        rechazos.Columns.Add("TipoOrigen", typeof(string));
        rechazos.Columns.Add("CodigoOrigen", typeof(string));
        rechazos.Columns.Add("Motivo", typeof(string));
        foreach (var x in r.Rechazos)
            rechazos.Rows.Add(r.IdLote, Recortar(x.TipoOrigen, 20), Recortar(x.CodigoOrigen, 30), Recortar(x.Motivo, 400));

        using var bulk = new SqlBulkCopy(conexion) { DestinationTableName = "dbo.LogRechazoHechos", BulkCopyTimeout = _opciones.TimeoutSegundos };
        foreach (DataColumn c in rechazos.Columns) bulk.ColumnMappings.Add(c.ColumnName, c.ColumnName);
        await bulk.WriteToServerAsync(rechazos, cancellationToken);
    }

    private static DataTable CrearDataTable(IEnumerable<FactOpinion> filas, PropertyInfo[] propiedades)
    {
        var tabla = new DataTable(nameof(FactOpinion));
        foreach (var p in propiedades)
            tabla.Columns.Add(p.Name, Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType);

        foreach (var fila in filas)
        {
            var nueva = tabla.NewRow();
            foreach (var p in propiedades)
                nueva[p.Name] = p.GetValue(fila) ?? DBNull.Value;
            tabla.Rows.Add(nueva);
        }
        return tabla;
    }

    private static string? Recortar(string? texto, int maximo) =>
        texto is null || texto.Length <= maximo ? texto : texto[..maximo];
}
