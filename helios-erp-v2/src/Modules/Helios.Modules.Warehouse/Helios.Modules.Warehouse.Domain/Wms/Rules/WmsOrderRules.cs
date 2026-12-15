using System.Globalization;
using Helios.Modules.Warehouse.Domain.Rules;

namespace Helios.Modules.Warehouse.Domain.Wms.Rules;

/// <summary>Offene Menge einer Kundenartikel-Zeile (WR-53, WR-62).</summary>
/// <param name="LineId">Die Zeile.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="DeliveredQuantity">Gelieferte Menge.</param>
public sealed record LineOpen(Guid LineId, decimal Quantity, decimal DeliveredQuantity)
{
    /// <summary>Menge − gelieferte Menge, nie unter 0.</summary>
    public decimal Open => Math.Max(0m, Quantity - DeliveredQuantity);
}

/// <summary>Anteil einer Zeile an einer verteilten Menge.</summary>
public sealed record LineShare(Guid LineId, decimal Quantity);

/// <summary>Ergebnis der Verteilung: Anteile oder Ablehnung mit Regelname (dann ohne Anteile).</summary>
public sealed record LineAllocationResult(IReadOnlyList<LineShare> Shares, string? Rule)
{
    /// <summary>Verteilt.</summary>
    public bool IsAllocated => Rule is null;
}

/// <summary>Verteilung einer gebuchten Menge auf die Zeilen der Richtung (WR-53).</summary>
public static class LineAllocation
{
    /// <summary>
    /// Verteilt <paramref name="quantity"/> in der Reihenfolge der Zeilen, jede bis zu ihrer offenen Menge; der Rest
    /// geht auf die letzte Zeile nur mit <paramref name="allowOverbooking"/>, sonst <see cref="WmsRuleNames.LineOverbooked"/>.
    /// Ohne Zeile: <see cref="WmsRuleNames.LineNotOnTask"/>.
    /// </summary>
    public static LineAllocationResult Distribute(decimal quantity, IReadOnlyList<LineOpen> lines, bool allowOverbooking)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        if (lines.Count == 0)
        {
            return new LineAllocationResult([], WmsRuleNames.LineNotOnTask);
        }

        var shares = new Dictionary<Guid, decimal>();
        var rest = quantity;
        foreach (var line in lines)
        {
            var part = Math.Min(rest, line.Open);
            if (part > 0m)
            {
                shares[line.LineId] = shares.GetValueOrDefault(line.LineId) + part;
                rest -= part;
            }

            if (rest == 0m)
            {
                break;
            }
        }

        if (rest > 0m)
        {
            if (!allowOverbooking)
            {
                return new LineAllocationResult([], WmsRuleNames.LineOverbooked);
            }

            var last = lines[^1].LineId;
            shares[last] = shares.GetValueOrDefault(last) + rest;
        }

        var ordered = lines.Select(line => line.LineId).Distinct()
            .Where(shares.ContainsKey)
            .Select(id => new LineShare(id, shares[id]))
            .ToList();
        return new LineAllocationResult(ordered, null);
    }
}

/// <summary>Reservierte Menge eines Kundenartikels (WR-62).</summary>
public static class ReservedQuantity
{
    /// <summary>
    /// Σ (Menge − gelieferte Menge, ≥ 0) der Zeilen. Der Aufrufer gibt nur Zeilen der Richtung 1 im Stand &lt; 25;
    /// verfügbar = Bestand − reserviert.
    /// </summary>
    public static decimal Of(IReadOnlyList<LineOpen> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.Sum(line => line.Open);
    }
}

/// <summary>Datumsfenster der Geräteliste (WR-52); <c>null</c> = ohne Grenze.</summary>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag.</param>
public sealed record DeviceListWindow(DateOnly? From, DateOnly? To)
{
    /// <summary>
    /// Von heute bis zum nächsten Arbeitstag (Fr → Mo, Sa → Mo, sonst +1 Tag; Feiertage nicht beachtet, wie Original);
    /// Auftragsgruppen in <paramref name="unbounded"/> (Vorgabe «IET») ohne Datumsgrenze.
    /// </summary>
    public static DeviceListWindow For(DateOnly today, string orderGroup, IReadOnlySet<string> unbounded)
    {
        ArgumentNullException.ThrowIfNull(unbounded);
        var group = (orderGroup ?? string.Empty).Trim();
        if (group.Length > 0 && unbounded.Any(entry => string.Equals((entry ?? string.Empty).Trim(), group, StringComparison.OrdinalIgnoreCase)))
        {
            return new DeviceListWindow(null, null);
        }

        var next = today.DayOfWeek switch
        {
            DayOfWeek.Friday => today.AddDays(3),
            DayOfWeek.Saturday => today.AddDays(2),
            _ => today.AddDays(1),
        };
        return new DeviceListWindow(today, next);
    }

    /// <summary>Das Datum liegt im Fenster.</summary>
    public bool Contains(DateOnly date) => (From is null || date >= From) && (To is null || date <= To);
}

/// <summary>Natürlicher Schlüssel des Monatsdossiers (WR-55): Monat **und** Jahr des Ausführungsdatums (F-WK-17).</summary>
public readonly record struct MonthDossierKey(int Year, int Month)
{
    /// <summary>Der Schlüssel zum Ausführungsdatum.</summary>
    public static MonthDossierKey Of(DateOnly executionDate) => new(executionDate.Year, executionDate.Month);

    /// <summary>Erster Tag des Monats (Bestelldatum eines neuen Monatsdossiers).</summary>
    public DateOnly FirstDay => new(Year, Month, 1);

    /// <summary>Das Datum liegt in diesem Monat dieses Jahres.</summary>
    public bool Contains(DateOnly date) => date.Year == Year && date.Month == Month;
}

/// <summary>Name1 des Monatsdossiers (WR-55, A-WK-08): «Lager Monatsdossier November 2026».</summary>
public static class MonthDossierName
{
    /// <summary>Vorgabe der Einstellung <c>MonthDossierName</c>: <c>{0}</c> Monat, <c>{1}</c> Jahr.</summary>
    public const string DefaultTemplate = "Lager Monatsdossier {0} {1}";

    private static readonly IReadOnlyDictionary<string, string[]> MonthNames = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["de"] = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"],
        ["fr"] = ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"],
        ["it"] = ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"],
        ["en"] = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"],
    };

    /// <summary>Formatiert den Namen mit dem Monatsnamen der Sprache (unbekannt: Deutsch).</summary>
    /// <param name="year">Jahr.</param>
    /// <param name="month">Monat 1 bis 12.</param>
    /// <param name="language">Sprache des Monatsnamens.</param>
    /// <param name="template">Vorlage (<c>{0}</c> Monat, <c>{1}</c> Jahr); leer = <see cref="DefaultTemplate"/>.</param>
    public static string Format(int year, int month, string language, string? template = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        var key = (language ?? string.Empty).Trim().ToLowerInvariant();
        var names = MonthNames.TryGetValue(key, out var found) ? found : MonthNames[WmsValues.DefaultLanguage];
        var monthName = names[month - 1];
        var pattern = string.IsNullOrWhiteSpace(template) ? DefaultTemplate : template;
        return string.Format(CultureInfo.InvariantCulture, pattern, monthName, year.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>Buchungsart der Handbuchung der Kundenartikel (WR-93; Maske «Lager», Paket WH).</summary>
public static class WmsDeskBookingPlan
{
    /// <summary>
    /// <c>Store</c> → <c>Store</c> bzw. mit Etappe <c>ReceiveForOrder</c>; <c>Remove</c> → <c>Dispose</c> bzw.
    /// <c>IssueForOrder</c>; <c>Move</c> → <c>Relocate</c>; <c>Move</c> mit Etappe → <c>null</c> (nicht zulässig).
    /// </summary>
    public static WmsBookingKind? KindFor(BookingMode mode, bool hasTask) => (mode, hasTask) switch
    {
        (BookingMode.Store, false) => WmsBookingKind.Store,
        (BookingMode.Store, true) => WmsBookingKind.ReceiveForOrder,
        (BookingMode.Remove, false) => WmsBookingKind.Dispose,
        (BookingMode.Remove, true) => WmsBookingKind.IssueForOrder,
        (BookingMode.Move, false) => WmsBookingKind.Relocate,
        _ => null,
    };
}
