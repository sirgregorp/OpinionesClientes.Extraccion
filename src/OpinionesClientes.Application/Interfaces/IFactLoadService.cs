using OpinionesClientes.Application.Models;

namespace OpinionesClientes.Application.Interfaces;

/// <summary>Orquesta la carga de las tablas de hechos (se ejecuta después de las dimensiones).</summary>
public interface IFactLoadService
{
    Task<IReadOnlyList<ResultadoCargaHechos>> EjecutarAsync(CancellationToken cancellationToken);
}
