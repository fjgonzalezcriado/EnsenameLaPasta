using EnsenameLaPasta.Application.Common.Dtos;
using EnsenameLaPasta.Application.Common.Interfaces;
using EnsenameLaPasta.Application.Common.Options;
using EnsenameLaPasta.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EnsenameLaPasta.Application.Services;

/// <summary>
/// Resuelve, para una posición abierta, el precio de venta necesario para obtener un neto objetivo
/// (HV-061), despejando la comisión de venta y el IRPF estimado sobre la ganancia. El neto, la
/// comisión, la ganancia y el impuesto se piden y calculan siempre en divisa base (p.ej. EUR) —
/// independientemente de en qué divisa cotice el instrumento — y solo el precio de venta resultante
/// se devuelve en la divisa nativa, que es la que hay que indicar al cerrar la posición.
/// </summary>
public sealed class TargetExitPriceService(ITradingDbContext db, IFxRateProvider fx, IOptions<BrokerOptions> broker, IOptions<FxOptions> fxOptions) : ITargetExitPriceService
{
    private readonly ITradingDbContext _db = db;
    private readonly IFxRateProvider _fx = fx;
    private readonly IOptions<BrokerOptions> _broker = broker;
    private readonly IOptions<FxOptions> _fxOptions = fxOptions;

    public async Task<TargetExitPriceDto> CalculateAsync(Guid tradeId, decimal targetNetBase, decimal taxRatePct, CancellationToken cancellationToken = default)
    {
        if (targetNetBase <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetNetBase), "El neto objetivo debe ser > 0.");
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

        // Sin impuesto: el neto objetivo solo cubre comisión de venta (no hay ganancia que gravar).
        var proceedsBase = targetNetBase + sellCommissionBase;
        var gainBase = proceedsBase - costBasisBase - sellCommissionBase;

        if (gainBase > 0)
        {
            // Con ganancia: despejar Proceeds de Neto = Proceeds·(1−r) − Comisión·(1−r) + r·CosteBase.
            proceedsBase = (targetNetBase - rate * costBasisBase) / (1 - rate) + sellCommissionBase;
            gainBase = proceedsBase - costBasisBase - sellCommissionBase;
        }

        var taxBase = gainBase > 0 ? gainBase * rate : 0m;
        var netBase = proceedsBase - sellCommissionBase - taxBase;
        var exitPrice = fxRate != 0 ? (proceedsBase / fxRate) / trade.Quantity : 0m;

        string? message = null;
        if (exitPrice <= 0)
            message = "El neto objetivo indicado no da un precio de venta positivo; revisa el importe.";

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
            targetNetBase,
            Math.Round(exitPrice, 4),
            Math.Round(proceedsBase, 4),
            Math.Round(gainBase, 4),
            Math.Round(taxBase, 4),
            Math.Round(netBase, 4),
            message);
    }
}
