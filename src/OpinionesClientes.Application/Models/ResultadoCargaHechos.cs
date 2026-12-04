namespace OpinionesClientes.Application.Models;

/// <summary>Una opinión que no se cargó en la tabla de hechos y el motivo (se guarda en dbo.LogRechazoHechos).</summary>
public record RechazoHecho(string TipoOrigen, string CodigoOrigen, string Motivo);

/// <summary>Conteos de una fuente (encuestas, reseñas o comentarios).</summary>
public class ConteoPorOrigen
{
    public string TipoOrigen { get; init; } = string.Empty;
    public int Leidos { get; set; }
    public int Validos { get; set; }
    public int Rechazados { get; set; }
}

/// <summary>Conteos que devuelve el repositorio al guardar los hechos.</summary>
public record ResultadoGuardadoHechos(int Limpiados, int Insertados, int Actualizados, int SinCambios, int TotalEnTabla);

/// <summary>Resultado de cargar una tabla de hechos: se muestra en consola y se guarda en dbo.LogCargaHechos.</summary>
public class ResultadoCargaHechos
{
    public Guid IdLote { get; init; }
    public string TablaDestino { get; init; } = string.Empty;
    public string TablaOrigen { get; init; } = string.Empty;
    public string Modo { get; init; } = string.Empty;

    public int RegistrosLeidos { get; set; }
    public int RegistrosRechazados { get; set; }

    /// <summary>Filas borradas de la tabla de hechos antes de cargar (solo en modo Completa).</summary>
    public int Limpiados { get; set; }

    public int Insertados { get; set; }
    public int Actualizados { get; set; }

    /// <summary>Opiniones que ya estaban iguales en la tabla de hechos: no se vuelven a cargar.</summary>
    public int SinCambios { get; set; }

    public int TotalEnTabla { get; set; }

    public List<ConteoPorOrigen> PorOrigen { get; } = new();
    public List<RechazoHecho> Rechazos { get; } = new();

    public DateTime FechaInicio { get; set; }
    public DateTime FechaFin { get; set; }
    public long DuracionMs { get; set; }

    public bool Exitoso { get; set; }
    public string? MensajeError { get; set; }
    public string Estado => Exitoso ? "OK" : "ERROR";
}
