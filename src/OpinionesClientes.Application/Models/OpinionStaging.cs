namespace OpinionesClientes.Application.Models;

/// <summary>
/// Una opinión leída de staging, con la misma forma para las tres fuentes
/// (stg.Encuestas, stg.ResenasWeb y stg.ComentariosSociales se unen con UNION ALL).
/// </summary>
public class OpinionStaging
{
    /// <summary>Encuesta, ReseñaWeb o ComentarioSocial.</summary>
    public string? TipoOrigen { get; set; }

    /// <summary>Id de la opinión en su fuente (IdOpinion, IdReview o IdComment).</summary>
    public string? CodigoOrigen { get; set; }

    public string? IdCliente { get; set; }
    public string? IdProducto { get; set; }
    public string? Fuente { get; set; }
    public DateTime? Fecha { get; set; }
    public string? Comentario { get; set; }

    /// <summary>Solo las encuestas traen la clasificación escrita.</summary>
    public string? Clasificacion { get; set; }

    /// <summary>Puntaje de satisfacción de la encuesta (1-5).</summary>
    public int? Puntaje { get; set; }

    /// <summary>Rating de la reseña web (1-5).</summary>
    public int? Rating { get; set; }
}
