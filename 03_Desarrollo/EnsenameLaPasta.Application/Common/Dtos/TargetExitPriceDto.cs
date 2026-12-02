namespace EnsenameLaPasta.Application.Common.Dtos;

/// <summary>
/// Precio de venta necesario para obtener un BENEFICIO NETO objetivo al cerrar una posición abierta
/// (HV-061) — la ganancia patrimonial ya descontado el IRPF estimado, no el efectivo total de la
/// venta (que incluiría la devolución del capital invertido). Pedir un beneficio neto siempre
/// implica vender por encima del coste de adquisición. Las ganancias patrimoniales no llevan
/// retención a la venta (a diferencia de dividendos e intereses); esta es una estimación informativa
/// con el tipo que indique el usuario, no asesoramiento fiscal — el tipo real depende de las rentas
/// del ahorro agregadas del año.
/// </summary>
/// <param name="Currency">Divisa nativa del instrumento: la de <see cref="EntryPrice"/> y <see cref="RequiredExitPrice"/> (el precio que hay que indicar al cerrar la posición).</param>
/// <param name="BaseCurrency">Divisa en la que se pide, calcula y devuelve el beneficio/comisión/ganancia/impuesto (siempre la divisa base de la app, p.ej. EUR) — así el objetivo no depende de en qué divisa cotice el instrumento.</param>
/// <param name="FxRate">Tipo de cambio usado: unidades de <see cref="BaseCurrency"/> por 1 unidad de <see cref="Currency"/> (1 si coinciden).</param>
/// <param name="CostBasisBase">Coste de adquisición en divisa base: <c>EntryPrice × Quantity</c> convertido + comisión de compra ya registrada (esta última ya está en divisa base).</param>
/// <param name="TargetNetProfitBase">Beneficio neto (tras impuestos) que se desea obtener con la venta, en divisa base.</param>
/// <param name="EstimatedGainBase">Ganancia patrimonial bruta estimada en divisa base: <c>ProceedsBase − CostBasisBase − SellCommissionBase</c>.</param>
/// <param name="EstimatedNetProfitBase">Beneficio neto resultante (<c>EstimatedGainBase − EstimatedTaxBase</c>); debe coincidir con <see cref="TargetNetProfitBase"/>.</param>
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
    decimal TargetNetProfitBase,
    decimal RequiredExitPrice,
    decimal EstimatedProceedsBase,
    decimal EstimatedGainBase,
    decimal EstimatedTaxBase,
    decimal EstimatedNetProfitBase,
    string? Message);
