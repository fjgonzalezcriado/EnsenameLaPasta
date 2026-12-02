using EnsenameLaPasta.Application.Common.Dtos;
using EnsenameLaPasta.Application.Common.Interfaces;
using EnsenameLaPasta.Application.Common.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EnsenameLaPasta.Application.Services;

/// <summary>
/// Resumen anual de retenciones IRPF sobre dividendos e intereses (HV-060). Solo cuenta los
/// movimientos con retención conocida (<c>WithholdingTax</c> no nulo); los que no la tienen (p.ej.
/// dividendos antiguos cuya fuente solo daba el neto) se señalan aparte en vez de estimarlos, porque
/// el % de retención de dividendos no es uniforme (a diferencia del de intereses, que sí es un 19%
/// consistente en esta cuenta).
/// </summary>
public sealed class WithholdingTaxService(ITradingDbContext db, IFxRateProvider fx, IOptions<FxOptions> fxOptions) : IWithholdingTaxService
{
    private readonly ITradingDbContext _db = db;
    private readonly IFxRateProvider _fx = fx;
    private readonly IOptions<FxOptions> _fxOptions = fxOptions;

    public async Task<WithholdingYearSummaryDto> GetSummaryAsync(int year, CancellationToken cancellationToken = default)
    {
        var baseCurrency = (_fxOptions.Value.BaseCurrency ?? "EUR").Trim().ToUpperInvariant();

        // SQLite almacena decimal como TEXT: traer a memoria y agregar en C# (mismo patrón que DashboardService).
        var dividends = await _db.Dividends.ToListAsync(cancellationToken);
        var movements = await _db.CashMovements.ToListAsync(cancellationToken);
        var interestMovements = movements.Where(m => m.Note.Contains("interes", StringComparison.OrdinalIgnoreCase)).ToList();

        var dividendsOfYear = dividends.Where(d => d.ReceivedAt.Year == year).ToList();
        var interestOfYear = interestMovements.Where(m => m.CreatedAt.Year == year).ToList();

        var currencies = dividendsOfYear.Select(d => Norm(d.Currency, baseCurrency))
            .Concat(interestOfYear.Select(m => Norm(m.Currency, baseCurrency)))
            .Distinct();

        var rateByCcy = new Dictionary<string, decimal>();
        foreach (var ccy in currencies)
            rateByCcy[ccy] = await _fx.GetRateAsync(ccy, baseCurrency, cancellationToken);

        decimal RateOf(string? ccy) => rateByCcy.GetValueOrDefault(Norm(ccy, baseCurrency), 1m);

        var items = new List<WithholdingItemDto>();

        decimal divGross = 0, divWithheld = 0;
        var divMissing = 0;
        foreach (var d in dividendsOfYear.OrderBy(d => d.ReceivedAt))
        {
            if (d.WithholdingTax is null || d.GrossAmount is null)
            {
                divMissing++;
                continue;
            }
            divGross += d.GrossAmount.Value * RateOf(d.Currency);
            divWithheld += d.WithholdingTax.Value * RateOf(d.Currency);
            items.Add(new WithholdingItemDto("Dividendo", d.Symbol, d.ReceivedAt, d.GrossAmount.Value, d.WithholdingTax.Value, d.Currency));
        }

        decimal intGross = 0, intWithheld = 0;
        var intMissing = 0;
        foreach (var m in interestOfYear.OrderBy(m => m.CreatedAt))
        {
            if (m.WithholdingTax is null || m.GrossAmount is null)
            {
                intMissing++;
                continue;
            }
            intGross += m.GrossAmount.Value * RateOf(m.Currency);
            intWithheld += m.WithholdingTax.Value * RateOf(m.Currency);
            items.Add(new WithholdingItemDto("Interés", "Intereses", m.CreatedAt, m.GrossAmount.Value, m.WithholdingTax.Value, m.Currency));
        }

        var availableYears = dividends.Select(d => d.ReceivedAt.Year)
            .Concat(interestMovements.Select(m => m.CreatedAt.Year))
            .Distinct()
            .OrderDescending()
            .ToList();

        return new WithholdingYearSummaryDto(
            year,
            baseCurrency,
            Math.Round(divGross, 2),
            Math.Round(divWithheld, 2),
            divMissing,
            Math.Round(intGross, 2),
            Math.Round(intWithheld, 2),
            intMissing,
            Math.Round(divGross + intGross, 2),
            Math.Round(divWithheld + intWithheld, 2),
            [.. items.OrderBy(i => i.Date)],
            availableYears);
    }

    private static string Norm(string? currency, string baseCurrency)
    {
        var v = (currency ?? string.Empty).Trim().ToUpperInvariant();
        return v.Length == 0 ? baseCurrency : v;
    }
}
