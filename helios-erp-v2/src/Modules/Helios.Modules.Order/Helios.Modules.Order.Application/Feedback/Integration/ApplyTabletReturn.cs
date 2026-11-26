using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Feedback.Tasks;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Feedback.Integration;

/// <summary>
/// Eine Ist-Zeile aus der Rückdatei des Tablets (Entwurf XOR 6.2; XR-22 bis XR-24): Person mit
/// Stunden und Pause oder Fahrzeug mit Kilometern.
/// </summary>
/// <param name="AssignmentId">Die Zuteilung aus <c>ITEM_ID</c> (XR-17, XR-19); leer ohne (gültige) Zuteilung.</param>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="ResourceId">Die Ressource; mit Zuteilung gilt die Ressource der Zuteilung.</param>
/// <param name="FunctionId">Funktion; leer = die der Zuteilung bzw. der bestehenden Zeile.</param>
/// <param name="DateFrom">Datum; leer (<c>default</c>) = Datum der Zuteilung, sonst der Etappe.</param>
/// <param name="DateTo">Datum bis; leer = wie die Zuteilung bzw. «Datum von».</param>
/// <param name="TimeFrom">Beginn (<c>FREE1</c>); leer ohne Stempelung (XF-12).</param>
/// <param name="TimeTo">Ende (<c>FREE2</c>).</param>
/// <param name="Hours">Stunden (<c>QUANTITY_REAL</c> einer Person); bei Fahrzeugen ohne Wirkung (XF-16).</param>
/// <param name="Kilometres">Kilometer (<c>QUANTITY_REAL</c> eines Fahrzeugs); bei Personen ohne Wirkung (XF-16).</param>
/// <param name="BreakHours">Pause (<c>QUANTITY_GET</c>); leer = die gespeicherte bleibt.</param>
public sealed record TabletResourceRow(
    Guid? AssignmentId,
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    decimal? Hours,
    decimal? Kilometres,
    decimal? BreakHours);

/// <summary>Gelieferte Menge eines Artikels aus der Rückdatei (XR-28).</summary>
/// <param name="ItemId">Der Artikel (Modul Artikel).</param>
/// <param name="Quantity">Liefermenge; mehrere Zeilen desselben Artikels werden zusammengezählt.</param>
public sealed record TabletMaterialRow(Guid ItemId, decimal Quantity);

/// <summary>Die Verbuchung einer Rückdatei für eine Etappe.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Resources">Ist-Zeilen der Personen und Fahrzeuge.</param>
/// <param name="Materials">Liefermengen.</param>
/// <param name="RaiseStatus">
/// Etappe, Auftrag und Dienstleistungspositionen auf 30 heben (Einstellung <c>RaiseStatusOnReturn</c>;
/// Entscheid C-075: nein). Die Rückmeldung selbst trägt immer 30.
/// </param>
public sealed record TabletReturnInput(
    Guid TaskId,
    IReadOnlyList<TabletResourceRow> Resources,
    IReadOnlyList<TabletMaterialRow> Materials,
    bool RaiseStatus);

/// <summary>Ergebnis der Verbuchung.</summary>
/// <param name="ReportId">Die Rückmeldung der Etappe; leer, wenn es keine gibt (keine Zeile mit Stunden oder Kilometern).</param>
/// <param name="ChangedRows">Angelegte, geänderte und ersetzte Ist-Zeilen.</param>
/// <param name="ChangedPositions">Positionen mit neuer Liefermenge.</param>
/// <param name="AddedPositions">Neu angelegte Positionen (Artikel, die auf dem Tablet dazukamen).</param>
/// <param name="Warnings">Regelnamen <see cref="TabletReturnWarnings"/>, je Fall einmal; keine Inhalte.</param>
public sealed record TabletReturnResultDto(
    Guid? ReportId,
    int ChangedRows,
    int ChangedPositions,
    int AddedPositions,
    IReadOnlyList<string> Warnings);

/// <summary>Regelnamen der Warnungen einer Verbuchung (nichts geht still verloren, Entwurf XOR 4.3).</summary>
public static class TabletReturnWarnings
{
    public const string Prefix = "order.tablet.";

    /// <summary>XR-25: Für die Ressource besteht eine von Hand erfasste Zeile; sie bleibt, die Zeile der Datei entfällt.</summary>
    public const string ManualRowKept = Prefix + "manual_row_kept";

    /// <summary>XF-14: Die Zuteilung aus der Datei gehört nicht zur Etappe; verbucht wird über die Ressource.</summary>
    public const string AssignmentUnknown = Prefix + "assignment_unknown";

    /// <summary>XR-23, RF-31: Die Ressource gibt es nicht oder sie ist nicht aktiv und nicht zugeteilt; die Zeile entfällt.</summary>
    public const string ResourceUnknown = Prefix + "resource_unknown";

    /// <summary>RF-36: Dieselbe Ressource kam am selben Tag mehrmals; die Zeilen wurden zusammengezählt.</summary>
    public const string ResourceMerged = Prefix + "resource_merged";

    /// <summary>XR-28: Den Artikel gibt es nicht; die Liefermenge entfällt.</summary>
    public const string ItemUnknown = Prefix + "item_unknown";

    /// <summary>XR-28: Für den Artikel gab es keinen Preis; die neue Position steht mit Preis 0.</summary>
    public const string ItemWithoutPrice = Prefix + "item_without_price";
}

/// <summary>
/// Verbucht eine Rückdatei des Tablets in einer Klammer (Entwurf XOR 5.5 Schritt 6, 6.2): Ist-Zeilen
/// über <see cref="ITaskReportWriter"/> (Herkunft «Schnittstelle», ohne Prüfung der Versionsmarke),
/// Liefermengen und neue Positionen (XR-28), Übertragungsstatus 54 (XR-26). Wiederholbar: Derselbe
/// Inhalt ändert nichts. Recht <c>tablet.transfer.send</c> oder <c>tablet.transfer.run</c>.
/// </summary>
/// <remarks>
/// <para>Abgleich der Ist-Zeilen (XR-25): Eine Zeile der Datei trifft eine bestehende über die
/// Zuteilung, sonst über Ressource und Tag. Von Hand erfasste Zeilen (Herkunft Maske) bleiben unberührt
/// (Warnung); Zeilen der Schnittstelle, die die Datei nicht mehr nennt, entfallen (die jüngste Datei
/// gilt, XR-21); übernommene Zeilen bleiben, wenn die Datei sie nicht nennt.</para>
/// <para>Gesperrte Zeilen (verrechnet oder an den Lohn übertragen, A-093, RF-45) und verrechnete
/// Positionen werden nie geändert: Verlangt die Datei eine Änderung, scheitert die Verbuchung mit der
/// Regel <c>order.feedback.resource_locked</c> bzw. <c>order.tablet.position_invoiced</c> (Bauauftrag
/// Welle 8: als Fehler der Verbuchung gemeldet, nicht still überschrieben). Stimmt die Datei mit der
/// gesperrten Zeile überein, ist das kein Fehler.</para>
/// <para>Berichtigt: XF-14 (gelöschte Zuteilung → über die Ressource, sonst Warnung), XF-15 (nur
/// Zeilen der Schnittstelle werden ersetzt), XF-16 (Person nur Stunden und Pause, Fahrzeug nur
/// Kilometer).</para>
/// </remarks>
public sealed record ApplyTabletReturn(TabletReturnInput Input) : ICommand<TabletReturnResultDto>;

public sealed class ApplyTabletReturnValidator : AbstractValidator<ApplyTabletReturn>
{
    /// <summary>Höchstens so viele Zeilen je Art (eine Rückdatei hat selten mehr als 30).</summary>
    public const int MaxRows = 500;

    public ApplyTabletReturnValidator()
    {
        RuleFor(command => command.Input).NotNull().WithMessage("Die Verbuchung fehlt.");
        RuleFor(command => command.Input.TaskId).NotEmpty().WithMessage("Die Etappe fehlt.")
            .When(command => command.Input is not null);
        RuleFor(command => command.Input.Resources)
            .Must(rows => rows is { Count: <= MaxRows } && rows.All(row =>
                row is not null && OrderResourceKinds.IsValid(row.ResourceKind) && row.ResourceId != Guid.Empty
                && IsAmount(row.Hours) && IsAmount(row.Kilometres) && IsAmount(row.BreakHours)))
            .WithMessage("Eine Ist-Zeile der Rückdatei ist ungültig (Art, Ressource oder Menge).")
            .When(command => command.Input is not null);
        RuleFor(command => command.Input.Materials)
            .Must(rows => rows is { Count: <= MaxRows } && rows.All(row => row is not null && row.ItemId != Guid.Empty
                && Math.Abs(row.Quantity) <= OrderValues.QuantityMax))
            .WithMessage("Eine Materialzeile der Rückdatei ist ungültig (Artikel oder Menge).")
            .When(command => command.Input is not null);
    }

    private static bool IsAmount(decimal? value) => value is not { } amount || amount is >= 0m and <= TaskReportRules.MaxAmount;
}

public sealed class ApplyTabletReturnHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAssignmentRepository assignments,
    IOrderTaskReportRepository reports,
    ITaskReportWriter writer,
    IOrderResourceDirectory resources,
    IItemCatalog catalog,
    IOrderPriceSource prices,
    ICustomerDirectory customers,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<ApplyTabletReturn, TabletReturnResultDto>
{
    /// <summary>Regel: Die Datei verlangt eine andere Liefermenge an einer verrechneten Position.</summary>
    public const string PositionInvoicedRule = TabletReturnWarnings.Prefix + "position_invoiced";

    public async Task<Result<TabletReturnResultDto>> Handle(ApplyTabletReturn command, CancellationToken cancellationToken)
    {
        var access = TabletOrderAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var input = command.Input;
        var task = await tasks.GetByIdAsync(OrderTaskId.From(input.TaskId), cancellationToken);
        if (task is null || task.IsDeleted)
        {
            return Result.Fail<TabletReturnResultDto>(FeedbackErrors.TaskNotFound(input.TaskId));
        }

        var order = await orders.GetByIdAsync(task.OrderId, cancellationToken);
        if (order is null || order.IsDeleted)
        {
            return Result.Fail<TabletReturnResultDto>(FeedbackErrors.OrderNotFound(task.OrderId.Value));
        }

        var warnings = new List<string>();
        var taskAssignments = (await assignments.ListByTaskAsync(task.Id, cancellationToken))
            .Where(assignment => !assignment.IsDeleted)
            .ToList();
        var report = await reports.FindByTaskAsync(task.Id, cancellationToken);
        if (report is { IsDeleted: true })
        {
            report = null;
        }

        // 1. Ist-Zeilen planen und, wenn sich etwas ändert, über den Speicherdienst schreiben.
        var incoming = Prepare(input.Resources, task, taskAssignments, warnings);
        var plan = await PlanRowsAsync(incoming, report, taskAssignments, warnings, cancellationToken);
        if (plan.IsFailed)
        {
            return Result.Fail<TabletReturnResultDto>(plan.Errors);
        }

        Guid? reportId = report?.Id.Value;
        if (plan.Value.ChangedRows > 0)
        {
            var saved = await writer.SaveAsync(
                new TaskReportWrite
                {
                    TaskId = task.Id.Value,
                    Rows = plan.Value.Rows,
                    Origin = FeedbackOrigins.Interface,
                    CheckVersion = false,
                    RaiseStatus = input.RaiseStatus,
                },
                cancellationToken);
            if (saved.IsFailed)
            {
                return Result.Fail<TabletReturnResultDto>(saved.Errors);
            }

            reportId = saved.Value == Guid.Empty ? null : saved.Value;
        }

        // 2. Material (XR-28).
        var material = await ApplyMaterialAsync(input.Materials, order, task, warnings, cancellationToken);
        if (material.IsFailed)
        {
            return Result.Fail<TabletReturnResultDto>(material.Errors);
        }

        // 3. Übertragungsstatus 54 aus jedem Status (XR-26).
        try
        {
            if (task.TransferStatus != TabletTaskRules.TransferFinished)
            {
                task.SetTransferStatus(TabletTaskRules.TransferFinished);
                tasks.Update(task);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail<TabletReturnResultDto>(FeedbackErrors.From(exception));
        }

        return Result.Ok(new TabletReturnResultDto(
            reportId,
            plan.Value.ChangedRows,
            material.Value.Changed,
            material.Value.Added,
            warnings.Distinct().ToList()));
    }

    /// <summary>
    /// XR-22 bis XR-24, XF-14, XF-16: Zuteilung prüfen (sonst über die Ressource suchen), Ressource,
    /// Funktion und Datum aus der Zuteilung, Person nur Stunden und Pause, Fahrzeug nur Kilometer;
    /// dieselbe Ressource am selben Tag wird zusammengezählt (RF-36).
    /// </summary>
    internal static List<TabletResourceRow> Prepare(
        IReadOnlyList<TabletResourceRow> rows,
        OrderTask task,
        IReadOnlyList<OrderTaskAssignment> taskAssignments,
        List<string> warnings)
    {
        var prepared = new List<TabletResourceRow>();
        foreach (var raw in rows)
        {
            var assignment = raw.AssignmentId is { } assignmentId
                ? taskAssignments.FirstOrDefault(candidate => candidate.Id.Value == assignmentId)
                : null;
            if (raw.AssignmentId is not null && assignment is null)
            {
                warnings.Add(TabletReturnWarnings.AssignmentUnknown);
            }

            // XR-24: ohne (gültige) Zuteilung die Zuteilung derselben Ressource in der Etappe.
            assignment ??= taskAssignments
                .Where(candidate => candidate.ResourceKind == raw.ResourceKind && candidate.ResourceId == raw.ResourceId)
                .OrderBy(candidate => candidate.DateFrom)
                .ThenBy(candidate => candidate.Id.Value)
                .FirstOrDefault();

            var kind = assignment?.ResourceKind ?? raw.ResourceKind;
            var isPerson = OrderResourceKinds.IsPerson(kind);
            var dateFrom = raw.DateFrom != default ? raw.DateFrom : assignment?.DateFrom ?? task.DateFrom;
            prepared.Add(raw with
            {
                AssignmentId = assignment?.Id.Value,
                ResourceKind = kind,
                ResourceId = assignment?.ResourceId ?? raw.ResourceId,
                FunctionId = raw.FunctionId ?? assignment?.FunctionId,
                DateFrom = dateFrom,
                DateTo = raw.DateTo ?? (assignment is not null && assignment.DateFrom == dateFrom ? assignment.DateTo : null),
                Hours = isPerson ? raw.Hours : null,
                Kilometres = isPerson ? null : raw.Kilometres,
                BreakHours = isPerson ? raw.BreakHours : null,
            });
        }

        // RF-36: dieselbe Ressource am selben Tag nur einmal; die Mengen zählen zusammen.
        var merged = new List<TabletResourceRow>();
        foreach (var group in prepared.GroupBy(row => (row.ResourceKind, row.ResourceId, row.DateFrom)))
        {
            var list = group.ToList();
            if (list.Count == 1)
            {
                merged.Add(list[0]);
                continue;
            }

            warnings.Add(TabletReturnWarnings.ResourceMerged);
            merged.Add(list[0] with
            {
                AssignmentId = list.Select(row => row.AssignmentId).FirstOrDefault(id => id is not null),
                TimeFrom = list.Select(row => row.TimeFrom).Where(time => time is not null).Min(),
                TimeTo = list.Select(row => row.TimeTo).Where(time => time is not null).Max(),
                Hours = Sum(list.Select(row => row.Hours)),
                Kilometres = Sum(list.Select(row => row.Kilometres)),
                BreakHours = Sum(list.Select(row => row.BreakHours)),
            });
        }

        return merged;
    }

    /// <summary>
    /// XR-25: der ganze Satz Ist-Zeilen für den Speicherdienst. Bestehende Zeilen, die bleiben, kommen
    /// unverändert mit (der Speicherdienst löscht, was fehlt, RF-39).
    /// </summary>
    private async Task<Result<RowPlan>> PlanRowsAsync(
        List<TabletResourceRow> incoming,
        OrderTaskReport? report,
        IReadOnlyList<OrderTaskAssignment> taskAssignments,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var existing = report?.Resources.Where(row => !row.IsDeleted).ToList() ?? [];
        var matched = new HashSet<OrderTaskReportResourceId>();
        var rows = new List<TaskReportResourceData>();
        var changedRows = 0;

        foreach (var row in incoming)
        {
            var current = FindExisting(existing, matched, row);
            if (current is not null)
            {
                matched.Add(current.Id);
                var data = Merge(current, row);
                if (current.IsLocked || report is { IsLocked: true })
                {
                    // A-093, RF-45: gesperrt; eine verlangte Änderung ist ein Fehler der Verbuchung.
                    if (!SameValues(current, data))
                    {
                        return Result.Fail<RowPlan>(current.IsLocked ? FeedbackErrors.RowLocked() : FeedbackErrors.ReportLocked());
                    }

                    rows.Add(current.ToData());
                    continue;
                }

                if (current.Origin == FeedbackOrigins.Screen)
                {
                    // XR-25: von Hand erfasst; bleibt, wie sie ist.
                    warnings.Add(TabletReturnWarnings.ManualRowKept);
                    rows.Add(current.ToData());
                    continue;
                }

                if (!SameValues(current, data))
                {
                    changedRows++;
                }

                rows.Add(data);
                continue;
            }

            var known = await IsKnownAsync(row, taskAssignments, cancellationToken);
            if (known.IsFailed)
            {
                return Result.Fail<RowPlan>(known.Errors);
            }

            if (!known.Value)
            {
                warnings.Add(TabletReturnWarnings.ResourceUnknown);
                continue;
            }

            var added = ToNew(row);
            if (!TaskReportRules.CountsAsReported(added.HoursWorked, added.Kilometres))
            {
                continue;
            }

            if (report is { IsLocked: true })
            {
                return Result.Fail<RowPlan>(FeedbackErrors.ReportLocked());
            }

            changedRows++;
            rows.Add(added);
        }

        foreach (var row in existing.Where(row => !matched.Contains(row.Id)))
        {
            if (row.Origin == FeedbackOrigins.Interface && !row.IsLocked)
            {
                // XR-21: Die jüngste Datei gilt; eine Zeile der Schnittstelle, die sie nicht mehr nennt, entfällt.
                if (report is { IsLocked: true })
                {
                    return Result.Fail<RowPlan>(FeedbackErrors.ReportLocked());
                }

                changedRows++;
                continue;
            }

            rows.Add(row.ToData());
        }

        return Result.Ok(new RowPlan(rows, changedRows));
    }

    /// <summary>Die bestehende Zeile zu einer Zeile der Datei: über die Zuteilung, sonst über Ressource und Tag.</summary>
    private static OrderTaskReportResource? FindExisting(
        List<OrderTaskReportResource> existing,
        HashSet<OrderTaskReportResourceId> matched,
        TabletResourceRow row)
    {
        var candidates = existing.Where(current => !matched.Contains(current.Id)
            && current.ResourceKind == row.ResourceKind
            && current.ResourceId == row.ResourceId).ToList();
        return candidates.Find(current => row.AssignmentId is { } id && current.AssignmentId?.Value == id && current.DateFrom == row.DateFrom)
            ?? candidates.Find(current => current.DateFrom == row.DateFrom)
            ?? candidates.Find(current => row.AssignmentId is { } id && current.AssignmentId?.Value == id);
    }

    /// <summary>Die bestehende Zeile mit den Werten der Datei; was die Datei nicht nennt, bleibt (XF-16).</summary>
    private static TaskReportResourceData Merge(OrderTaskReportResource current, TabletResourceRow row) => current.ToData() with
    {
        AssignmentId = row.AssignmentId is { } id ? OrderTaskAssignmentId.From(id) : current.AssignmentId,
        FunctionId = row.FunctionId ?? current.FunctionId,
        DateFrom = row.DateFrom,
        DateTo = row.DateTo ?? (row.DateFrom == current.DateFrom ? current.DateTo : row.DateFrom),
        TimeFrom = row.TimeFrom,
        TimeTo = row.TimeTo,
        HoursWorked = row.Hours ?? current.HoursWorked,
        Kilometres = row.Kilometres ?? current.Kilometres,
        BreakHours = row.BreakHours,
    };

    private static TaskReportResourceData ToNew(TabletResourceRow row) => new()
    {
        AssignmentId = row.AssignmentId is { } id ? OrderTaskAssignmentId.From(id) : null,
        ResourceKind = row.ResourceKind,
        ResourceId = row.ResourceId,
        FunctionId = row.FunctionId,
        DateFrom = row.DateFrom,
        DateTo = row.DateTo,
        TimeFrom = row.TimeFrom,
        TimeTo = row.TimeTo,
        HoursWorked = row.Hours ?? 0m,
        Kilometres = row.Kilometres ?? 0m,
        BreakHours = row.BreakHours,
    };

    /// <summary>Stimmen die Werte überein (gerundet wie gespeichert)?</summary>
    private static bool SameValues(OrderTaskReportResource current, TaskReportResourceData data) =>
        current.FunctionId == data.FunctionId
        && current.DateFrom == data.DateFrom
        && current.DateTo == (data.DateTo is { } dateTo && dateTo >= data.DateFrom ? dateTo : data.DateFrom)
        && current.TimeFrom == data.TimeFrom
        && current.TimeTo == data.TimeTo
        && current.HoursWorked == Round(data.HoursWorked)
        && current.Kilometres == Round(data.Kilometres)
        && (data.BreakHours is not { } breakHours || current.BreakHours == Round(breakHours));

    /// <summary>
    /// RF-31 vorweg, damit eine unbekannte Ressource nicht die ganze Datei scheitern lässt: Zugeteilte
    /// Ressourcen gelten; sonst muss es die Ressource geben und sie muss aktiv sein. Ohne angeschlossenes
    /// Modul Mitarbeiter entfällt die Prüfung (wie im Speicherdienst).
    /// </summary>
    private async Task<Result<bool>> IsKnownAsync(TabletResourceRow row, IReadOnlyList<OrderTaskAssignment> taskAssignments, CancellationToken cancellationToken)
    {
        if (row.AssignmentId is not null
            || !resources.IsAvailable
            || taskAssignments.Any(assignment => assignment.ResourceKind == row.ResourceKind && assignment.ResourceId == row.ResourceId))
        {
            return Result.Ok(true);
        }

        var found = await resources.FindAsync(row.ResourceKind, row.ResourceId, cancellationToken);
        return found.IsFailed
            ? Result.Fail<bool>(found.Errors)
            : Result.Ok(found.Value is { IsActive: true });
    }

    /// <summary>
    /// XR-28: Mengen je Artikel zusammenzählen. Hat die Etappe eine Position mit dem Artikel, wird ihre
    /// Liefermenge gesetzt (nicht erhöht; weitere Positionen desselben Artikels 0, wie das Original sie
    /// zuerst auf 0 setzt); sonst entsteht eine Position mit Menge = max(Summe, 0), Liefermenge = Summe,
    /// Status 30, Preis nach der Preisfindung des Auftrags (R-25: Preisliste des Auftrags, sonst des
    /// Kunden, sonst Standard). Eine Summe 0 ohne Position legt nichts an.
    /// </summary>
    private async Task<Result<(int Changed, int Added)>> ApplyMaterialAsync(
        IReadOnlyList<TabletMaterialRow> materials,
        OrderEntry order,
        OrderTask task,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var sums = materials
            .GroupBy(row => row.ItemId)
            .Select(group => (ItemId: group.Key, Quantity: group.Sum(row => row.Quantity)))
            .ToList();
        if (sums.Count == 0)
        {
            return Result.Ok((0, 0));
        }

        var taskPositions = (await positions.ListByTaskAsync(task.Id, cancellationToken))
            .Where(position => !position.IsDeleted)
            .OrderBy(position => position.Sequence)
            .ToList();

        var changed = 0;
        var added = new List<OrderPosition>();
        try
        {
            int? sequence = null;
            Guid? priceListId = null;
            var priceListRead = false;
            foreach (var (itemId, quantity) in sums)
            {
                var matching = taskPositions.Where(position => position.ItemId == itemId).ToList();
                if (matching.Count > 0)
                {
                    for (var index = 0; index < matching.Count; index++)
                    {
                        var existing = matching[index];
                        var target = index == 0 ? quantity : 0m;
                        if (existing.DeliveredQuantity == target)
                        {
                            continue;
                        }

                        if (OrderRecalculation.IsInvoiced(existing))
                        {
                            return Result.Fail<(int, int)>(FeedbackErrors.Rule(
                                PositionInvoicedRule,
                                "Die Rückdatei verlangt eine andere Liefermenge an einer verrechneten Position."));
                        }

                        existing.SetDeliveredQuantity(target);
                        positions.Update(existing);
                        changed++;
                    }

                    continue;
                }

                if (quantity == 0m)
                {
                    continue;
                }

                if (!catalog.IsAvailable)
                {
                    return Result.Fail<(int, int)>(IntegrationErrors.Unavailable("item_catalog"));
                }

                var snapshot = await catalog.GetAsync(itemId, order.Language, cancellationToken);
                if (snapshot is null)
                {
                    warnings.Add(TabletReturnWarnings.ItemUnknown);
                    continue;
                }

                if (!priceListRead)
                {
                    priceListId = await PriceListOfAsync(order, cancellationToken);
                    priceListRead = true;
                }

                var quote = await prices.FindPriceAsync(new OrderPriceRequest(itemId, order.OrderDate, priceListId, order.DepartmentId), cancellationToken);
                if (quote.IsFailed)
                {
                    return Result.Fail<(int, int)>(quote.Errors);
                }

                if (!quote.Value.HasPrice)
                {
                    warnings.Add(TabletReturnWarnings.ItemWithoutPrice);
                }

                sequence ??= await positions.NextSequenceAsync(task.Id, cancellationToken);
                var item = snapshot.ToPositionItem();
                var unitPrice = quote.Value.HasPrice ? MoneyRounding.Round2(quote.Value.UnitPrice) : 0m;
                var position = OrderPosition.Create(
                    OrderPositionId.New(),
                    order.Id,
                    task.Id,
                    sequence.Value,
                    item,
                    new OrderPositionData
                    {
                        Quantity = Math.Max(quantity, 0m),
                        Factor = AddOrderPositionsHandler.DefaultFactor(PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent), task),
                        UnitPrice = unitPrice,
                        UnitPriceForeign = OrderPricingMapping.ForeignUnitPrice(unitPrice, OrderPricingTerms.Of(order)),
                    });
                sequence++;
                position.SetDeliveredQuantity(quantity);
                position.RaiseStatus(OrderStatusRules.Reported);
                await positions.AddAsync(position, cancellationToken);
                added.Add(position);
            }

            if (added.Count > 0)
            {
                await recalculator.RecalculateAsync(order, OrderRecalculationChanges.WithPositions(added), cancellationToken);
                await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail<(int, int)>(BusinessRuleError.FromException(exception));
        }

        return Result.Ok((changed, added.Count));
    }

    /// <summary>Preisliste des Belegs wie beim Hinzufügen einer Position: die des Auftrags, sonst die des Kunden.</summary>
    private async Task<Guid?> PriceListOfAsync(OrderEntry order, CancellationToken cancellationToken)
    {
        if (order.PriceListId is { } own)
        {
            return own;
        }

        if (order.CustomerId is not { } customerId || !customers.IsAvailable)
        {
            return null;
        }

        return (await customers.GetAsync(customerId, cancellationToken))?.PriceListId;
    }

    private static decimal? Sum(IEnumerable<decimal?> values)
    {
        var present = values.Where(value => value is not null).Select(value => value!.Value).ToList();
        return present.Count == 0 ? null : present.Sum();
    }

    private static decimal Round(decimal value) => Math.Round(value, OrderValues.QuantityScale, MidpointRounding.AwayFromZero);

    private sealed record RowPlan(IReadOnlyList<TaskReportResourceData> Rows, int ChangedRows);
}
