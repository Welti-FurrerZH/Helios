using FluentResults;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Feedback.Tasks;

/// <summary>
/// Was beim Rückmelden einer Etappe gespeichert wird: alle Ist-Zeilen der Etappe als Satz.
/// </summary>
public sealed record TaskReportWrite
{
    /// <summary>Die Etappe.</summary>
    public required Guid TaskId { get; init; }

    /// <summary>Alle Ist-Zeilen der Etappe; eine gespeicherte Zeile, die fehlt, wird gelöscht (RF-39).</summary>
    public required IReadOnlyList<TaskReportResourceData> Rows { get; init; }

    /// <summary>
    /// «Beschreibung» der Rückmeldung; <c>null</c> lässt die gespeicherte stehen bzw. übernimmt bei
    /// einer neuen Rückmeldung die Bezeichnung der Etappe (RF-40).
    /// </summary>
    public string? Description { get; init; }

    /// <summary>Herkunft neuer Zeilen: <see cref="FeedbackOrigins"/> (Maske 1, Schnittstelle 2).</summary>
    public int Origin { get; init; } = FeedbackOrigins.Screen;

    /// <summary>
    /// Die Versionsmarke der Rückmeldung wird geprüft (Maske). Eine Schnittstelle ohne gelesenen
    /// Stand schaltet die Prüfung ab.
    /// </summary>
    public bool CheckVersion { get; init; } = true;

    /// <summary>Versionsmarke der gelesenen Rückmeldung; leer, solange die Etappe keine hat.</summary>
    public uint? ExpectedVersion { get; init; }

    /// <summary>
    /// Etappe, Auftrag und Dienstleistungspositionen der Etappe steigen auf 30 (RF-37). Die Maske
    /// tut es immer; ob eine Schnittstelle es tut, legt deren Entwurf fest (Entwurf 6.4: heute nicht).
    /// </summary>
    public bool RaiseStatus { get; init; } = true;
}

/// <summary>
/// Speichert die Ist-Zeilen einer Etappe (Entwurf Rückmeldung 5.7): eine Stelle für die Maske
/// (<see cref="SaveTaskReport"/>) und für die spätere Schnittstelle zum Tablet (Entwurf 6.4,
/// Andockstelle). Kennt den angemeldeten Benutzer nicht: Rechte prüft der Aufrufer; gespeichert wird
/// in der Befehlsklammer des Aufrufers. Scheitert der Aufruf, muss auch der Befehl des Aufrufers
/// scheitern, damit die Klammer nichts speichert.
/// </summary>
public interface ITaskReportWriter
{
    /// <summary>
    /// Gleicht die Ist-Zeilen ab, führt fehlende Zuteilungen nach und hebt die Status.
    /// </summary>
    /// <returns>
    /// Die Id der Rückmeldung; die leere Id, wenn es nichts zu speichern gab (keine Zeile mit
    /// Stunden oder Kilometern und noch keine Rückmeldung).
    /// </returns>
    Task<Result<Guid>> SaveAsync(TaskReportWrite request, CancellationToken cancellationToken);
}

/// <summary>
/// Umsetzung von <see cref="ITaskReportWriter"/>. Ablauf (Entwurf 5.7): Etappe und Rückmeldung
/// prüfen, Zeilen abgleichen (<see cref="OrderTaskReport.ApplyResources"/>), fehlende Zuteilungen
/// anlegen (RF-38), Status heben (RF-37).
/// </summary>
/// <remarks>
/// Berichtigungen gegenüber <c>usp_ORDE_SavePostOrder</c>:
/// <list type="bullet">
/// <item>F-Rm-01 (<c>:851-858</c>): Das Original setzt alle Dienstleistungspositionen des ganzen
/// Auftrags ohne Vergleich auf 30, auch verrechnete. Hier steigen nur die Positionen dieser Etappe,
/// und nur, wenn sie unter 30 liegen.</item>
/// <item>F-Rm-02 (<c>:711-718</c>, <c>:786-793</c>): Nach dem Anlegen einer Zuteilung erhält im
/// Original jede Ist-Zeile der Ressource, in allen Aufträgen, deren Schlüssel. Hier nur die Zeilen
/// dieser Etappe, für die die Zuteilung angelegt wurde.</item>
/// <item>F-Rm-03 (<c>:680-709</c>, <c>:755-784</c>): Das Anlegen der Zuteilung scheitert im Original
/// an der Spaltenzahl. Hier entsteht sie über <see cref="OrderTaskAssignment.Create"/>.</item>
/// <item>F-Rm-04 (<c>:426-430</c>, <c>:473-482</c>): Zeilen zählen mit Stunden oder Kilometern; ohne
/// Zeile werden die gespeicherten entfernt, der Status bleibt.</item>
/// <item>F-Rm-05 (<c>:567-575</c>, <c>:597-666</c>): Abgleich je Zeile; Pause, Rechnungsbezug und
/// Übertragung an den Lohn bleiben; eine verrechnete Rückmeldung wird nicht neu mit 30 geschrieben.</item>
/// <item>F-Rm-06 (<c>:486</c>, <c>:1477-1483</c>): ein Befehl, eine Klammer; jeder Fehler lässt alles
/// unverändert.</item>
/// <item>A-Rm-06 (<c>:722-736</c>, <c>:795-809</c>): Eine bestehende Zuteilung bleibt, wie die
/// Disposition sie gesetzt hat; das Original überschreibt Datum, Kunden-Zeit und Funktion.</item>
/// </list>
/// </remarks>
public sealed class TaskReportWriter(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAssignmentRepository assignments,
    IOrderTaskReportRepository reports,
    IOrderResourceDirectory resources)
    : ITaskReportWriter
{
    /// <inheritdoc />
    public async Task<Result<Guid>> SaveAsync(TaskReportWrite request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Rows);

        var task = await tasks.GetByIdAsync(OrderTaskId.From(request.TaskId), cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted)
        {
            return Result.Fail<Guid>(FeedbackErrors.TaskNotFound(request.TaskId));
        }

        var order = await orders.GetByIdAsync(task.OrderId, cancellationToken).ConfigureAwait(false);
        if (order is null || order.IsDeleted)
        {
            return Result.Fail<Guid>(FeedbackErrors.OrderNotFound(task.OrderId.Value));
        }

        // RF-47: auch ohne Disposition (ab 15), aber nicht mehr, wenn die Etappe über 34 liegt.
        // RF-46: Sperren aus Dossier und Kunde gelten hier bewusst nicht.
        if (!FeedbackStatusWindow.IsReportable(task.Status))
        {
            return Result.Fail<Guid>(FeedbackErrors.TaskNotReportable());
        }

        var existing = await reports.FindByTaskAsync(task.Id, cancellationToken).ConfigureAwait(false);
        if (request.CheckVersion && existing?.Version != request.ExpectedVersion)
        {
            // Auch: Die Maske kennt noch keine Rückmeldung, inzwischen gibt es eine (Entwurf 8.3).
            return Result.Fail<Guid>(existing is not null && request.ExpectedVersion is null
                ? FeedbackErrors.AlreadyReported()
                : FeedbackErrors.Changed("Die Rückmeldung der Etappe"));
        }

        var taskAssignments = (await assignments.ListByTaskAsync(task.Id, cancellationToken).ConfigureAwait(false))
            .Where(assignment => !assignment.IsDeleted)
            .ToList();

        var known = await EnsureResourcesAsync(request.Rows, existing, taskAssignments, cancellationToken).ConfigureAwait(false);
        if (known.IsFailed)
        {
            return Result.Fail<Guid>(known.Errors);
        }

        try
        {
            var report = existing ?? OrderTaskReport.Create(OrderTaskReportId.New(), task, request.Description, isAutomatic: false);

            // RF-33, RF-31, RF-36, RF-39, RF-45: alles oder nichts; lehnt auch eine verrechnete Rückmeldung ab.
            report.ApplyResources(request.Rows, request.Origin);
            if (existing is not null && request.Description is not null)
            {
                report.SetDescription(request.Description);
            }

            if (existing is null && !report.HasReportedRows)
            {
                // Keine Zeile mit Stunden oder Kilometern und keine Rückmeldung: es gibt nichts zu
                // speichern, und kein Status ändert sich (Entwurf 3.9).
                return Result.Ok(Guid.Empty);
            }

            if (await EnsureAssignmentsAsync(task, report, taskAssignments, cancellationToken).ConfigureAwait(false))
            {
                // Zuteilungen gehören fachlich zur Etappe: ihre Versionsmarke wechselt (Entwurf Disposition 6.2, G-6).
                tasks.Touch(task);
            }

            if (report.HasReportedRows)
            {
                report.RaiseStatus(OrderStatusRules.Reported);
                if (request.RaiseStatus)
                {
                    await RaiseStatusAsync(order, task, cancellationToken).ConfigureAwait(false);
                }
            }

            if (existing is null)
            {
                await reports.AddAsync(report, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                reports.Update(report);
            }

            return Result.Ok(report.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(FeedbackErrors.From(exception));
        }
    }

    /// <summary>
    /// RF-31: Eine rückgemeldete Ressource muss es geben; eine nicht aktive ist nur erlaubt, wenn sie
    /// der Etappe zugeteilt ist. Nicht nachgefragt wird, was schon feststeht: Ressourcen mit Zuteilung
    /// in der Etappe und gespeicherte Zeilen, deren Ressource gleich bleibt. Ohne angeschlossenes Modul
    /// Mitarbeiter entfällt die Prüfung (wie beim Zuteilen im Auftrag).
    /// </summary>
    private async Task<Result> EnsureResourcesAsync(
        IReadOnlyList<TaskReportResourceData> rows,
        OrderTaskReport? existing,
        List<OrderTaskAssignment> taskAssignments,
        CancellationToken cancellationToken)
    {
        if (!resources.IsAvailable)
        {
            return Result.Ok();
        }

        var saved = existing?.Resources.ToDictionary(row => row.Id) ?? [];
        var asked = new HashSet<(int Kind, Guid ResourceId)>();
        foreach (var row in rows)
        {
            if (row is null
                || !TaskReportRules.CountsAsReported(row.HoursWorked, row.Kilometres)
                || !OrderResourceKinds.IsValid(row.ResourceKind)
                || row.ResourceId == Guid.Empty)
            {
                // Verworfene Zeilen brauchen keine Ressource; fehlende Angaben lehnt die Domäne ab.
                continue;
            }

            var unchanged = row.Id is { } rowId
                && saved.TryGetValue(rowId, out var current)
                && current.ResourceKind == row.ResourceKind
                && current.ResourceId == row.ResourceId;
            var assigned = taskAssignments.Exists(assignment =>
                assignment.ResourceKind == row.ResourceKind && assignment.ResourceId == row.ResourceId);
            if (unchanged || assigned || !asked.Add((row.ResourceKind, row.ResourceId)))
            {
                continue;
            }

            var found = await resources.FindAsync(row.ResourceKind, row.ResourceId, cancellationToken).ConfigureAwait(false);
            if (found.IsFailed)
            {
                return Result.Fail(found.Errors);
            }

            if (found.Value is not { IsActive: true })
            {
                return Result.Fail(FeedbackErrors.ResourceUnknown());
            }
        }

        return Result.Ok();
    }

    /// <summary>
    /// RF-38: Ist eine rückgemeldete Ressource der Etappe nicht zugeteilt, entsteht eine Zuteilung
    /// (disponiert, kein Wunsch), und die Ist-Zeilen dieser Ressource in dieser Etappe verweisen auf
    /// sie. Bestehende Zuteilungen werden nie geändert (A-Rm-06); ihre Zusatzfelder (SMS-Bemerkung,
    /// Mobil, Standort, «benachrichtigt») bleiben damit erhalten. Gesperrte Zeilen (RF-45) bleiben
    /// unberührt.
    /// </summary>
    /// <returns><c>true</c>, wenn eine Zuteilung angelegt wurde.</returns>
    private async Task<bool> EnsureAssignmentsAsync(
        OrderTask task,
        OrderTaskReport report,
        List<OrderTaskAssignment> taskAssignments,
        CancellationToken cancellationToken)
    {
        var created = false;
        var groups = report.Resources
            .Where(row => !row.IsDeleted && !row.IsLocked)
            .GroupBy(row => (row.ResourceKind, row.ResourceId));
        foreach (var group in groups)
        {
            var rows = group.OrderBy(row => row.DateFrom).ThenBy(row => row.Id.Value).ToList();
            var candidates = taskAssignments
                .Where(assignment => assignment.ResourceKind == group.Key.ResourceKind && assignment.ResourceId == group.Key.ResourceId)
                .ToList();
            if (candidates.Count == 0)
            {
                // Je Etappe und Ressource eine Zuteilung, auch bei Ist-Zeilen an mehreren Tagen.
                var assignment = OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, ToAssignment(rows));
                await assignments.AddAsync(assignment, cancellationToken).ConfigureAwait(false);
                taskAssignments.Add(assignment);
                candidates.Add(assignment);
                created = true;
            }

            foreach (var row in rows)
            {
                // Berichtigt F-Rm-02: nur die Zeilen dieser Rückmeldung, nie Ist-Zeilen anderer Etappen.
                if (row.AssignmentId is not { } linked || !candidates.Exists(assignment => assignment.Id == linked))
                {
                    row.LinkAssignment(candidates[0].Id);
                }
            }
        }

        return created;
    }

    /// <summary>
    /// Die nachgeführte Zuteilung (RF-38; Original <c>usp_ORDE_SavePostOrder.sql:680-709</c>): Art,
    /// Ressource und Funktion der Ist-Zeile, Zeitraum über alle Ist-Zeilen der Ressource, die Zeit der
    /// ersten Zeile als Depot- und als Kunden-Zeit, disponiert, kein Wunsch. Die Zeit gilt nur als
    /// Paar: fehlt «von» oder «bis», bleibt die Zuteilung ohne Zeit (ganzer Tag).
    /// </summary>
    private static OrderTaskAssignmentData ToAssignment(List<OrderTaskReportResource> rows)
    {
        var first = rows[0];
        var hasWindow = first.TimeFrom is not null && first.TimeTo is not null;
        return new OrderTaskAssignmentData
        {
            ResourceKind = first.ResourceKind,
            ResourceId = first.ResourceId,
            FunctionId = first.FunctionId,
            DateFrom = rows.Min(row => row.DateFrom),
            DateTo = rows.Max(row => row.DateTo),
            DepotTimeFrom = hasWindow ? first.TimeFrom : null,
            DepotTimeTo = hasWindow ? first.TimeTo : null,
            CustomerTimeFrom = hasWindow ? first.TimeFrom : null,
            CustomerTimeTo = hasWindow ? first.TimeTo : null,
            IsWish = false,
            ScheduleState = OrderTaskAssignment.ScheduledState,
        };
    }

    /// <summary>
    /// RF-37: Etappe und Auftrag auf mindestens 30; die Dienstleistungspositionen dieser Etappe auf
    /// mindestens 30. Der Status steigt nur: verrechnete (35 bis 45) und als fakturiert markierte (99)
    /// Positionen bleiben, ebenso die Positionen anderer Etappen (berichtigt F-Rm-01).
    /// </summary>
    private async Task RaiseStatusAsync(OrderEntry order, OrderTask task, CancellationToken cancellationToken)
    {
        if (task.Status < OrderStatusRules.Reported)
        {
            task.RaiseStatus(OrderStatusRules.Reported);
            tasks.Update(task);
        }

        if (order.Status < OrderStatusRules.Reported)
        {
            order.RaiseStatus(OrderStatusRules.Reported);
            orders.Update(order);
        }

        var taskPositions = await positions.ListByTaskAsync(task.Id, cancellationToken).ConfigureAwait(false);
        foreach (var position in taskPositions)
        {
            if (!position.IsDeleted
                && position.GroupTypeNumber == ApplySchedulingHandler.ServiceGroupType
                && position.Status < OrderStatusRules.Reported)
            {
                position.RaiseStatus(OrderStatusRules.Reported);
                positions.Update(position);
            }
        }
    }
}
