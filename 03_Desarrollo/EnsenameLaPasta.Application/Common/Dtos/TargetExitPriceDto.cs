namespace EnsenameLaPasta.Application.Common.Dtos;

/// <summary>
/// Precio de venta necesario para obtener un importe neto objetivo al cerrar una posición abierta
/// (HV-061), descontando la comisión de venta y una estimación del IRPF sobre la ganancia
/// patrimonial. Las ganancias patrimoniales no llevan retención a la venta (a diferencia de
/// dividendos e intereses); esta es una estimación informativa con el tipo que indique el usuario,
/// no asesoramiento fiscal — el tipo real depende de las rentas del ahorro agregadas del año.
/// </summary>
/// <param name="Currency">Divisa nativa del instrumento: la de <see cref="EntryPrice"/> y <see cref="RequiredExitPrice"/> (el precio que hay que indicar al cerrar la posición).</param>
/// <param name="BaseCurrency">Divisa en la que se pide, calcula y devuelve el neto/comisión/ganancia/impuesto (siempre la divisa base de la app, p.ej. EUR) — así el neto objetivo no depende de en qué divisa cotice el instrumento.</param>
/// <param name="FxRate">Tipo de cambio usado: unidades de <see cref="BaseCurrency"/> por 1 unidad de <see cref="Currency"/> (1 si coinciden).</param>
/// <param name="CostBasisBase">Coste de adquisición en divisa base: <c>EntryPrice × Quantity</c> convertido + comisión de compra ya registrada (esta última ya está en divisa base).</param>
/// <param name="EstimatedGainBase">Ganancia patrimonial estimada en divisa base: <c>ProceedsBase − CostBasisBase − SellCommissionBase</c>.</param>
public sealed record TargetExitPriceDto(
    Guid TradeId,
    string Symbol,
    string Currency,
    string BaseCurrency,
    decimal FxRate,
    decimal Quantity,
    decimal EntryPrice,
    decimal CostBasisBase,
    decimal SellCommissionBase,
    decimal TaxRatePct,
    decimal TargetNetBase,
    decimal RequiredExitPrice,
    decimal EstimatedProceedsBase,
    decimal EstimatedGainBase,
    decimal EstimatedTaxBase,
    decimal EstimatedNetBase,
    string? Message);
