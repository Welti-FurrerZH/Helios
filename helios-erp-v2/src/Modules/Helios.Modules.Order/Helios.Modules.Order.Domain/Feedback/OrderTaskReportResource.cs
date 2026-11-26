using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>Herkunft einer Ist-Zeile (<see cref="OrderTaskReportResource.Origin"/>).</summary>
public static class FeedbackOrigins
{
    /// <summary>Aus dem Altsystem übernommen.</summary>
    public const int Import = 0;

    /// <summary>In der Maske «Auftragsdetail rückmelden», Reiter «Arbeitszeiten», erfasst.</summary>
    public const int Screen = 1;

    /// <summary>Von einer Schnittstelle (Tablet) gemeldet (Entwurf Rückmeldung 6.4).</summary>
    public const int Interface = 2;

    /// <summary>Einer der drei Werte.</summary>
    public static bool IsValid(int origin) => origin is >= Import and <= Interface;
}

/// <summary>
/// Ist-Zeile je Ressource: Stunden, Kilometer und Pause eines Mitarbeiters oder Fahrzeugs in einer
/// Etappe (Tabelle <c>orders.order_task_report_resources</c>; Altsystem
/// <c>tblPostOrderTaskResource</c>; Entwurf Rückmeldung 3.4). Teil des Aggregats
/// <see cref="OrderTaskReport"/>; angelegt, geändert und entfernt wird sie nur über
/// <see cref="OrderTaskReport.ApplyResources"/> (Ausnahme: Datenübernahme).
/// </summary>
/// <remarks>
/// Zuschläge und Spesen (<c>decExpenses</c>, <c>decAmount</c>) werden nicht geführt (Reg. C-061;
/// Entwurf W-Rm-04). Die Pause schreibt nur die Schnittstelle; die Maske lässt sie stehen (RF-34).
/// </remarks>
public sealed class OrderTaskReportResource : AuditableEntity<OrderTaskReportResourceId>
{
    private OrderTaskReportResource(OrderTaskReportResourceId id)
        : base(id)
    {
    }

    private OrderTaskReportResource()
    {
    }

    /// <summary>Die Rückmeldung der Etappe (<c>intPostOrderTaskID</c>).</summary>
    public OrderTaskReportId ReportId { get; private set; }

    /// <summary>Die Etappe; doppelt zur Rückmeldung, für Abfragen der Abnehmer.</summary>
    public OrderTaskId TaskId { get; private set; }

    /// <summary>
    /// Die Zuteilung, aus der die Zeile vorgeschlagen wurde oder die für sie nachgeführt wurde
    /// (<c>intTaskResourceID</c>; 0 wird leer).
    /// </summary>
    public OrderTaskAssignmentId? AssignmentId { get; private set; }

    /// <summary>Art der Ressource: <see cref="OrderResourceKinds"/>.</summary>
    public int ResourceKind { get; private set; }

    /// <summary>Die Ressource → Modul Mitarbeiter.</summary>
    public Guid ResourceId { get; private set; }

    /// <summary>Funktion (<c>intFunctionID</c>); ohne sie kann die Rechnung keinen Artikel ableiten (Entwurf 6.6).</summary>
    public Guid? FunctionId { get; private set; }

    public DateOnly DateFrom { get; private set; }

    /// <summary>Nie vor <see cref="DateFrom"/>.</summary>
    public DateOnly DateTo { get; private set; }

    public TimeOnly? TimeFrom { get; private set; }
    public TimeOnly? TimeTo { get; private set; }

    /// <summary>Stunden (<c>decHoursWorked</c>); netto, die Pause steht daneben (RF-34, Annahme).</summary>
    public decimal HoursWorked { get; private set; }

    /// <summary>Kilometer (<c>decKm</c>); nur bei Fahrzeugen und Agenturfahrzeugen.</summary>
    public decimal Kilometres { get; private set; }

    /// <summary>Pause in Stunden (<c>decBreak</c>); schreibt nur die Schnittstelle.</summary>
    public decimal BreakHours { get; private set; }

    /// <summary>Rechnung, die die Zeile verrechnet hat (<c>intInvoiceID</c>; 0 und der Platzhalter 999999 werden leer).</summary>
    public Guid? InvoiceId { get; private set; }

    /// <summary>An den Lohn übertragen (<c>IsTransferred</c>); ohne Oberfläche aufbewahrt (Entwurf 6.5).</summary>
    public bool IsPayrollTransferred { get; private set; }

    /// <summary>Zeitpunkt der Übertragung an den Lohn (<c>dtmAbacusTransferDate</c>), Ortszeit des Altsystems.</summary>
    public DateTime? PayrollTransferredAt { get; private set; }

    /// <summary>Herkunft: <see cref="FeedbackOrigins"/>.</summary>
    public int Origin { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblPostOrderTaskResource.intPostTaskResourceID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>RF-45: verrechnet oder an den Lohn übertragen; weder änderbar noch löschbar.</summary>
    public bool IsLocked => InvoiceId is not null || IsPayrollTransferred;

    /// <summary>RF-33: Die Zeile hat Stunden oder Kilometer.</summary>
    public bool CountsAsReported => TaskReportRules.CountsAsReported(HoursWorked, Kilometres);

    /// <summary>
    /// Trägt die Zuteilung ein, die für diese Zeile nachgeführt wurde (RF-38). Berichtigt F-Rm-02:
    /// betroffen ist nur diese eine Zeile, nicht jede Ist-Zeile derselben Ressource.
    /// </summary>
    public void LinkAssignment(OrderTaskAssignmentId assignmentId)
    {
        if (assignmentId.IsEmpty)
        {
            throw new ArgumentException("Die Zuteilung darf nicht leer sein.", nameof(assignmentId));
        }

        AssignmentId = assignmentId;
    }

    /// <summary>Setzt oder löst den Bezug zur Rechnung (leer = nicht verrechnet); Sache der Rechnung.</summary>
    public void SetInvoice(Guid? invoiceId) => InvoiceId = OrderValues.OptionalId(invoiceId);

    /// <summary>
    /// Datenübernahme: alle Felder samt Pause, Rechnungsbezug, Kennzeichen des Lohns und altem
    /// Schlüssel (Entwurf 7). Die Zeile wird über ihren Fremdschlüssel <see cref="ReportId"/>
    /// gespeichert. Die Regeln der Maske (RF-33; Kilometer nur bei Fahrzeugen) gelten für Altdaten
    /// nicht; «Datum bis» vor «Datum von» wird zu «Datum von».
    /// </summary>
    /// <param name="id">Id der Zeile.</param>
    /// <param name="reportId">Die Rückmeldung der Etappe.</param>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="data">Zuteilung, Ressource, Funktion, Zeitraum, Stunden und Kilometer; <c>Id</c> wird nicht gelesen.</param>
    /// <param name="breakHours">Pause in Stunden.</param>
    /// <param name="invoiceId">Rechnung; leer, solange die Rechnungen nicht übernommen sind.</param>
    /// <param name="isPayrollTransferred">An den Lohn übertragen.</param>
    /// <param name="payrollTransferredAt">Zeitpunkt der Übertragung (01.01.1900 gibt der Aufrufer leer).</param>
    /// <param name="legacyId">Schlüssel im Altsystem.</param>
    /// <param name="origin">Herkunft; Vorgabe Übernahme.</param>
    public static OrderTaskReportResource CreateImported(
        OrderTaskReportResourceId id,
        OrderTaskReportId reportId,
        OrderTaskId taskId,
        TaskReportResourceData data,
        decimal breakHours,
        Guid? invoiceId,
        bool isPayrollTransferred,
        DateTime? payrollTransferredAt,
        int? legacyId,
        int origin = FeedbackOrigins.Import)
    {
        ArgumentNullException.ThrowIfNull(data);
        var clean = TaskReportRules.Normalize(data, isImport: true);
        var row = Create(id, reportId, taskId, clean, origin);
        row.BreakHours = TaskReportRules.Amount(breakHours, TaskReportRules.BreakInvalidRule, "Die Pause");
        row.InvoiceId = OrderValues.OptionalId(invoiceId);
        row.IsPayrollTransferred = isPayrollTransferred;
        row.PayrollTransferredAt = payrollTransferredAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Unspecified) : null;
        row.LegacyId = legacyId;
        return row;
    }

    /// <summary>Die Angaben der Zeile als Wert, wie sie <see cref="OrderTaskReport.ApplyResources"/> annimmt.</summary>
    public TaskReportResourceData ToData() => new()
    {
        Id = Id,
        AssignmentId = AssignmentId,
        ResourceKind = ResourceKind,
        ResourceId = ResourceId,
        FunctionId = FunctionId,
        DateFrom = DateFrom,
        DateTo = DateTo,
        TimeFrom = TimeFrom,
        TimeTo = TimeTo,
        HoursWorked = HoursWorked,
        Kilometres = Kilometres,
    };

    /// <summary>Legt eine Zeile aus bereits geprüften Angaben an (<see cref="TaskReportRules.Normalize"/>).</summary>
    internal static OrderTaskReportResource Create(
        OrderTaskReportResourceId id,
        OrderTaskReportId reportId,
        OrderTaskId taskId,
        TaskReportResourceData clean,
        int origin)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Ist-Zeile darf nicht leer sein.", nameof(id));
        }

        if (reportId.IsEmpty)
        {
            throw new ArgumentException("Die Ist-Zeile braucht eine Rückmeldung.", nameof(reportId));
        }

        if (taskId.IsEmpty)
        {
            throw new ArgumentException("Die Ist-Zeile braucht eine Etappe.", nameof(taskId));
        }

        if (!FeedbackOrigins.IsValid(origin))
        {
            throw new BusinessRuleViolationException(TaskReportRules.OriginInvalidRule, "Die Herkunft der Ist-Zeile ist ungültig.");
        }

        var row = new OrderTaskReportResource(id)
        {
            ReportId = reportId,
            TaskId = taskId,
            Origin = origin,
            AssignmentId = clean.AssignmentId,
        };
        row.Apply(clean);
        return row;
    }

    /// <summary>
    /// Ändert Funktion, Zeitraum, Stunden und Kilometer aus bereits geprüften Angaben (RF-39), die
    /// Pause nur, wenn die Angaben eine nennen (Schnittstelle zum Tablet). Rechnungsbezug, Kennzeichen
    /// des Lohns und Herkunft bleiben (berichtigt F-Rm-05). Die Zuteilung bleibt, wenn die Angaben
    /// keine nennen.
    /// </summary>
    internal void Change(TaskReportResourceData clean)
    {
        if (clean.AssignmentId is not null)
        {
            AssignmentId = clean.AssignmentId;
        }

        Apply(clean);
    }

    /// <summary>
    /// Stimmen die änderbaren Angaben mit den (bereits geprüften) Angaben überein? Die Pause zählt nur,
    /// wenn die Angaben eine nennen.
    /// </summary>
    internal bool Matches(TaskReportResourceData clean) =>
        ResourceKind == clean.ResourceKind
        && ResourceId == clean.ResourceId
        && FunctionId == clean.FunctionId
        && DateFrom == clean.DateFrom
        && DateTo == (clean.DateTo ?? clean.DateFrom)
        && TimeFrom == clean.TimeFrom
        && TimeTo == clean.TimeTo
        && HoursWorked == clean.HoursWorked
        && Kilometres == clean.Kilometres
        && (clean.BreakHours is not { } breakHours || BreakHours == breakHours);

    private void Apply(TaskReportResourceData clean)
    {
        ResourceKind = clean.ResourceKind;
        ResourceId = clean.ResourceId;
        FunctionId = clean.FunctionId;
        DateFrom = clean.DateFrom;
        DateTo = clean.DateTo ?? clean.DateFrom;
        TimeFrom = clean.TimeFrom;
        TimeTo = clean.TimeTo;
        HoursWorked = clean.HoursWorked;
        Kilometres = clean.Kilometres;

        // Die Pause schreibt nur die Schnittstelle; ohne Angabe bleibt die gespeicherte (RF-34).
        if (clean.BreakHours is { } breakHours)
        {
            BreakHours = TaskReportRules.Amount(breakHours, TaskReportRules.BreakInvalidRule, "Die Pause");
        }
    }
}
