using OpinionesClientes.Application.Models;
using OpinionesClientes.Domain.Entities.Hechos;

namespace OpinionesClientes.Application.Interfaces;

/// <summary>Lectura de llaves de las dimensiones y escritura de la tabla de hechos en OpinionesDW.</summary>
public interface IFactTableRepository
{
    /// <summary>Lee las llaves sustitutas de las cinco dimensiones para hacer el lookup en memoria.</summary>
    Task<LlavesDimensiones> ObtenerLlavesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Guarda las filas en dbo.Fact_Opiniones cargando solo lo necesario:
    /// (modo Completa: vacía la tabla primero) → descarta las que ya están iguales →
    /// actualiza las que cambiaron → inserta las nuevas. Todo en una transacción.
    /// </summary>
    Task<ResultadoGuardadoHechos> GuardarHechosAsync(IReadOnlyCollection<FactOpinion> filas, bool cargaCompleta,
        CancellationToken cancellationToken);

    Task RegistrarResultadoAsync(ResultadoCargaHechos resultado, CancellationToken cancellationToken);
}
