namespace EnsenameLaPasta.Application.Common.Dtos;

/// <summary>Dividendo cobrado por un instrumento (HV-050). Suma al PnL y al efectivo.</summary>
/// <param name="WithholdingTax">Retención IRPF (HV-060); <c>null</c> si se desconoce.</param>
/// <param name="GrossAmount">Importe bruto; <c>null</c> si <paramref name="WithholdingTax"/> es desconocido.</param>
public sealed record DividendDto(Guid Id, string Symbol, decimal Amount, string Currency, DateTime ReceivedAt, string Note, decimal? WithholdingTax, decimal? GrossAmount);
