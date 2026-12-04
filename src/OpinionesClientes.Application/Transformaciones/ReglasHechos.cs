using System.Globalization;
using System.Text;
using OpinionesClientes.Application.Models;
using OpinionesClientes.Domain.Entities.Hechos;

namespace OpinionesClientes.Application.Transformaciones;

/// <summary>
/// Reglas para convertir las opiniones de staging en filas de Fact_Opiniones.
/// Igual que ReglasDimensiones, son funciones puras: no tocan la base de datos.
/// Aquí se decide qué entra a la tabla de hechos y qué no ("solo lo necesario"):
/// una opinión solo se carga si encuentra todas sus llaves en las dimensiones.
/// </summary>
public static class ReglasHechos
{
    public const string Encuesta = "Encuesta";
    public const string ResenaWeb = "ReseñaWeb";
    public const string ComentarioSocial = "ComentarioSocial";

    /// <summary>Las reseñas web no traen fuente: todas vienen del sitio web.</summary>
    public const string FuenteSitioWeb = "SitioWeb";

    // Palabras clave para clasificar el texto de reseñas y comentarios (sin tildes, en minúsculas).
    // Primero se buscan las negativas para que "insatisfecho" o "no cumple" no cuenten como positivas.
    private static readonly string[] PalabrasNegativas =
    {
        "mala calidad", "pesima", "pesimo", "danado", "tardio", "no cumple", "no funciona",
        "decepcion", "insatisfech", "se rompio", "no volveria", "no lo recomiendo"
    };

    private static readonly string[] PalabrasPositivas =
    {
        "excelente", "recomiend", "recomendable", "satisfecho", "contento", "perfecto",
        "me encanta", "calidad-precio", "calidad superior", "buenisimo", "genial"
    };

    /// <summary>
    /// Convierte las opiniones de staging en hechos. Cada opinión pasa por estas reglas, en orden:
    /// código y duplicados → fecha en Dim_Tiempo → cliente → producto → fuente →
    /// calificación 1-5 → clasificación. Si alguna falla, la opinión se rechaza con su motivo.
    /// </summary>
    public static (List<FactOpinion> Filas, List<RechazoHecho> Rechazos) Transformar(
        IEnumerable<OpinionStaging> opiniones, LlavesDimensiones llaves)
    {
        var filas = new List<FactOpinion>();
        var rechazos = new List<RechazoHecho>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var o in opiniones)
        {
            var tipo = NormalizarTipo(o.TipoOrigen);
            var codigo = ReglasDimensiones.LimpiarTexto(o.CodigoOrigen, 30);
            var motivos = new List<string>();

            if (tipo is null) motivos.Add($"Tipo de origen desconocido ({o.TipoOrigen})");
            if (codigo is null) motivos.Add("Opinión sin código de origen");

            // Una opinión repetida en staging solo se carga una vez
            if (tipo is not null && codigo is not null && !vistos.Add($"{tipo}|{codigo}"))
            {
                rechazos.Add(new RechazoHecho(tipo, codigo, "Duplicada en staging"));
                continue;
            }

            // Tiempo: la fecha debe existir en el calendario
            int? tiempoKey = null;
            if (o.Fecha is null)
                motivos.Add("Sin fecha");
            else
            {
                var f = o.Fecha.Value;
                var llave = f.Year * 10000 + f.Month * 100 + f.Day;
                if (llaves.Tiempo.Contains(llave)) tiempoKey = llave;
                else motivos.Add($"Fecha {f:yyyy-MM-dd} no existe en Dim_Tiempo");
            }

            // Cliente: los comentarios sociales sin cliente van al miembro Anónimo
            int? clienteKey = null;
            var idCliente = ReglasDimensiones.ObtenerId(o.IdCliente);
            if (string.IsNullOrWhiteSpace(o.IdCliente))
            {
                if (tipo == ComentarioSocial && llaves.ClienteAnonimo is not null) clienteKey = llaves.ClienteAnonimo;
                else motivos.Add("Sin cliente");
            }
            else if (idCliente is not null && llaves.Clientes.TryGetValue(idCliente.Value, out var ck))
                clienteKey = ck;
            else
                motivos.Add($"Cliente {o.IdCliente!.Trim()} no existe en Dim_Cliente");

            // Producto
            int? productoKey = null;
            var idProducto = ReglasDimensiones.ObtenerId(o.IdProducto);
            if (idProducto is not null && llaves.Productos.TryGetValue(idProducto.Value, out var pk))
                productoKey = pk;
            else
                motivos.Add(string.IsNullOrWhiteSpace(o.IdProducto)
                    ? "Sin producto"
                    : $"Producto {o.IdProducto.Trim()} no existe en Dim_Producto");

            // Fuente
            int? fuenteKey = null;
            var fuente = tipo == ResenaWeb ? FuenteSitioWeb : ReglasDimensiones.LimpiarTexto(o.Fuente, 100);
            if (fuente is not null && llaves.Fuentes.TryGetValue(fuente, out var fk))
                fuenteKey = fk;
            else
                motivos.Add($"Fuente '{fuente}' no existe en Dim_Fuente");

            // Medidas: puntaje de la encuesta o rating de la reseña (escala 1-5)
            var puntaje = tipo == Encuesta ? o.Puntaje : null;
            var rating = tipo == ResenaWeb ? o.Rating : null;
            var calificacion = puntaje ?? rating;
            if (calificacion is not null && (calificacion < 1 || calificacion > 5))
                motivos.Add($"Calificación {calificacion} fuera del rango 1-5");

            // Clasificación
            var comentario = ReglasDimensiones.LimpiarTexto(o.Comentario, 1000);
            var clasificacionKey = tipo == Encuesta
                ? ReglasDimensiones.ClasificacionKeyDe(o.Clasificacion)
                : ClasificarTexto(comentario) ?? ClasificacionPorCalificacion(rating);
            if (clasificacionKey is null || !llaves.Clasificaciones.Contains(clasificacionKey.Value))
                motivos.Add(tipo == Encuesta
                    ? $"Clasificación '{o.Clasificacion}' no reconocida"
                    : "No se pudo clasificar el comentario");

            if (motivos.Count > 0)
            {
                rechazos.Add(new RechazoHecho(tipo ?? (o.TipoOrigen ?? "?"), codigo ?? "?", string.Join("; ", motivos)));
                continue;
            }

            filas.Add(new FactOpinion
            {
                TiempoKey = tiempoKey!.Value,
                ClienteKey = clienteKey!.Value,
                ProductoKey = productoKey!.Value,
                FuenteKey = fuenteKey!.Value,
                ClasificacionKey = clasificacionKey!.Value,
                TipoOrigen = tipo!,
                CodigoOrigen = codigo!,
                Comentario = comentario,
                PuntajeSatisfaccion = (byte?)puntaje,
                Rating = (byte?)rating,
                Calificacion = (byte?)calificacion,
                EsPositiva = (byte)(clasificacionKey == 1 ? 1 : 0),
                EsNeutra = (byte)(clasificacionKey == 2 ? 1 : 0),
                EsNegativa = (byte)(clasificacionKey == 3 ? 1 : 0),
                CantidadComentarios = 1
            });
        }

        return (filas, rechazos);
    }

    /// <summary>
    /// Clasifica el texto por palabras clave: 1 positiva, 3 negativa, 2 neutra si no tiene
    /// ninguna de las dos. Devuelve null si no hay texto.
    /// </summary>
    public static int? ClasificarTexto(string? comentario)
    {
        if (string.IsNullOrWhiteSpace(comentario)) return null;
        var texto = QuitarTildes(comentario).ToLowerInvariant();

        if (PalabrasNegativas.Any(texto.Contains)) return 3;
        if (PalabrasPositivas.Any(texto.Contains)) return 1;
        return 2;
    }

    /// <summary>Si la reseña no tiene texto se usa el rating: 4-5 positiva, 3 neutra, 1-2 negativa.</summary>
    public static int? ClasificacionPorCalificacion(int? calificacion) => calificacion switch
    {
        >= 4 and <= 5 => 1,
        3 => 2,
        >= 1 and <= 2 => 3,
        _ => null
    };

    /// <summary>Acepta "Encuesta", "ResenaWeb"/"ReseñaWeb" y "ComentarioSocial"/"RedSocial".</summary>
    public static string? NormalizarTipo(string? tipo) =>
        QuitarTildes(tipo ?? string.Empty).Replace("ñ", "n").Trim().ToLowerInvariant() switch
        {
            "encuesta" => Encuesta,
            "resenaweb" => ResenaWeb,
            "comentariosocial" or "redsocial" => ComentarioSocial,
            _ => null
        };

    private static string QuitarTildes(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
