using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Feedback.Positions;

// Speichern und Löschen im Reiter «Auftragsdetail» (Entwurf Rückmeldung 5.3, 5.4). Ein Befehl, eine
// Klammer: scheitert eine Zeile, wird keine gespeichert. Berichtigt gegenüber dem Original:
// der Betrag ist immer Menge Amort. × Preis (F-Rm-14), Löschen wirkt (F-Rm-13), eine Zeile ohne
// Artikel lässt sich nicht speichern (F-Rm-12).

/// <summary>
/// Speichert die angehakten, neuen oder geänderten Zeilen (Entwurf 5.3, RF-07 bis RF-10): eine neue
/// Zeile legt eine Amortisationszeile an (mit Position höchstens eine je Position; ohne Position
/// eine Zusatzposition, deren Artikel der Server über <see cref="IItemCatalog"/> liest), eine
/// bestehende ändert Menge und Preis. Der Betrag wird immer gerechnet (RF-10); der Status der
/// Position steigt auf 30, wenn er kleiner ist (RF-09). Auftrag, Etappe und Auftragssumme bleiben.
/// Recht <see cref="FeedbackPermissions.Edit"/>. Liefert die Ids der Zeilen in der Reihenfolge der
/// Eingabe.
/// </summary>
/// <param name="Rows">1 bis <see cref="MaxRows"/> Zeilen.</param>
public sealed record SavePositionReports(IReadOnlyList<PositionReportInput> Rows) : ICommand<IReadOnlyList<Guid>>
{
    /// <summary>Höchstens so viele Zeilen je Speichern (Entwurf 8.3).</summary>
    public const int MaxRows = FeedbackDefaults.MaxPositionRowsPerSave;
}

public sealed class SavePositionReportsValidator : AbstractValidator<SavePositionReports>
{
    public SavePositionReportsValidator()
    {
        RuleFor(command => command.Rows)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Bitte mindestens eine Zeile anhaken.")
            .Must(rows => rows.Count is >= 1 and <= SavePositionReports.MaxRows)
            .WithMessage($"Bitte 1 bis {SavePositionReports.MaxRows} Zeilen speichern.")
            .Must(rows => rows.All(row => row is not null))
            .WithMessage("Eine Zeile fehlt.")
            .Must(rows => HasNoDuplicates(rows.Where(row => row.Id is not null).Select(row => row.Id!.Value)))
            .WithMessage("Eine Zeile ist mehrfach enthalten.")
            .Must(rows => HasNoDuplicates(rows.Where(row => row.Id is null && row.PositionId is not null).Select(row => row.PositionId!.Value)))
            .WithMessage("Eine Position ist mehrfach enthalten.");

        RuleForEach(command => command.Rows)
            .ChildRules(row =>
            {
                row.RuleFor(input => input.Id).NotEqual(Guid.Empty).When(input => input.Id is not null);
                row.RuleFor(input => input.ExpectedVersion).NotNull().When(input => input.Id is not null)
                    .WithMessage("Die Versionsmarke der Zeile fehlt.");
                row.RuleFor(input => input.TaskId).NotEmpty().When(input => input.Id is null)
                    .WithMessage("Bitte eine Etappe wählen.");
                row.RuleFor(input => input.PositionId).NotEqual(Guid.Empty).When(input => input.PositionId is not null);
                row.RuleFor(input => input.ItemId).NotEmpty().When(input => input.Id is null && input.PositionId is null)
                    .WithMessage("Bitte einen Artikel wählen.");
                row.RuleFor(input => input.AmortizedQuantity).Must(PositionReportSupport.IsValue)
                    .WithMessage(PositionReportSupport.ValueMessage);
                row.RuleFor(input => input.UnitPrice).Must(PositionReportSupport.IsValue)
                    .WithMessage(PositionReportSupport.ValueMessage);
            })
            .When(command => command.Rows is not null && command.Rows.All(row => row is not null));
    }

    private static bool HasNoDuplicates(IEnumerable<Guid> ids)
    {
        var seen = new HashSet<Guid>();
        return ids.All(seen.Add);
    }
}

public sealed class SavePositionReportsHandler(
    IOrderPositionReportRepository reports,
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IItemCatalog catalog,
    ICurrentUser currentUser)
    : ICommandHandler<SavePositionReports, IReadOnlyList<Guid>>
{
    /// <summary>Sprache der Momentaufnahme einer Zusatzposition (Entwurf 6.2: Deutsch).</summary>
    private const string SnapshotLanguage = OrderLanguages.Default;

    public async Task<Result<IReadOnlyList<Guid>>> Handle(SavePositionReports command, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        // 1. Alles prüfen und laden, ohne etwas zu ändern: Alles oder nichts (Entwurf 5.3).
        var plans = new List<RowPlan>(command.Rows.Count);
        var loadedTasks = new Dictionary<Guid, OrderTask?>();
        var loadedOrders = new Dictionary<OrderEntryId, OrderEntry?>();
        foreach (var row in command.Rows)
        {
            var plan = row.Id is { } id
                ? await PlanChangeAsync(row, id, cancellationToken)
                : await PlanNewAsync(row, loadedTasks, loadedOrders, cancellationToken);
            if (plan.IsFailed)
            {
                return Result.Fail<IReadOnlyList<Guid>>(plan.Errors);
            }

            plans.Add(plan.Value);
        }

        // 2. Anwenden.
        var ids = new List<Guid>(plans.Count);
        try
        {
            foreach (var plan in plans)
            {
                if (plan.Existing is { } existing)
                {
                    existing.Change(plan.Row.AmortizedQuantity, plan.Row.UnitPrice);
                    reports.Update(existing);
                    ids.Add(existing.Id.Value);
                }
                else
                {
                    var created = OrderPositionReport.Create(
                        OrderPositionReportId.New(),
                        plan.Task!.OrderId,
                        plan.Task.Id,
                        plan.Position?.Id,
                        plan.Item!,
                        plan.Row.AmortizedQuantity,
                        plan.Row.UnitPrice);
                    await reports.AddAsync(created, cancellationToken);
                    ids.Add(created.Id.Value);
                }

                // RF-09: Die Position gilt als rückgemeldet; ein höherer Status (verrechnet, fakturiert) bleibt.
                if (plan.Position is { } position && position.Status < OrderStatusRules.Reported)
                {
                    position.RaiseStatus(OrderStatusRules.Reported);
                    positions.Update(position);
                }
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail<IReadOnlyList<Guid>>(FeedbackErrors.From(exception));
        }

        return Result.Ok<IReadOnlyList<Guid>>(ids);
    }

    private async Task<Result<RowPlan>> PlanChangeAsync(PositionReportInput row, Guid id, CancellationToken cancellationToken)
    {
        var report = await reports.GetByIdAsync(OrderPositionReportId.From(id), cancellationToken);
        if (report is null || report.IsDeleted)
        {
            return Result.Fail<RowPlan>(FeedbackErrors.PositionReportNotFound(id));
        }

        if (report.Version != row.ExpectedVersion)
        {
            return Result.Fail<RowPlan>(FeedbackErrors.Changed(await WhatAsync(report, cancellationToken)));
        }

        OrderPosition? position = null;
        if (report.PositionId is { } positionId)
        {
            // Eine inzwischen gelöschte Position hindert das Ändern der Amortisationszeile nicht.
            position = await positions.GetByIdAsync(positionId, cancellationToken);
            if (position is { IsDeleted: true })
            {
                position = null;
            }
        }

        return Result.Ok(new RowPlan(row, report, null, position, null));
    }

    private async Task<Result<RowPlan>> PlanNewAsync(
        PositionReportInput row,
        Dictionary<Guid, OrderTask?> loadedTasks,
        Dictionary<OrderEntryId, OrderEntry?> loadedOrders,
        CancellationToken cancellationToken)
    {
        if (!loadedTasks.TryGetValue(row.TaskId, out var task))
        {
            task = await tasks.GetByIdAsync(OrderTaskId.From(row.TaskId), cancellationToken);
            loadedTasks[row.TaskId] = task;
        }

        if (task is null || task.IsDeleted)
        {
            return Result.Fail<RowPlan>(FeedbackErrors.TaskNotFound(row.TaskId));
        }

        if (!loadedOrders.TryGetValue(task.OrderId, out var order))
        {
            order = await orders.GetByIdAsync(task.OrderId, cancellationToken);
            loadedOrders[task.OrderId] = order;
        }

        if (order is null || order.IsDeleted)
        {
            return Result.Fail<RowPlan>(FeedbackErrors.OrderNotFound(task.OrderId.Value));
        }

        if (row.PositionId is { } positionGuid)
        {
            var position = await positions.GetByIdAsync(OrderPositionId.From(positionGuid), cancellationToken);
            if (position is null || position.IsDeleted || position.TaskId != task.Id)
            {
                return Result.Fail<RowPlan>(FeedbackErrors.PositionNotFound(positionGuid));
            }

            if (!AmortizationRules.IsMaterial(position.GroupTypeNumber, position.IsWarehouseRent))
            {
                return Result.Fail<RowPlan>(FeedbackErrors.PositionNotMaterial(order.Number, task.Number, position.ItemName));
            }

            if (await reports.FindByPositionAsync(position.Id, cancellationToken) is { IsDeleted: false })
            {
                return Result.Fail<RowPlan>(FeedbackErrors.PositionAlreadyReported(order.Number, task.Number, position.ItemName));
            }

            return Result.Ok(new RowPlan(row, null, task, position, position.ToItem()));
        }

        // Zusatzposition (RF-08): Nummer, Bezeichnung und Art liest der Server; die Oberfläche liefert nur die Id.
        if (!catalog.IsAvailable)
        {
            return Result.Fail<RowPlan>(IntegrationErrors.Unavailable("item_catalog"));
        }

        var snapshot = await catalog.GetAsync(row.ItemId, SnapshotLanguage, cancellationToken);
        if (snapshot is null)
        {
            return Result.Fail<RowPlan>(PositionReportSupport.ItemNotFound(row.ItemId));
        }

        if (!AmortizationRules.IsSelectableItem(snapshot.GroupTypeNumber))
        {
            return Result.Fail<RowPlan>(FeedbackErrors.ItemTypeInvalid());
        }

        return Result.Ok(new RowPlan(row, null, task, null, snapshot.ToPositionItem()));
    }

    /// <summary>Die Zeile in Worten für die Meldung (Entwurf 5.3: Auftrag, Etappe und Artikel).</summary>
    private async Task<string> WhatAsync(OrderPositionReport report, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(report.OrderId, cancellationToken);
        var task = await tasks.GetByIdAsync(report.TaskId, cancellationToken);
        return order is null || task is null
            ? $"Die Amortisationszeile «{report.ItemName}»"
            : $"Die Amortisationszeile {FeedbackErrors.Where(order.Number, task.Number, report.ItemName)}";
    }

    /// <summary>Geprüfte Zeile: entweder eine bestehende Amortisationszeile oder die Teile einer neuen.</summary>
    private sealed record RowPlan(PositionReportInput Row, OrderPositionReport? Existing, OrderTask? Task, OrderPosition? Position, OrderPositionItem? Item);
}

/// <summary>
/// Löscht eine gespeicherte Amortisationszeile (weich; Entwurf 5.4, RF-13). Die Position erscheint
/// danach wieder als Vorschlag, ihr Status bleibt. Im Original ohne Wirkung (F-Rm-13). Recht
/// <see cref="FeedbackPermissions.Delete"/>.
/// </summary>
/// <param name="Id">Die Amortisationszeile.</param>
/// <param name="ExpectedVersion">Versionsmarke der gelesenen Zeile.</param>
public sealed record DeletePositionReport(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeletePositionReportValidator : AbstractValidator<DeletePositionReport>
{
    public DeletePositionReportValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeletePositionReportHandler(
    IOrderPositionReportRepository reports,
    ICurrentUser currentUser)
    : ICommandHandler<DeletePositionReport>
{
    public async Task<Result> Handle(DeletePositionReport command, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var report = await reports.GetByIdAsync(OrderPositionReportId.From(command.Id), cancellationToken);
        if (report is null || report.IsDeleted)
        {
            return Result.Fail(FeedbackErrors.PositionReportNotFound(command.Id));
        }

        if (report.Version != command.ExpectedVersion)
        {
            return Result.Fail(FeedbackErrors.Changed($"Die Amortisationszeile «{report.ItemName}»"));
        }

        reports.Remove(report);
        return Result.Ok();
    }
}
