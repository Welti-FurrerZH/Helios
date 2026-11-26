using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>
/// Statusfenster der Suche im Reiter «Arbeitszeiten» (RF-20) und bis zu welchem Status eine Etappe
/// rückgemeldet werden kann (RF-47). Rein: ohne Datenbank, Uhr und Benutzer.
/// </summary>
/// <remarks>Fundstelle: <c>usp_ORDE_GetPostOrderList.sql:76-92</c>, <c>usp_ORDE_InitPostOrder.sql:381</c>.</remarks>
public static class FeedbackStatusWindow
{
    /// <summary>Höchster Status, bei dem eine Etappe rückgemeldet werden kann (<c>IPO:381</c>).</summary>
    public const int MaxReportableTaskStatus = 34;

    /// <summary>Höchster Status, den die Suche «Rückgemeldet» noch zeigt; Etappen über 40 erscheinen nie.</summary>
    public const int MaxListedTaskStatus = OrderStatusRules.InvoiceClosed;

    /// <summary>
    /// RF-20: «nicht disponiert» → 15 bis 29 (auch nie disponierte), gleich ob «Rückgemeldet» gesetzt
    /// ist; sonst «Rückgemeldet» → 30 bis 40; sonst 25 bis 29 (disponiert, noch nicht rückgemeldet).
    /// </summary>
    /// <param name="reported">Kästchen «Rückgemeldet».</param>
    /// <param name="notScheduled">Kästchen «nicht disponiert».</param>
    /// <returns>Kleinster und grösster Status der Etappe, beide eingeschlossen.</returns>
    public static (int From, int To) For(bool reported, bool notScheduled)
    {
        if (notScheduled)
        {
            return (OrderStatusRules.Captured, OrderStatusRules.Reported - 1);
        }

        return reported
            ? (OrderStatusRules.Reported, MaxListedTaskStatus)
            : (OrderStatusRules.Dispatched, OrderStatusRules.Reported - 1);
    }

    /// <summary>RF-47: Rückmelden ist bei jedem Etappenstatus von 15 bis 34 möglich, also auch ohne Disposition.</summary>
    public static bool IsReportable(int taskStatus) => taskStatus is >= OrderStatusRules.Captured and <= MaxReportableTaskStatus;
}

/// <summary>Stundenvorschlag aus zwei Uhrzeiten (RF-32). Rein.</summary>
public static class FeedbackHours
{
    /// <summary>
    /// Stunden zwischen «Zeit von» und «Zeit bis», kaufmännisch auf zwei Stellen; liegt «bis» vor
    /// «von», gilt der Folgetag (+ 24 Stunden, Mitternacht). Gleiche Zeiten ergeben 0. Kein Raster und
    /// kein Abzug: Das 15-Minuten-Raster des Originals gilt nur für dessen tote Dialoge.
    /// </summary>
    public static decimal Between(TimeOnly from, TimeOnly to)
    {
        var ticks = to.Ticks - from.Ticks;
        if (ticks < 0)
        {
            ticks += TimeSpan.TicksPerDay;
        }

        return Math.Round((decimal)ticks / TimeSpan.TicksPerHour, 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>
/// Regeln der Ist-Zeilen (RF-31, RF-33, RF-36, RF-45). Rein: ohne Datenbank, Uhr und Benutzer. Die
/// Entitäten <see cref="OrderTaskReport"/> und <see cref="OrderTaskReportResource"/> wenden sie an.
/// </summary>
public static class TaskReportRules
{
    public const string ReportLockedRule = "order.feedback.report_locked";
    public const string RowLockedRule = "order.feedback.resource_locked";
    public const string RowNotFoundRule = "order.feedback.resource_row_not_found";
    public const string RowTwiceRule = "order.feedback.resource_row_twice";
    public const string DuplicateResourceRule = "order.feedback.resource_duplicate";
    public const string ResourceKindInvalidRule = "order.feedback.resource_kind_invalid";
    public const string ResourceRequiredRule = "order.feedback.resource_required";
    public const string DateFromRequiredRule = "order.feedback.date_from_required";
    public const string HoursInvalidRule = "order.feedback.hours_invalid";
    public const string KilometresInvalidRule = "order.feedback.kilometres_invalid";
    public const string KilometresNotAllowedRule = "order.feedback.kilometres_not_allowed";
    public const string BreakInvalidRule = "order.feedback.break_invalid";
    public const string OriginInvalidRule = "order.feedback.origin_invalid";
    public const string StatusInvalidRule = "order.feedback.status_invalid";
    public const string DescriptionTooLongRule = "order.feedback.description_too_long";

    /// <summary>Grösster Wert von Stunden, Kilometern und Pause (<c>decimal(10,2)</c>).</summary>
    public const decimal MaxAmount = OrderValues.QuantityMax;

    /// <summary>
    /// RF-33: Eine Zeile wird gespeichert, wenn Stunden &gt; 0 <b>oder</b> Kilometer &gt; 0. Berichtigt
    /// F-Rm-04: Das Original verlangt Stunden ≠ 0 und verliert so Fahrzeuge mit Kilometern ohne Stunden.
    /// </summary>
    public static bool CountsAsReported(decimal hoursWorked, decimal kilometres) => hoursWorked > 0m || kilometres > 0m;

    /// <summary>RF-31: Kilometer gibt es nur bei Fahrzeugen und Agenturfahrzeugen.</summary>
    public static bool AllowsKilometres(int resourceKind) =>
        resourceKind is OrderResourceKinds.Vehicle or OrderResourceKinds.AgencyVehicle;

    /// <summary>RF-45: Eine Ist-Zeile mit Rechnung oder mit Übertragung an den Lohn ist gesperrt.</summary>
    public static bool IsRowLocked(Guid? invoiceId, bool isPayrollTransferred) =>
        (invoiceId is { } id && id != Guid.Empty) || isPayrollTransferred;

    /// <summary>RF-45: Eine Rückmeldung mit Status ab 35 ist verrechnet und als Ganzes gesperrt.</summary>
    public static bool IsReportLocked(int reportStatus) => reportStatus >= OrderStatusRules.InvoiceCaptured;

    /// <summary>
    /// RF-36: der Schlüssel, unter dem eine Ressource je Etappe nur einmal vorkommen darf: Art, Id und
    /// «Datum von». Berichtigt F-Rm-07: Das Original vergleicht nur die Nummer der Ressource, sodass
    /// sich ein Mitarbeiter und ein Fahrzeug mit gleicher Nummer verdrängen.
    /// </summary>
    public static (int ResourceKind, Guid ResourceId, DateOnly DateFrom) Key(int resourceKind, Guid resourceId, DateOnly dateFrom) =>
        (resourceKind, resourceId, dateFrom);

    /// <summary>
    /// RF-36: die erste Zeile, deren Ressource (Art und Id) am selben «Datum von» schon vorkam; ohne
    /// Doppel <c>null</c>.
    /// </summary>
    public static TaskReportResourceData? FindDuplicate(IEnumerable<TaskReportResourceData> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var seen = new HashSet<(int, Guid, DateOnly)>();
        foreach (var row in rows)
        {
            if (!seen.Add(Key(row.ResourceKind, row.ResourceId, row.DateFrom)))
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>
    /// RF-31: Stunden, Kilometer oder Pause, kaufmännisch auf zwei Stellen, von 0 bis
    /// <see cref="MaxAmount"/>.
    /// </summary>
    public static decimal Amount(decimal value, string rule, string fieldName)
    {
        var rounded = Math.Round(value, OrderValues.QuantityScale, MidpointRounding.AwayFromZero);
        return rounded is >= 0m and <= MaxAmount
            ? rounded
            : throw new BusinessRuleViolationException(rule, $"{fieldName}: Der Wert muss zwischen 0 und {MaxAmount} liegen.");
    }

    /// <summary>
    /// RF-31: prüft eine Ist-Zeile und bringt sie in die gespeicherte Form: Art der Ressource gültig,
    /// Ressource und «Datum von» gesetzt, «Datum bis» leer oder vor «Datum von» → «Datum von», Stunden
    /// und Kilometer gerundet und in den Grenzen, Kilometer nur bei Fahrzeugen, leere Ids → kein
    /// Verweis. Das Original prüft nichts (A-Rm-05).
    /// </summary>
    /// <param name="row">Die Zeile, wie die Maske oder die Schnittstelle sie liefert.</param>
    /// <param name="isImport">
    /// Datenübernahme: Stunden und Kilometer dürfen negativ sein, und Kilometer sind bei jeder Art
    /// erlaubt (Altdaten bleiben, wie sie sind).
    /// </param>
    /// <exception cref="BusinessRuleViolationException">Eine Regel <c>order.feedback.…</c> ist verletzt.</exception>
    public static TaskReportResourceData Normalize(TaskReportResourceData row, bool isImport = false)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (!OrderResourceKinds.IsValid(row.ResourceKind))
        {
            throw new BusinessRuleViolationException(ResourceKindInvalidRule, "Die Art der Ressource ist ungültig.");
        }

        if (row.ResourceId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ResourceRequiredRule, "Die Zeile braucht einen Mitarbeiter bzw. ein Fahrzeug.");
        }

        if (row.DateFrom == default)
        {
            throw new BusinessRuleViolationException(DateFromRequiredRule, "Das Datum von fehlt.");
        }

        var hours = isImport
            ? OrderValues.Quantity(row.HoursWorked, HoursInvalidRule, "Die Stunden")
            : Amount(row.HoursWorked, HoursInvalidRule, "Die Stunden");
        var kilometres = isImport
            ? OrderValues.Quantity(row.Kilometres, KilometresInvalidRule, "Die Kilometer")
            : Amount(row.Kilometres, KilometresInvalidRule, "Die Kilometer");
        if (!isImport && kilometres != 0m && !AllowsKilometres(row.ResourceKind))
        {
            throw new BusinessRuleViolationException(KilometresNotAllowedRule, "Kilometer gibt es nur bei Fahrzeugen.");
        }

        return row with
        {
            AssignmentId = row.AssignmentId is { IsEmpty: false } ? row.AssignmentId : null,
            FunctionId = OrderValues.OptionalId(row.FunctionId),
            DateTo = row.DateTo is { } dateTo && dateTo >= row.DateFrom ? dateTo : row.DateFrom,
            HoursWorked = hours,
            Kilometres = kilometres,
        };
    }
}
