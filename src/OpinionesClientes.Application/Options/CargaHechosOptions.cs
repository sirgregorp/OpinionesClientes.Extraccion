namespace OpinionesClientes.Application.Options;

/// <summary>Sección "CargaHechos" de appsettings.json.</summary>
public class CargaHechosOptions
{
    public const string Seccion = "CargaHechos";

    /// <summary>Si es false, el Worker no carga la tabla de hechos.</summary>
    public bool Habilitada { get; set; } = true;

    /// <summary>
    /// Incremental: compara con lo que ya está en la tabla de hechos y solo inserta lo nuevo
    /// y actualiza lo que cambió (opción por defecto).
    /// Completa: vacía la tabla de hechos y la vuelve a cargar desde cero.
    /// </summary>
    public string Modo { get; set; } = "Incremental";

    public string ConexionStaging { get; set; } = "StagingDb";
    public string ConexionDataWarehouse { get; set; } = "DataWarehouseDb";

    /// <summary>Guarda cada opinión rechazada con su motivo en dbo.LogRechazoHechos.</summary>
    public bool GuardarRechazos { get; set; } = true;

    public int TimeoutSegundos { get; set; } = 120;

    public bool EsCompleta => Modo.Equals("Completa", StringComparison.OrdinalIgnoreCase);
}
