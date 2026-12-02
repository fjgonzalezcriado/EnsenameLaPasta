using EnsenameLaPasta.Application.Common.Dtos;
using EnsenameLaPasta.Application.Common.Interfaces;
using EnsenameLaPasta.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EnsenameLaPasta.Application.Services;

public sealed class DividendService(ITradingDbContext db, TimeProvider time) : IDividendService
{
    private readonly ITradingDbContext _db = db;
    private readonly TimeProvider _time = time;

    public async Task<IReadOnlyList<DividendDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var items = await _db.Dividends
            .OrderByDescending(d => d.ReceivedAt)
            .ToListAsync(cancellationToken);

        return [.. items.Select(d => new DividendDto(d.Id, d.Symbol, d.Amount, d.Currency, d.ReceivedAt, d.Note, d.WithholdingTax, d.GrossAmount))];
    }

    public async Task<Guid> AddAsync(string symbol, decimal amount, DateTime? receivedAtUtc = null, string? currency = "EUR", string? note = null, decimal? withholdingTax = null, CancellationToken cancellationToken = default)
    {
        var dividend = Dividend.Create(symbol, amount, receivedAtUtc ?? _time.GetUtcNow().UtcDateTime, currency, note, withholdingTax);
        _db.Dividends.Add(dividend);
        await _db.SaveChangesAsync(cancellationToken);
        return dividend.Id;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var dividend = await _db.Dividends.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (dividend is null)
            return false;

        _db.Dividends.Remove(dividend);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
