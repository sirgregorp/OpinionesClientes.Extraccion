namespace OpinionesClientes.Domain.Entities.Hechos;

/// <summary>
/// Fila de dbo.Fact_Opiniones. Granularidad: una opinión (encuesta, reseña web o comentario social).
/// La llave OpinionKey (IDENTITY) y FechaCarga las pone SQL Server.
/// TipoOrigen + CodigoOrigen identifican la opinión original (dimensión degenerada) y son la llave
/// con la que se compara contra la tabla de hechos para no cargar dos veces la misma opinión.
/// </summary>
public class FactOpinion
{
    // Llaves sustitutas de las dimensiones
    public int TiempoKey { get; set; }
    public int ClienteKey { get; set; }
    public int ProductoKey { get; set; }
    public int FuenteKey { get; set; }
    public int ClasificacionKey { get; set; }

    // Dimensiones degeneradas
    public string TipoOrigen { get; set; } = string.Empty;
    public string CodigoOrigen { get; set; } = string.Empty;
    public string? Comentario { get; set; }

    // Medidas
    public byte? PuntajeSatisfaccion { get; set; }
    public byte? Rating { get; set; }
    public byte? Calificacion { get; set; }
    public byte EsPositiva { get; set; }
    public byte EsNeutra { get; set; }
    public byte EsNegativa { get; set; }
    public byte CantidadComentarios { get; set; } = 1;
}
