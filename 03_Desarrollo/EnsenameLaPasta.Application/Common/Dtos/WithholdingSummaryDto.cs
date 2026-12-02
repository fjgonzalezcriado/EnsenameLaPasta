namespace EnsenameLaPasta.Application.Common.Dtos;

/// <summary>
/// Una línea del desglose de retenciones (HV-060): un dividendo o un pago de intereses con
/// retención conocida, en su divisa original (sin convertir a divisa base).
/// </summary>
public sealed record WithholdingItemDto(
    string Source,   // "Dividendo" | "Interés"
    string Label,    // símbolo del dividendo, o "Intereses" para la cuenta remunerada
    DateTime Date,
    decimal Gross,
    decimal Withheld,
    string Currency);

/// <summary>
/// Resumen de retenciones (IRPF) de un año natural (HV-060), pensado para rellenar las casillas de
/// rendimientos de capital mobiliario de la Declaración de la Renta. Es informativo: no es
/// asesoramiento fiscal y no sustituye el borrador de Hacienda. Los totales se convierten a
/// <see cref="BaseCurrency"/> con el tipo de cambio actual (misma convención que el desglose por
/// periodo de HV-049: no hay tipo histórico disponible); las líneas de <see cref="Items"/> se
/// muestran en su divisa original.
/// </summary>
/// <param name="DividendsMissingCount">Dividendos del año sin retención conocida (la fuente solo daba el neto); no están incluidos en los totales.</param>
/// <param name="InterestMissingCount">Igual que <see cref="DividendsMissingCount"/> pero para intereses.</param>
public sealed record WithholdingYearSummaryDto(
    int Year,
    string BaseCurrency,
    decimal DividendsGross,
    decimal DividendsWithheld,
    int DividendsMissingCount,
    decimal InterestGross,
    decimal InterestWithheld,
    int InterestMissingCount,
    decimal TotalGross,
    decimal TotalWithheld,
    IReadOnlyList<WithholdingItemDto> Items,
    IReadOnlyList<int> AvailableYears);
