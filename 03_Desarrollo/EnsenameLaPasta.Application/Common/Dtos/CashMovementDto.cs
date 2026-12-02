namespace EnsenameLaPasta.Application.Common.Dtos;

/// <summary>Movimiento de caja (ingreso si Amount &gt; 0, retirada si &lt; 0).</summary>
/// <param name="WithholdingTax">Retención IRPF (HV-060), p.ej. en intereses; <c>null</c> si no aplica/se desconoce.</param>
/// <param name="GrossAmount">Importe bruto; <c>null</c> si <paramref name="WithholdingTax"/> es desconocido.</param>
public sealed record CashMovementDto(Guid Id, decimal Amount, string Note, string Currency, DateTime CreatedAt, decimal? WithholdingTax, decimal? GrossAmount);
