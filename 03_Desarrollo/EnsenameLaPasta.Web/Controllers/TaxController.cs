using EnsenameLaPasta.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EnsenameLaPasta.Web.Controllers;

/// <summary>
/// Cálculos fiscales informativos (HV-059). No es asesoramiento fiscal.
/// </summary>
public sealed class TaxController(IFifoEstimateService fifo, IWithholdingTaxService withholding, ITargetExitPriceService targetExitPrice) : Controller
{
    private readonly IFifoEstimateService _fifo = fifo;
    private readonly IWithholdingTaxService _withholding = withholding;
    private readonly ITargetExitPriceService _targetExitPrice = targetExitPrice;

    /// <summary>
    /// Estimación de ganancia patrimonial FIFO al vender <paramref name="quantity"/> unidades de
    /// <paramref name="symbol"/>. Si no se indica <paramref name="exitPrice"/>, se usa el último
    /// precio de mercado conocido.
    /// </summary>
    [HttpGet("/api/tax/fifo-estimate")]
    public async Task<IActionResult> FifoEstimate(
        string symbol, decimal quantity, decimal? exitPrice, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(symbol))
            return BadRequest("'symbol' obligatorio.");
        if (quantity <= 0)
            return BadRequest("'quantity' debe ser > 0.");

        var result = await _fifo.EstimateAsync(symbol, quantity, exitPrice, cancellationToken);
        return Json(result);
    }

    /// <summary>
    /// Resumen de retenciones IRPF (dividendos + intereses) del año indicado (HV-060), para
    /// rellenar las casillas de rendimientos de capital mobiliario de la Declaración de la Renta.
    /// </summary>
    [HttpGet("/api/tax/withholding-summary")]
    public async Task<IActionResult> WithholdingSummary(int? year, CancellationToken cancellationToken)
    {
        var y = year ?? DateTime.UtcNow.Year;
        var result = await _withholding.GetSummaryAsync(y, cancellationToken);
        return Json(result);
    }

    /// <summary>
    /// Precio de venta necesario para obtener un BENEFICIO NETO de <paramref name="targetNetProfit"/>
    /// (ganancia tras IRPF, no el efectivo total de la venta; siempre en la divisa base de la app,
    /// p.ej. EUR, con independencia de en qué divisa cotice el instrumento) al cerrar la posición
    /// <paramref name="tradeId"/> (HV-061), descontando comisión de venta e IRPF estimado
    /// (<paramref name="taxRatePct"/>, por defecto 19) sobre la ganancia patrimonial.
    /// </summary>
    [HttpGet("/api/tax/target-exit-price")]
    public async Task<IActionResult> TargetExitPrice(
        Guid tradeId, decimal targetNetProfit, decimal taxRatePct = 19m, CancellationToken cancellationToken = default)
    {
        if (targetNetProfit <= 0)
            return BadRequest("'targetNetProfit' debe ser > 0.");
        if (taxRatePct < 0 || taxRatePct >= 100)
            return BadRequest("'taxRatePct' debe estar entre 0 y 100 (sin incluir 100).");

        try
        {
            var result = await _targetExitPrice.CalculateAsync(tradeId, targetNetProfit, taxRatePct, cancellationToken);
            return Json(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }
}
