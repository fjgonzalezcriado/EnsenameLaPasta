using EnsenameLaPasta.Application.Common.Dtos;

namespace EnsenameLaPasta.Application.Common.Interfaces;

/// <summary>
/// Gestión manual de posiciones reales del usuario (alta/cierre/borrado por Id).
/// A diferencia de <see cref="IOrderService"/> (estrategia automática), permite
/// varias posiciones abiertas sobre el mismo símbolo.
/// </summary>
public interface IPositionService
{
    /// <summary>
    /// Abre una posición manual. Asegura que el símbolo esté en la watchlist
    /// (para obtener precio en vivo). Devuelve el Id de la posición creada.
    /// </summary>
    Task<Guid> OpenAsync(string symbol, decimal entryPrice, decimal quantity, DateTime? openedAtUtc = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cierra una posición abierta por Id. Devuelve false si no existe o ya está cerrada.
    /// Si <paramref name="quantity"/> se indica y es menor que la cantidad del lote, hace un
    /// CIERRE PARCIAL: la cantidad indicada se cierra (nuevo Trade) y el resto sigue abierto
    /// bajo el mismo Id original.
    /// </summary>
    Task<bool> CloseAsync(Guid id, decimal exitPrice, DateTime? closedAtUtc = null, decimal? quantity = null, CancellationToken cancellationToken = default);

    /// <summary>Elimina una posición por Id (corrección de errores). Devuelve false si no existe.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Corrige una posición ABIERTA por Id (precio de entrada, cantidad y/o fecha de compra).
    /// Devuelve false si no existe o ya está cerrada (las cerradas no se editan por aquí).
    /// </summary>
    Task<bool> EditAsync(Guid id, decimal entryPrice, decimal quantity, DateTime openedAtUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Importa posiciones desde un CSV: <c>symbol, entry, qty[, date[, exit[, closeDate]]]</c>.
    /// Si la fila trae precio de salida (<c>exit</c>), se importa como trade CERRADO (se abre y se
    /// cierra); si no, como posición abierta. Las filas con error se reportan y no abortan el resto.
    /// </summary>
    Task<ImportResultDto> ImportCsvAsync(string csv, CancellationToken cancellationToken = default);
}
