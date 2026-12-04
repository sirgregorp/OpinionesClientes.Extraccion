using OpinionesClientes.Application.Models;

namespace OpinionesClientes.Application.Interfaces;

/// <summary>Carga una tabla de hechos del Data Warehouse a partir de staging.</summary>
public interface IFactLoader
{
    string TablaHechos { get; }
    Task<ResultadoCargaHechos> CargarAsync(Guid idLote, CancellationToken cancellationToken);
}
