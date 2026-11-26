using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Domain.OfferPositions;

/// <summary>
/// Vorgaben einer neuen Position (Entwurf Offerte 4.1). Reine Funktionen.
/// </summary>
public static class OfferPositionDefaults
{
    /// <summary>Menge einer neuen Position (Original: <c>QM:1234</c>).</summary>
    public const decimal Quantity = 1m;

    /// <summary>Periode einer neuen Miet- oder Lagermietposition (Original: <c>CTX:140</c>).</summary>
    public const decimal RentPeriod = 1m;

    private const decimal MinutesPerHour = 60m;

    /// <summary>
    /// Stunden einer neuen Dienstleistung aus den Zeiten der Etappe: «Zeit bis − Zeit von» in
    /// Stunden, auf zwei Stellen gerundet; 0, wenn eine Zeit fehlt oder «bis» nicht nach «von»
    /// liegt. Gezählt werden ganze Minuten wie im Original (<c>QM:1239-1253</c>:
    /// <c>Hours × 60 + Minutes</c>, Sekunden fallen weg).
    /// </summary>
    /// <param name="timeFrom">Zeit von der Etappe.</param>
    /// <param name="timeTo">Zeit bis der Etappe.</param>
    /// <returns>Die Stunden, z. B. 3.5 für 08:00 bis 11:30.</returns>
    public static decimal ServiceHours(TimeOnly? timeFrom, TimeOnly? timeTo)
    {
        if (timeFrom is not { } from || timeTo is not { } to || to <= from)
        {
            return 0m;
        }

        var span = to - from;
        var minutes = (span.Hours * 60) + span.Minutes;
        return MoneyRounding.Round2(minutes / MinutesPerHour);
    }

    /// <summary>
    /// Stunden bzw. Periode einer neuen Position: Dienstleistung aus den Zeiten der Etappe,
    /// Miete und Lagermiete 1, alle übrigen Arten 0 (ohne Wirkung).
    /// </summary>
    /// <param name="kind">Art der neuen Position.</param>
    /// <param name="stageTimeFrom">Zeit von der Etappe.</param>
    /// <param name="stageTimeTo">Zeit bis der Etappe.</param>
    public static decimal Period(PriceLineKind kind, TimeOnly? stageTimeFrom, TimeOnly? stageTimeTo) => kind switch
    {
        PriceLineKind.Service => ServiceHours(stageTimeFrom, stageTimeTo),
        PriceLineKind.Rent or PriceLineKind.WarehouseRent => RentPeriod,
        _ => 0m,
    };
}
