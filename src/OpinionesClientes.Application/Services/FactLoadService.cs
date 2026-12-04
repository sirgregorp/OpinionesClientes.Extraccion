using Microsoft.Extensions.Logging;
using OpinionesClientes.Application.Interfaces;
using OpinionesClientes.Application.Models;

namespace OpinionesClientes.Application.Services;

/// <summary>
/// Orquestador de la carga de hechos. Se ejecuta después de las dimensiones, porque cada hecho
/// necesita las llaves sustitutas que estas generan. Hoy el modelo tiene una sola tabla de hechos
/// (Fact_Opiniones); si se agrega otra, basta con registrar su cargador.
/// </summary>
public class FactLoadService : IFactLoadService
{
    private readonly IEnumerable<IFactLoader> _cargadores;
    private readonly IFactTableRepository _repositorio;
    private readonly ILogger<FactLoadService> _logger;

    public FactLoadService(IEnumerable<IFactLoader> cargadores, IFactTableRepository repositorio,
        ILogger<FactLoadService> logger)
    {
        _cargadores = cargadores;
        _repositorio = repositorio;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ResultadoCargaHechos>> EjecutarAsync(CancellationToken cancellationToken)
    {
        var idLote = Guid.NewGuid();
        var resultados = new List<ResultadoCargaHechos>();

        // Las tablas de hechos se cargan una después de otra (pueden compartir dimensiones)
        foreach (var cargador in _cargadores)
        {
            var resultado = await cargador.CargarAsync(idLote, cancellationToken);
            resultados.Add(resultado);

            try
            {
                await _repositorio.RegistrarResultadoAsync(resultado, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo registrar en la bitácora el resultado de {Tabla}", resultado.TablaDestino);
            }
        }

        return resultados;
    }
}
