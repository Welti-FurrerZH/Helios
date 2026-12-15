using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Richtung und Zeilen des Buchungsdienstes einer Handbuchung (WR-93, WR-45, WR-96). Rein, ohne Datenzugriff; die
/// Buchungsart liefert <see cref="WmsDeskBookingPlan.KindFor"/> (WK, Entwurf «WMS-Kern» 4.11).
/// </summary>
public static class WmsDeskLinePlan
{
    /// <summary>Richtung der Etappe: Auslagern = <see cref="WmsDirection.Issue"/>, Einlagern = <see cref="WmsDirection.Receipt"/>, Umlagern ohne.</summary>
    public static WmsDirection? DirectionOf(BookingMode mode) => mode switch
    {
        BookingMode.Store => WmsDirection.Receipt,
        BookingMode.Remove => WmsDirection.Issue,
        BookingMode.Move => null,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unbekannter Unterreiter der Handbuchung."),
    };

    /// <summary>
    /// Zeilen für den Buchungsdienst: je Seriennummer eine Zeile mit Kundenartikel, Quelle bzw. Ziel und Beschreibung der
    /// Maskenzeile (Zeilennummer der Maske), je Mengenartikel-Zeile eine Zeile mit der Menge (WR-45, WR-96). Quelle nur
    /// beim Auslagern und Umlagern, Ziel nur beim Einlagern und Umlagern.
    /// </summary>
    public static IReadOnlyList<WmsBookingLineInput> EngineLines(BookingMode mode, IEnumerable<WmsDeskLineInput> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var withSource = mode is BookingMode.Remove or BookingMode.Move;
        var withTarget = mode is BookingMode.Store or BookingMode.Move;
        var result = new List<WmsBookingLineInput>();
        foreach (var line in lines)
        {
            var source = withSource ? line.SourceLocationId : null;
            var target = withTarget ? line.TargetLocationId : null;
            var description = (line.Description ?? string.Empty).Trim();
            var serials = (line.SerialNumbers ?? [])
                .Select(raw => SerialNumberText.Normalize(raw).Number)
                .OfType<string>()
                .ToList();
            if (serials.Count == 0)
            {
                result.Add(new WmsBookingLineInput(line.LineNumber, null, line.ItemId, null, line.Quantity, null, source, null, target, null, description));
                continue;
            }

            result.AddRange(serials.Select(serial =>
                new WmsBookingLineInput(line.LineNumber, serial, line.ItemId, null, 1m, null, source, null, target, null, description)));
        }

        return result;
    }
}
