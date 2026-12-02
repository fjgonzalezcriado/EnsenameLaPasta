using EnsenameLaPasta.Application.Common.Interfaces;
using EnsenameLaPasta.Application.Common.Options;
using EnsenameLaPasta.Application.Services;
using EnsenameLaPasta.Domain.Entities;
using EnsenameLaPasta.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EnsenameLaPasta.Tests.Application;

public sealed class WithholdingTaxServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<TradingDbContext> _options;

    public WithholdingTaxServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<TradingDbContext>().UseSqlite(_connection).Options;
        using var ctx = new TradingDbContext(_options);
        ctx.Database.EnsureCreated();
    }

    private TradingDbContext NewContext() => new(_options);

    private static WithholdingTaxService NewService(TradingDbContext ctx, IFxRateProvider? fx = null)
        => new(ctx, fx ?? new StubFxRateProvider(), Options.Create(new FxOptions { BaseCurrency = "EUR" }));

    [Fact]
    public async Task GetSummaryAsync_DividendoConRetencionConocida_SumaBrutoYRetencion()
    {
        await using (var ctx = NewContext())
        {
            // Neto 0.06, retención 0.02 → bruto 0.08 (caso real NVDA HV-060).
            ctx.Dividends.Add(Dividend.Create("NVDA", 0.06m, new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc), "EUR", withholdingTax: 0.02m));
            await ctx.SaveChangesAsync();
        }

        await using var ctx2 = NewContext();
        var result = await NewService(ctx2).GetSummaryAsync(2026);

        Assert.Equal(0.08m, result.DividendsGross);
        Assert.Equal(0.02m, result.DividendsWithheld);
        Assert.Equal(0, result.DividendsMissingCount);
        Assert.Single(result.Items);
    }

    [Fact]
    public async Task GetSummaryAsync_DividendoSinRetencionConocida_NoSumaYCuentaComoFaltante()
    {
        await using (var ctx = NewContext())
        {
            // Dividendo "antiguo" sin desglose (solo neto, como los del extracto 2025 sin CSV con columna tax).
            ctx.Dividends.Add(Dividend.Create("AEM", 2.27m, new DateTime(2026, 9, 15, 0, 0, 0, DateTimeKind.Utc), "EUR"));
            await ctx.SaveChangesAsync();
        }

        await using var ctx2 = NewContext();
        var result = await NewService(ctx2).GetSummaryAsync(2026);

        Assert.Equal(0m, result.DividendsGross);
        Assert.Equal(0m, result.DividendsWithheld);
        Assert.Equal(1, result.DividendsMissingCount);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task GetSummaryAsync_IntereseConRetencion19Porciento_SumaAInterestTotals()
    {
        await using (var ctx = NewContext())
        {
            // Caso real verificado contra el extracto: neto 22.33, retención 5.24 (19%), bruto 27.57.
            ctx.CashMovements.Add(CashMovement.Create(22.33m, "intereses", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), "EUR", withholdingTax: 5.24m));
            // Un movimiento que NO es de intereses no debe entrar en el cómputo aunque tenga retención.
            ctx.CashMovements.Add(CashMovement.Create(1000m, "transferencia", new DateTime(2026, 2, 27, 0, 0, 0, DateTimeKind.Utc), "EUR"));
            await ctx.SaveChangesAsync();
        }

        await using var ctx2 = NewContext();
        var result = await NewService(ctx2).GetSummaryAsync(2026);

        Assert.Equal(27.57m, result.InterestGross);
        Assert.Equal(5.24m, result.InterestWithheld);
        Assert.Equal(0, result.InterestMissingCount);
        Assert.Single(result.Items);
    }

    [Fact]
    public async Task GetSummaryAsync_FiltraPorAnio_NoMezclaOtrosAnios()
    {
        await using (var ctx = NewContext())
        {
            ctx.Dividends.Add(Dividend.Create("NVDA", 0.06m, new DateTime(2025, 12, 24, 0, 0, 0, DateTimeKind.Utc), "EUR", withholdingTax: 0.02m));
            ctx.Dividends.Add(Dividend.Create("CRM", 3.79m, new DateTime(2026, 7, 2, 0, 0, 0, DateTimeKind.Utc), "EUR", withholdingTax: 1.71m));
            await ctx.SaveChangesAsync();
        }

        await using var ctx2 = NewContext();
        var result2025 = await NewService(ctx2).GetSummaryAsync(2025);
        await using var ctx3 = NewContext();
        var result2026 = await NewService(ctx3).GetSummaryAsync(2026);

        Assert.Equal(0.08m, result2025.DividendsGross);
        Assert.Equal(5.50m, result2026.DividendsGross);
        Assert.Contains(2025, result2026.AvailableYears);
        Assert.Contains(2026, result2026.AvailableYears);
    }

    [Fact]
    public async Task GetSummaryAsync_DivisaDistintaDeBase_ConvierteConElTipoDeCambio()
    {
        await using (var ctx = NewContext())
        {
            ctx.Dividends.Add(Dividend.Create("AAPL", 10m, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc), "USD", withholdingTax: 2m));
            await ctx.SaveChangesAsync();
        }

        var fx = new StubFxRateProvider(new Dictionary<(string, string), decimal> { [("USD", "EUR")] = 0.9m });

        await using var ctx2 = NewContext();
        var result = await NewService(ctx2, fx).GetSummaryAsync(2026);

        // Bruto 12 USD * 0.9 = 10.80 EUR; retención 2 USD * 0.9 = 1.80 EUR.
        Assert.Equal(10.80m, result.DividendsGross);
        Assert.Equal(1.80m, result.DividendsWithheld);
    }

    public void Dispose() => _connection.Dispose();

    private sealed class StubFxRateProvider(Dictionary<(string, string), decimal>? rates = null) : IFxRateProvider
    {
        private readonly Dictionary<(string, string), decimal> _rates = rates ?? [];

        public Task<decimal> GetRateAsync(string from, string to, CancellationToken cancellationToken = default)
        {
            var f = (from ?? "").ToUpperInvariant();
            var t = (to ?? "").ToUpperInvariant();
            if (f.Length == 0 || t.Length == 0 || f == t) return Task.FromResult(1m);
            return Task.FromResult(_rates.GetValueOrDefault((f, t), 1m));
        }
    }
}
