using System.Globalization;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;

namespace Helios.Modules.Invoice.Application.Series;

/// <summary>
/// Vorausfakturierung der Miete (Reg. C-093, Entscheid 08.12.2026): Das Periodenende eines Laufs der
/// Serienfakturierung bzw. einer Einzelrechnung mit Mietperioden darf bis <see cref="MaxMonthsAhead"/>
/// Kalendermonate nach heute liegen. Ein späteres Periodenende gilt nur mit ausdrücklicher Bestätigung
/// (Feld «ConfirmAdvanceBilling»), und die gilt je Aufruf: Der Server merkt sie sich nicht. Ohne sie
/// scheitert der Aufruf mit <see cref="InvoiceErrors.AdvanceBeyondLimitCode"/>, damit die Oberfläche
/// nachfragen und mit der Bestätigung wiederholen kann. Dasselbe gilt für das «bis» einer angekreuzten
/// Mietperiode, das in der Serie über «Datum (Bis)» änderbar ist. Im Original ist das Periodenende frei
/// wählbar (2025/26 meist bis 3 Monate, einzelne Jahre voraus, ein Entwurf bis 2042).
/// </summary>
public static class AdvanceBilling
{
    /// <summary>Grenze der Vorausfakturierung in Kalendermonaten (Reg. C-093); die einzige Stelle dieser Zahl.</summary>
    public const int MaxMonthsAhead = 12;

    /// <summary>
    /// Plausibilitätsgrenze für Periodenende und «Datum (Von)»/«Datum (Bis)» der Eingaben, auch mit Bestätigung
    /// (Nachprüfung VF, offen 4): Ein Datum wie der 31.12.9999 liesse das Rechnen der Mietperioden scheitern
    /// (HTTP 500), ein weites Datum rechnete je Position Zehntausende Perioden. Die Altdaten reichen bis 2042.
    /// Geprüft wird in den Validatoren der Anfragen; übernommene Entwürfe bleiben unberührt.
    /// </summary>
    public static readonly DateOnly MaxPlausibleDate = new(2099, 12, 31);

    /// <summary>Meldung der Validatoren zu <see cref="MaxPlausibleDate"/> beim Periodenende.</summary>
    public static readonly string PeriodEndImplausibleMessage = $"Das Periodenende darf nicht nach dem {Date(MaxPlausibleDate)} liegen.";

    /// <summary>Meldung der Validatoren zu <see cref="MaxPlausibleDate"/> beim «Datum (Von)» einer Position.</summary>
    public static readonly string DateFromImplausibleMessage = $"Das «Datum (Von)» einer Position darf nicht nach dem {Date(MaxPlausibleDate)} liegen.";

    /// <summary>Meldung der Validatoren zu <see cref="MaxPlausibleDate"/> beim «Datum (Bis)» einer Position.</summary>
    public static readonly string DateToImplausibleMessage = $"Das «Datum (Bis)» einer Position darf nicht nach dem {Date(MaxPlausibleDate)} liegen.";

    /// <summary>
    /// Spätestes Periodenende ohne Bestätigung: <paramref name="today"/> plus <see cref="MaxMonthsAhead"/>
    /// Kalendermonate, gleicher Tag (08.12.2026 → 08.12.2027). Am Monatsende gilt das Monatsende: Fehlt der
    /// Tag im Zielmonat, der letzte Tag (29.02.2028 → 28.02.2029); ist heute der letzte Tag des Monats, der
    /// letzte Tag des Zielmonats (28.02.2027 → 29.02.2028, 30.04. → 30.04., 31.01. → 31.01.). So wird ein
    /// Periodenende auf dem Monatsende, wo die Mietperioden enden, nie um einen Tag zu früh abgelehnt.
    /// </summary>
    public static DateOnly LatestPeriodEnd(DateOnly today)
    {
        var target = today.AddMonths(MaxMonthsAhead);
        return today.Day == DateTime.DaysInMonth(today.Year, today.Month)
            ? new DateOnly(target.Year, target.Month, DateTime.DaysInMonth(target.Year, target.Month))
            : target;
    }

    /// <summary>Das Periodenende liegt nach <see cref="LatestPeriodEnd"/>: verrechnet wird nur mit Bestätigung.</summary>
    public static bool IsBeyondLimit(DateOnly periodEnd, DateOnly today) => periodEnd > LatestPeriodEnd(today);

    /// <summary>Das Datum liegt höchstens auf <see cref="MaxPlausibleDate"/>; ohne Datum gibt es nichts zu prüfen.</summary>
    public static bool IsPlausible(DateOnly? value) => value is null || value.Value <= MaxPlausibleDate;

    /// <summary>
    /// Prüfung jedes Aufrufs, der Mietperioden bis <paramref name="periodEnd"/> berechnet: bis zur Grenze
    /// erlaubt, darüber nur mit <paramref name="confirmed"/>; sonst <see cref="InvoiceErrors.AdvanceBeyondLimit"/>.
    /// </summary>
    public static Result Check(DateOnly periodEnd, DateOnly today, bool confirmed) =>
        confirmed || !IsBeyondLimit(periodEnd, today)
            ? Result.Ok()
            : Result.Fail(InvoiceErrors.AdvanceBeyondLimit(periodEnd, LatestPeriodEnd(today), MaxMonthsAhead));

    /// <summary>Das späteste «bis» der Mietperioden (mit Mietkonto-Position) dieser Positionen; <c>null</c> ohne Mietperiode.</summary>
    public static DateOnly? LatestRentPeriodEnd(IEnumerable<InvoiceLineInput> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines
            .SelectMany(line => line.Periods ?? [])
            .Where(period => period.RentAccountLineId is { } rentLine && rentLine != Guid.Empty)
            .Select(period => (DateOnly?)period.DateTo)
            .Max();
    }

    /// <summary>
    /// Prüfung der angekreuzten Positionen einer Serienrechnung (Nachprüfung VF, offen 1): Das «Datum (Bis)» einer
    /// Mietzeile ist änderbar und wird zum «bis» ihrer Periode, das schon als Entwurf «fakturiert bis» bestimmt
    /// (R-31, VM-4). Liegt das späteste «bis» über der Grenze, gilt dieselbe Bestätigung wie für das Periodenende.
    /// </summary>
    /// <param name="orderNumber">Auftrag der Rechnung, für die Meldung.</param>
    /// <param name="selectedLines">Die angekreuzten Positionen, wie sie gespeichert würden.</param>
    public static Result CheckRentPeriods(int orderNumber, IEnumerable<InvoiceLineInput> selectedLines, DateOnly today, bool confirmed)
    {
        if (confirmed)
        {
            return Result.Ok();
        }

        return LatestRentPeriodEnd(selectedLines) is { } latest && IsBeyondLimit(latest, today)
            ? Result.Fail(InvoiceErrors.AdvanceRentPeriodBeyondLimit(orderNumber, latest, LatestPeriodEnd(today), MaxMonthsAhead))
            : Result.Ok();
    }

    /// <summary>
    /// Prüfung beim Speichern einer Einzelrechnung (Nachprüfung VF, offen 2; Einbau durch den Koordinator im
    /// Speicherdienst): Nur neue oder geänderte Mietperioden zählen, also Schlüssel, die die gespeicherte Rechnung
    /// noch nicht trägt. Unveränderte, auch übernommene Perioden mit weitem «bis» bleiben ohne Rückfrage.
    /// </summary>
    /// <param name="stored">Die Perioden der gespeicherten Rechnung; leer bei einer neuen.</param>
    /// <param name="requested">Die Perioden, wie sie gespeichert würden.</param>
    public static Result CheckNewRentPeriods(IEnumerable<RentPeriodKey> stored, IEnumerable<RentPeriodKey> requested, DateOnly today, bool confirmed)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(requested);
        if (confirmed)
        {
            return Result.Ok();
        }

        var known = stored.ToHashSet();
        var latest = requested.Where(period => !known.Contains(period)).Select(period => (DateOnly?)period.DateTo).Max();
        return latest is { } value && IsBeyondLimit(value, today)
            ? Result.Fail(InvoiceErrors.AdvanceRentPeriodBeyondLimit(null, value, LatestPeriodEnd(today), MaxMonthsAhead))
            : Result.Ok();
    }

    /// <summary>
    /// Mit Bestätigung über der Grenze verrechnet: das späteste Datum über der Grenze (Periodenende oder «bis» einer
    /// angekreuzten Mietperiode), sonst <c>null</c>. Dient dem Protokoll beim Speichern (Nachprüfung VF, offen 6).
    /// </summary>
    public static DateOnly? ConfirmedBeyondLimit(DateOnly periodEnd, IEnumerable<InvoiceLineInput> selectedLines, DateOnly today, bool confirmed)
    {
        if (!confirmed)
        {
            return null;
        }

        var latest = LatestRentPeriodEnd(selectedLines) is { } to && to > periodEnd ? to : periodEnd;
        return IsBeyondLimit(latest, today) ? latest : null;
    }

    /// <summary>
    /// Hinweis beim Laden eines gespeicherten Laufs mit späterem Periodenende: Der Lauf bleibt lesbar und
    /// ladbar, Rechnen und Speichern verlangen die Bestätigung erneut. <c>null</c> innerhalb der Grenze.
    /// Nur für einen offenen Lauf: Ein abgeschlossener lässt weder Rechnen noch Speichern zu.
    /// </summary>
    public static string? LoadedRunWarning(DateOnly periodEnd, DateOnly today) =>
        IsBeyondLimit(periodEnd, today)
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Das Periodenende {Date(periodEnd)} liegt mehr als {MaxMonthsAhead} Monate in der Zukunft: Rechnen, Drucken des Vorschlags und Speichern verlangen eine Bestätigung.")
            : null;

    /// <summary>Datum in Meldungen, <c>dd.MM.yyyy</c>.</summary>
    internal static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
