using EnsenameLaPasta.Application.Common.Dtos;
using EnsenameLaPasta.Application.Common.Interfaces;
using EnsenameLaPasta.Application.Common.Options;
using EnsenameLaPasta.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EnsenameLaPasta.Application.Services;

/// <summary>
/// Resuelve, para una posición abierta, el precio de venta necesario para obtener un BENEFICIO
/// neto objetivo (HV-061), es decir, la ganancia patrimonial ya descontado el IRPF estimado (la
/// comisión de venta se descuenta aparte, como coste de la operación, no del beneficio gravable).
/// No es el efectivo total de la venta (eso incluiría la devolución del capital invertido): pedir
/// un beneficio neto de 150 € siempre implica vender POR ENCIMA del coste de adquisición, nunca con
/// pérdida — si se pidiera el efectivo total en su lugar, un objetivo pequeño frente al valor de la
/// posición daría un precio de venta absurdamente bajo (y hasta con pérdida) solo para "cuadrar" el
/// total, que es precisamente la confusión que esto evita.
/// El beneficio neto, la comisión, la ganancia y el impuesto se piden y calculan siempre en divisa
/// base (p.ej. EUR) — independientemente de en qué divisa cotice el instrumento — y solo el precio
/// de venta resultante se devuelve en la divisa nativa, que es la que hay que indicar al cerrar la
/// posición.
/// </summary>
public sealed class TargetExitPriceService(ITradingDbContext db, IFxRateProvider fx, IOptions<BrokerOptions> broker, IOptions<FxOptions> fxOptions) : ITargetExitPriceService
{
    private readonly ITradingDbContext _db = db;
    private readonly IFxRateProvider _fx = fx;
    private readonly IOptions<BrokerOptions> _broker = broker;
    private readonly IOptions<FxOptions> _fxOptions = fxOptions;

    public async Task<TargetExitPriceDto> CalculateAsync(Guid tradeId, decimal targetNetProfitBase, decimal taxRatePct, CancellationToken cancellationToken = default)
    {
        if (targetNetProfitBase <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetNetProfitBase), "El beneficio neto objetivo debe ser > 0.");
        if (taxRatePct < 0 || taxRatePct >= 100)
            throw new ArgumentOutOfRangeException(nameof(taxRatePct), "El tipo de IRPF debe estar entre 0 y 100 (sin incluir 100).");

        var trade = await _db.Trades.FirstOrDefaultAsync(t => t.Id == tradeId, cancellationToken)
            ?? throw new ArgumentException("No existe esa posición.", nameof(tradeId));
        if (trade.Status != TradeStatus.Open)
            throw new ArgumentException("La posición ya está cerrada.", nameof(tradeId));

        var baseCurrency = (_fxOptions.Value.BaseCurrency ?? "EUR").Trim().ToUpperInvariant();
        var currency = await _db.TrackedSymbols
            .Where(ts => ts.Symbol == trade.Symbol)
            .Select(ts => ts.Currency)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
        var nativeCurrency = currency.Trim().Length == 0 ? baseCurrency : currency.Trim().ToUpperInvariant();

        // Unidades de divisa base por 1 unidad de la divisa nativa (1 si coinciden).
        var fxRate = await _fx.GetRateAsync(nativeCurrency, baseCurrency, cancellationToken);

        // Comisión ya registrada (Trade.Commission) está en divisa base (HV-050); el precio/cantidad son nativos.
        var costBasisBase = trade.EntryPrice * trade.Quantity * fxRate + trade.Commission;
        var sellCommissionBase = _broker.Value.CommissionPerOrder;
        var rate = taxRatePct / 100m;

        // BeneficioNeto = Ganancia·(1−r)  =>  Ganancia = BeneficioNeto / (1−r). Al exigir
        // BeneficioNeto > 0, la ganancia despejada es siempre > 0 (venta por encima del coste).
        var gainBase = targetNetProfitBase / (1 - rate);
        var taxBase = gainBase * rate;
        var proceedsBase = gainBase + costBasisBase + sellCommissionBase;
        var netProfitBase = gainBase - taxBase;
        var exitPrice = fxRate != 0 ? (proceedsBase / fxRate) / trade.Quantity : 0m;

        string? message = null;
        if (exitPrice <= 0)
            message = "El beneficio neto indicado no da un precio de venta positivo; revisa el importe.";

        return new TargetExitPriceDto(
            trade.Id,
            trade.Symbol,
            nativeCurrency,
            baseCurrency,
            Math.Round(fxRate, 6),
            trade.Quantity,
            trade.EntryPrice,
            Math.Round(costBasisBase, 4),
            Math.Round(sellCommissionBase, 4),
            taxRatePct,
            targetNetProfitBase,
            Math.Round(exitPrice, 4),
            Math.Round(proceedsBase, 4),
            Math.Round(gainBase, 4),
            Math.Round(taxBase, 4),
            Math.Round(netProfitBase, 4),
            message);
    }
}
