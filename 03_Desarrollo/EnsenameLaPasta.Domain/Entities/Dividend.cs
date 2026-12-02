namespace EnsenameLaPasta.Domain.Entities;

/// <summary>
/// Dividendo cobrado por un instrumento (HV-050). Es ingreso de rentabilidad (suma al PnL y al
/// efectivo), no una aportación de capital. Lleva su divisa (se convierte a base al agregar).
/// </summary>
public sealed class Dividend
{
    public Guid Id { get; private set; }
    public string Symbol { get; private set; } = string.Empty;

    /// <summary>Importe neto cobrado (ya descontada la retención, si la hubo). Es lo que suma al PnL/efectivo.</summary>
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "EUR";
    public DateTime ReceivedAt { get; private set; }
    public string Note { get; private set; } = string.Empty;

    /// <summary>
    /// Retención (IRPF) practicada sobre este dividendo, en la misma divisa (HV-060). <c>null</c>
    /// si se desconoce (p.ej. dividendos antiguos cuya fuente solo daba el neto): en ese caso no se
    /// puede derivar el bruto y el resumen de retenciones lo señala como dato incompleto en vez de
    /// adivinarlo (el % de retención de dividendos no es uniforme, a diferencia del de intereses).
    /// </summary>
    public decimal? WithholdingTax { get; private set; }

    /// <summary>Importe bruto (antes de retención). <c>null</c> si <see cref="WithholdingTax"/> es desconocido.</summary>
    public decimal? GrossAmount => WithholdingTax.HasValue ? Amount + WithholdingTax.Value : null;

    private Dividend() { }

    public static Dividend Create(string symbol, decimal amount, DateTime receivedAtUtc, string? currency = "EUR", string? note = null, decimal? withholdingTax = null)
    {
        if (string.IsNullOrWhiteSpace(symbol))
            throw new ArgumentException("Symbol es obligatorio.", nameof(symbol));
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "El importe del dividendo debe ser > 0.");
        if (withholdingTax is < 0)
            throw new ArgumentOutOfRangeException(nameof(withholdingTax), "La retención no puede ser negativa.");

        var ccy = (currency ?? string.Empty).Trim().ToUpperInvariant();

        return new Dividend
        {
            Id = Guid.NewGuid(),
            Symbol = symbol.Trim().ToUpperInvariant(),
            Amount = amount,
            Currency = ccy.Length == 0 ? "EUR" : ccy,
            ReceivedAt = receivedAtUtc,
            Note = (note ?? string.Empty).Trim(),
            WithholdingTax = withholdingTax
        };
    }
}
