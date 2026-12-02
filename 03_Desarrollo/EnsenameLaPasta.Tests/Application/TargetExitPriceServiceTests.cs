using EnsenameLaPasta.Application.Common.Interfaces;
using EnsenameLaPasta.Application.Common.Options;
using EnsenameLaPasta.Application.Services;
using EnsenameLaPasta.Domain.Entities;
using EnsenameLaPasta.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EnsenameLaPasta.Tests.Application;

public sealed class TargetExitPriceServiceTests : IDisposable
{
    private static readonly DateTime BaseTime = new(2026, 6, 16, 9, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<TradingDbContext> _options;

    public TargetExitPriceServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<TradingDbContext>().UseSqlite(_connection).Options;
        using var ctx = new TradingDbContext(_options);
        ctx.Database.EnsureCreated();
    }

    private TradingDbContext NewContext() => new(_options);

    private static TargetExitPriceService NewService(TradingDbContext ctx, decimal sellCommission = 1m, IFxRateProvider? fx = null)
        => new(ctx, fx ?? new StubFxRateProvider(), Options.Create(new BrokerOptions { CommissionPerOrder = sellCommission }), Options.Create(new FxOptions { BaseCurrency = "EUR" }));

    [Fact]
    public async Task CalculateAsync_ConGanancia_DespejaPrecioAplicandoImpuesto()
    {
        Guid tradeId;
        await using (var ctx = NewContext())
        {
            var trade = Trade.Open("AAA", 100m, 10m, BaseTime);
            ctx.Trades.Add(trade);
            await ctx.SaveChangesAsync();
            tradeId = trade.Id;
        }

        await using var ctx2 = NewContext();
        // Sin TrackedSymbol -> divisa nativa = base (EUR), fx=1: mismo resultado que trabajar directo en EUR.
        var result = await NewService(ctx2).CalculateAsync(tradeId, targetNetBase: 2000m, taxRatePct: 20m);

        // CosteBase=1000, comisión venta=1 → con ganancia: proceeds=2251, exit=225.1, tax=250, net=2000.
        Assert.Equal(225.1m, result.RequiredExitPrice);
        Assert.Equal(1250m, result.EstimatedGainBase);
        Assert.Equal(250m, result.EstimatedTaxBase);
        Assert.Equal(2000m, result.EstimatedNetBase);
        Assert.Equal("EUR", result.Currency);
        Assert.Equal(1m, result.FxRate);
    }

    [Fact]
    public async Task CalculateAsync_NetoPorDebajoDelCoste_NoAplicaImpuesto()
    {
        Guid tradeId;
        await using (var ctx = NewContext())
        {
            var trade = Trade.Open("AAA", 100m, 10m, BaseTime);
            ctx.Trades.Add(trade);
            await ctx.SaveChangesAsync();
            tradeId = trade.Id;
        }

        await using var ctx2 = NewContext();
        // Neto objetivo (500) muy por debajo del coste (1000): implica pérdida, sin impuesto.
        var result = await NewService(ctx2).CalculateAsync(tradeId, targetNetBase: 500m, taxRatePct: 20m);

        Assert.Equal(0m, result.EstimatedTaxBase);
        Assert.True(result.EstimatedGainBase < 0);
        Assert.Equal(500m, result.EstimatedNetBase);
        Assert.Equal(50.1m, result.RequiredExitPrice);
    }

    [Fact]
    public async Task CalculateAsync_InstrumentoEnDivisaExtranjera_ConvierteElNetoYElPrecio()
    {
        Guid tradeId;
        await using (var ctx = NewContext())
        {
            var trade = Trade.Open("NVDA", 100m, 10m, BaseTime); // entrada 100 USD
            ctx.Trades.Add(trade);
            ctx.TrackedSymbols.Add(TrackedSymbol.Create("NVDA", "NVIDIA", BaseTime));
            tradeId = trade.Id;
            await ctx.SaveChangesAsync();
            var ts = await ctx.TrackedSymbols.FirstAsync(t => t.Symbol == "NVDA");
            ts.SetCurrency("USD");
            await ctx.SaveChangesAsync();
        }

        // 1 USD = 0.9 EUR. Coste base = 100*10*0.9 = 900 EUR. Neto objetivo 500 EUR (< coste): sin impuesto.
        var fx = new StubFxRateProvider(new Dictionary<(string, string), decimal> { [("USD", "EUR")] = 0.9m });
        await using var ctx2 = NewContext();
        var result = await NewService(ctx2, sellCommission: 0m, fx: fx).CalculateAsync(tradeId, targetNetBase: 500m, taxRatePct: 19m);

        Assert.Equal("USD", result.Currency);
        Assert.Equal(0.9m, result.FxRate);
        Assert.Equal(900m, result.CostBasisBase);
        Assert.Equal(0m, result.EstimatedTaxBase);
        // Proceeds en EUR = 500 (sin comisión); en USD = 500/0.9 = 555.5556; precio = /10 = 55.5556.
        Assert.Equal(55.5556m, result.RequiredExitPrice);
    }

    [Fact]
    public async Task CalculateAsync_PosicionNoExiste_Lanza()
    {
        await using var ctx = NewContext();
        await Assert.ThrowsAsync<ArgumentException>(() => NewService(ctx).CalculateAsync(Guid.NewGuid(), 100m, 19m));
    }

    [Fact]
    public async Task CalculateAsync_PosicionYaCerrada_Lanza()
    {
        Guid tradeId;
        await using (var ctx = NewContext())
        {
            var trade = Trade.Open("AAA", 100m, 10m, BaseTime);
            trade.Close(120m, BaseTime.AddDays(1));
            ctx.Trades.Add(trade);
            await ctx.SaveChangesAsync();
            tradeId = trade.Id;
        }

        await using var ctx2 = NewContext();
        await Assert.ThrowsAsync<ArgumentException>(() => NewService(ctx2).CalculateAsync(tradeId, 100m, 19m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task CalculateAsync_NetoObjetivoNoPositivo_Lanza(decimal targetNetBase)
    {
        Guid tradeId;
        await using (var ctx = NewContext())
        {
            var trade = Trade.Open("AAA", 100m, 10m, BaseTime);
            ctx.Trades.Add(trade);
            await ctx.SaveChangesAsync();
            tradeId = trade.Id;
        }

        await using var ctx2 = NewContext();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => NewService(ctx2).CalculateAsync(tradeId, targetNetBase, 19m));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100)]
    public async Task CalculateAsync_TipoImpositivoFueraDeRango_Lanza(decimal taxRatePct)
    {
        Guid tradeId;
        await using (var ctx = NewContext())
        {
            var trade = Trade.Open("AAA", 100m, 10m, BaseTime);
            ctx.Trades.Add(trade);
            await ctx.SaveChangesAsync();
            tradeId = trade.Id;
        }

        await using var ctx2 = NewContext();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => NewService(ctx2).CalculateAsync(tradeId, 100m, taxRatePct));
    }

    [Fact]
    public async Task CalculateAsync_IncluyeComisionDeCompraYaRegistrada()
    {
        Guid tradeId;
        await using (var ctx = NewContext())
        {
            var trade = Trade.Open("AAA", 100m, 10m, BaseTime);
            trade.AddCommission(1m); // comisión de compra ya aplicada al abrir (en divisa base)
            ctx.Trades.Add(trade);
            await ctx.SaveChangesAsync();
            tradeId = trade.Id;
        }

        await using var ctx2 = NewContext();
        var result = await NewService(ctx2).CalculateAsync(tradeId, targetNetBase: 500m, taxRatePct: 19m);

        Assert.Equal(1001m, result.CostBasisBase); // 100*10 + 1 de comisión de compra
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
