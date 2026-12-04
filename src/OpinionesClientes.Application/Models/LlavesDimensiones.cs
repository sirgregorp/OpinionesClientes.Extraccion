namespace OpinionesClientes.Application.Models;

/// <summary>
/// Llaves sustitutas de las dimensiones ya cargadas, leídas una sola vez antes de cargar los hechos.
/// Con estos diccionarios cada opinión busca sus llaves en memoria (lookup) en lugar de hacer
/// una consulta por fila.
/// </summary>
public class LlavesDimensiones
{
    /// <summary>IdClienteOrigen → ClienteKey.</summary>
    public Dictionary<int, int> Clientes { get; } = new();

    /// <summary>ClienteKey del miembro "Anónimo" (IdClienteOrigen NULL).</summary>
    public int? ClienteAnonimo { get; set; }

    /// <summary>IdProductoOrigen → ProductoKey.</summary>
    public Dictionary<int, int> Productos { get; } = new();

    /// <summary>NombreFuente → FuenteKey (sin distinguir mayúsculas).</summary>
    public Dictionary<string, int> Fuentes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Días que existen en Dim_Tiempo (AAAAMMDD).</summary>
    public HashSet<int> Tiempo { get; } = new();

    /// <summary>Clasificaciones que existen en Dim_Clasificacion (1, 2, 3).</summary>
    public HashSet<int> Clasificaciones { get; } = new();
}

