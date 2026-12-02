using EnsenameLaPasta.Application.Common.Dtos;

namespace EnsenameLaPasta.Application.Common.Interfaces;

/// <summary>
/// Precio de venta necesario para obtener un neto objetivo en una posición abierta (HV-061),
/// descontando comisión de venta e impuesto estimado sobre la ganancia patrimonial.
/// </summary>
public interface ITargetExitPriceService
{
    /// <param name="tradeId">Posición abierta sobre la que calcular.</param>
    /// <param name="targetNetProfitBase">Beneficio neto (tras impuestos, no el efectivo total de la venta) que se desea obtener (&gt; 0), en la divisa base de la app (p.ej. EUR), independientemente de en qué divisa cotice el instrumento.</param>
    /// <param name="taxRatePct">Tipo de IRPF a aplicar sobre la ganancia (0-100; p.ej. 19).</param>
    Task<TargetExitPriceDto> CalculateAsync(Guid tradeId, decimal targetNetProfitBase, decimal taxRatePct, CancellationToken cancellationToken = default);
}
