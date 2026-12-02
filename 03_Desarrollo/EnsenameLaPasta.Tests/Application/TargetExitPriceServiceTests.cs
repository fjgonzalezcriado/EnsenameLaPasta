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
    public async Task CalculateAsync_DespejaPrecioParaElBeneficioNetoPedido()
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
        // CosteBase=1000, comisión venta=1. Beneficio neto pedido 2000 al 20% -> ganancia bruta 2500
        // (2000/0.8), impuesto 500, proceeds=3501, exit=350.1.
        var result = await NewService(ctx2).CalculateAsync(tradeId, targetNetProfitBase: 2000m, taxRatePct: 20m);

        Assert.Equal(350.1m, result.RequiredExitPrice);
        Assert.Equal(2500m, result.EstimatedGainBase);
        Assert.Equal(500m, result.EstimatedTaxBase);
        Assert.Equal(2000m, result.EstimatedNetProfitBase);
    }

    [Fact]
    public async Task CalculateAsync_BeneficioNetoPequenoSigueImplicandoVenderPorEncimaDelCoste()
    {
        // Reproduce el caso reportado: pedir un beneficio pequeño frente al valor de la posición no
        // debe dar nunca un precio por debajo de la entrada (eso era el bug con "neto = efectivo total").
        Guid tradeId;
        await using (var ctx = NewContext())
        {
            var trade = Trade.Open("NVDA", 157.24m, 41.5455m, BaseTime);
            ctx.Trades.Add(trade);
            await ctx.SaveChangesAsync();
            tradeId = trade.Id;
        }

        await using var ctx2 = NewContext();
        var result = await NewService(ctx2, sellCommission: 0m).CalculateAsync(tradeId, targetNetProfitBase: 150m, taxRatePct: 19m);

        Assert.True(result.RequiredExitPrice > result.EntryPrice);
        Assert.True(result.EstimatedGainBase > 0);
        Assert.Equal(150m, result.EstimatedNetProfitBase);
    }

    [Fact]
    public async Task CalculateAsync_InstrumentoEnDivisaExtranjera_ConvierteElBeneficioYElPrecio()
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

        // 1 USD = 0.5 EUR. Coste base = 100*10*0.5 = 500 EUR. Beneficio neto pedido 81 al 19% ->
        // ganancia bruta 100 (81/0.81), impuesto 19, proceeds=600 EUR -> 1200 USD -> precio 120.
        var fx = new StubFxRateProvider(new Dictionary<(string, string), decimal> { [("USD", "EUR")] = 0.5m });
        await using var ctx2 = NewContext();
        var result = await NewService(ctx2, sellCommission: 0m, fx: fx).CalculateAsync(tradeId, targetNetProfitBase: 81m, taxRatePct: 19m);

        Assert.Equal("USD", result.Currency);
        Assert.Equal(0.5m, result.FxRate);
        Assert.Equal(500m, result.CostBasisBase);
        Assert.Equal(100m, result.EstimatedGainBase);
        Assert.Equal(19m, result.EstimatedTaxBase);
        Assert.Equal(81m, result.EstimatedNetProfitBase);
        Assert.Equal(120m, result.RequiredExitPrice);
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
    public async Task CalculateAsync_BeneficioObjetivoNoPositivo_Lanza(decimal targetNetProfitBase)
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
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => NewService(ctx2).CalculateAsync(tradeId, targetNetProfitBase, 19m));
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
        var result = await NewService(ctx2).CalculateAsync(tradeId, targetNetProfitBase: 500m, taxRatePct: 19m);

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
