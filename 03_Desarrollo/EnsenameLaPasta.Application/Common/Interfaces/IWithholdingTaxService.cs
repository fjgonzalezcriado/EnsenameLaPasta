using EnsenameLaPasta.Application.Common.Dtos;

namespace EnsenameLaPasta.Application.Common.Interfaces;

/// <summary>
/// Resumen anual de retenciones IRPF sobre dividendos e intereses (HV-060), para rellenar las
/// casillas de rendimientos de capital mobiliario de la Declaración de la Renta. Informativo: no
/// es asesoramiento fiscal.
/// </summary>
public interface IWithholdingTaxService
{
    Task<WithholdingYearSummaryDto> GetSummaryAsync(int year, CancellationToken cancellationToken = default);
}
