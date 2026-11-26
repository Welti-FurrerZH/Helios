using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Tasks;

// Jeder Befehl dieses Pakets prüft zuerst das Recht und über IOrderAccessGuard die Sperren R-33 und
// R-34 des Auftrags, an Unterzeilen dazu die Bearbeitbarkeit der Etappe (R-36). Gespeichert wird in
// der Klammer des Befehls (UnitOfWorkBehavior); die Befehle geben nur die Id zurück, die Oberfläche
// liest Zeilen und Summen danach neu (Entwurf 5.3). Nach jeder Änderung an Etappe, Position, Adresse
// oder Bedarf führt IReferenceOrderSync den Referenzauftrag nach (Entwurf 4.11; heute ohne Wirkung).

internal static class OrderTaskCommandSupport
{
    /// <summary>R-32: neue Etappe mit Datum von = heute, ohne Datum bis, «In Disposition anzeigen» ja.</summary>
    public static OrderTaskData NewTaskData(DateOnly today) => new() { DateFrom = today, ShowInScheduling = true };

    /// <summary>Abschrift einer Zuteilung für eine kopierte Etappe: Wunsch, nicht disponiert, ohne SMS, Ersatz und Agentur-Bestellung.</summary>
    public static OrderTaskAssignmentData CopyOf(OrderTaskAssignment assignment) => assignment.ToData() with
    {
        IsWish = true,
        IsLeader = false,
        IsBroken = false,
        ScheduleState = 0,
        SmsStatus = 0,
        SmsRemarks = null,
        AlternateAssignmentId = null,
        AgencyOrderId = null,
    };
}

// ---------------------------------------------------------------------------
// Neue Etappe (Leiste der Liste «Bestellung», Aufgabe AddNewOrderTask, X:66-83)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt eine Etappe an: nächste Nummer, Status 15 (R-32). Ohne Angaben gelten die Vorgaben von
/// R-32 (Datum von = heute, «In Disposition anzeigen» ja). R-35 (Bedarf und Dispositionsbereich)
/// prüft erst <see cref="UpdateOrderTask"/>: Ein Bedarf lässt sich erst an einer bestehenden Etappe
/// erfassen.
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="Data">Angaben der Etappe; ohne Angabe die Vorgaben von R-32.</param>
public sealed record AddOrderTask(Guid OrderId, OrderTaskData? Data = null) : ICommand<Guid>;

public sealed class AddOrderTaskValidator : AbstractValidator<AddOrderTask>
{
    public AddOrderTaskValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        When(command => command.Data is not null, () => RuleFor(command => command.Data!).SetValidator(new OrderTaskDataValidator()));
    }
}

public sealed class AddOrderTaskHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderAccessGuard guard,
    IDossierDirectory dossiers,
    IDepartmentDirectory departments,
    IReferenceOrderSync referenceSync,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<AddOrderTask, Guid>
{
    public async Task<Result<Guid>> Handle(AddOrderTask command, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var order = loaded.Value;
        var data = OrderTaskSupport.NormalizeTimes(command.Data ?? OrderTaskCommandSupport.NewTaskData(clock.Today));
        var checks = Result.Merge(
            await OrderTaskSupport.EnsureBeforeClosingAsync(dossiers, order, data.DateFrom, data.DateTo, cancellationToken),
            await OrderTaskSupport.EnsureSchedulingDepartmentAsync(departments, data.SchedulingDepartmentId, cancellationToken));
        if (checks.IsFailed)
        {
            return Result.Fail<Guid>(checks.Errors);
        }

        try
        {
            var number = await tasks.NextNumberAsync(order.Id, cancellationToken);
            var task = OrderTask.Create(OrderTaskId.New(), order.Id, number, data);
            await tasks.AddAsync(task, cancellationToken);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok(task.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Etappe ändern (Reiter «Allgemein» der Etappe, Speichern)
// ---------------------------------------------------------------------------

/// <summary>
/// Ändert die Angaben einer Etappe. Regeln: Etappe bearbeitbar (R-36); Zeiten nach R-30 in
/// Reihenfolge gebracht, unvollständige abgelehnt (Validator); Datum nicht nach dem Abschlussdatum
/// des Dossiers (Vertrag 2.9); mit «In Disposition anzeigen» mindestens ein Bedarf und ein
/// Dispositionsbereich (R-35). Ändert «Datum von», wandern die noch nicht disponierten Zuteilungen
/// um dieselbe Anzahl Tage mit (R-42). Ändert «Optionen», rechnet der Server die Summen neu.
/// </summary>
public sealed record UpdateOrderTask(Guid OrderId, Guid TaskId, uint ExpectedVersion, OrderTaskData Data) : ICommand;

public sealed class UpdateOrderTaskValidator : AbstractValidator<UpdateOrderTask>
{
    public UpdateOrderTaskValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OrderTaskDataValidator());
    }
}

public sealed class UpdateOrderTaskHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    IOrderAccessGuard guard,
    IDossierDirectory dossiers,
    IDepartmentDirectory departments,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOrderTask>
{
    public async Task<Result> Handle(UpdateOrderTask command, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var order = loaded.Value;
        var found = await OrderTaskSupport.LoadTaskAsync(tasks, order, command.TaskId, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail(found.Errors);
        }

        var task = found.Value;
        var state = Result.Merge(
            OrderTaskSupport.EnsureVersion(task.Version, command.ExpectedVersion, "Die Etappe"),
            OrderTaskSupport.EnsureEditable(task));
        if (state.IsFailed)
        {
            return state;
        }

        var data = OrderTaskSupport.NormalizeTimes(command.Data);
        var checks = await CheckAsync(order, task, data, cancellationToken);
        if (checks.IsFailed)
        {
            return checks;
        }

        try
        {
            var previousDateFrom = task.DateFrom;
            var wasOption = task.IsOption;
            task.Update(data);
            tasks.Update(task);

            if (task.DateFrom != previousDateFrom)
            {
                await MoveAssignmentsAsync(task, task.DateFrom.DayNumber - previousDateFrom.DayNumber, cancellationToken);
            }

            if (task.IsOption != wasOption)
            {
                await recalculator.RecalculateAsync(order, OrderRecalculationChanges.None, cancellationToken);
            }

            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    private async Task<Result> CheckAsync(OrderEntry order, OrderTask task, OrderTaskData data, CancellationToken cancellationToken)
    {
        var closing = await OrderTaskSupport.EnsureBeforeClosingAsync(dossiers, order, data.DateFrom, data.DateTo, cancellationToken);

        // Ein Dispositionsbereich, der nicht mehr als solcher gekennzeichnet ist, bleibt stehen,
        // solange ihn niemand ändert (Altdaten).
        var department = data.SchedulingDepartmentId == task.SchedulingDepartmentId
            ? Result.Ok()
            : await OrderTaskSupport.EnsureSchedulingDepartmentAsync(departments, data.SchedulingDepartmentId, cancellationToken);

        var requirementCount = data.ShowInScheduling ? await requirements.CountByTaskAsync(task.Id, cancellationToken) : 0;
        var scheduling = OrderTaskSupport.EnsureSchedulingReady(data.ShowInScheduling, data.SchedulingDepartmentId, requirementCount);
        return Result.Merge(closing, department, scheduling);
    }

    /// <summary>R-42 (Annahme): noch nicht disponierte Zuteilungen wandern mit dem Datum der Etappe.</summary>
    private async Task MoveAssignmentsAsync(OrderTask task, int days, CancellationToken cancellationToken)
    {
        foreach (var assignment in await assignments.ListByTaskAsync(task.Id, cancellationToken))
        {
            if (assignment.IsDeleted || assignment.IsScheduled)
            {
                continue;
            }

            assignment.MoveTo(assignment.DateFrom.AddDays(days), assignment.DateTo.AddDays(days));
            assignments.Update(assignment);
        }
    }
}

// ---------------------------------------------------------------------------
// Etappe löschen
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht eine Etappe samt Positionen, Adressen, Bedarf und Zuteilungen (weich; Entwurf 5.4), nur
/// unter Status 25 (R-37), und rechnet die Summen neu. Verlangt das Recht
/// <see cref="OrderPermissions.Delete"/> und dazu die Änderbarkeit des Auftrags.
/// </summary>
public sealed record DeleteOrderTask(Guid OrderId, Guid TaskId, uint ExpectedVersion) : ICommand;

public sealed class DeleteOrderTaskValidator : AbstractValidator<DeleteOrderTask>
{
    public DeleteOrderTaskValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
    }
}

public sealed class DeleteOrderTaskHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    IOrderAccessGuard guard,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteOrderTask>
{
    public async Task<Result> Handle(DeleteOrderTask command, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var order = loaded.Value;
        var found = await OrderTaskSupport.LoadTaskAsync(tasks, order, command.TaskId, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail(found.Errors);
        }

        var task = found.Value;
        var version = OrderTaskSupport.EnsureVersion(task.Version, command.ExpectedVersion, "Die Etappe");
        if (version.IsFailed)
        {
            return version;
        }

        if (!task.IsDeletable)
        {
            return Result.Fail(OrderTaskSupport.Rule(
                OrderTaskRules.TaskNotDeletable,
                $"Die Etappe {task.Number} ist disponiert oder weiter (Status {task.Status}) und lässt sich nicht löschen."));
        }

        // Positionen mit Rechnung sperren das Löschen (Befund ablauf/B6): Sonst scheitert das Speichern des Entwurfs.
        var taskPositions = await positions.ListByTaskAsync(task.Id, cancellationToken);
        var invoiced = OrderPositionInvoiceLock.EnsureNoneInvoiced(taskPositions, $"Die Etappe {task.Number}");
        if (invoiced.IsFailed)
        {
            return invoiced;
        }

        foreach (var position in taskPositions)
        {
            positions.Remove(position);
        }

        foreach (var address in await addresses.ListByTaskAsync(task.Id, cancellationToken))
        {
            addresses.Remove(address);
        }

        foreach (var requirement in await requirements.ListByTaskAsync(task.Id, cancellationToken))
        {
            requirements.Remove(requirement);
        }

        foreach (var assignment in await assignments.ListByTaskAsync(task.Id, cancellationToken))
        {
            assignments.Remove(assignment);
        }

        tasks.Remove(task);

        try
        {
            await recalculator.RecalculateAsync(order, OrderRecalculationChanges.None, cancellationToken);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Etappe kopieren («Erweitert kopieren», X:1668, X:2416)
// ---------------------------------------------------------------------------

/// <summary>
/// Kopiert eine Etappe mit Positionen, Adressen, Bedarf und Zuteilungen in denselben Auftrag
/// (Entwurf 5.4): neue Nummer, Status 15, gleiche Daten und Zeiten. Positionen beginnen mit Status
/// 15, ohne Liefermenge und Rechnung, und werden neu gerechnet; Zuteilungen sind Wünsche, nicht
/// disponiert. Liefert die Id der neuen Etappe.
/// </summary>
public sealed record CopyOrderTask(Guid OrderId, Guid TaskId) : ICommand<Guid>;

public sealed class CopyOrderTaskValidator : AbstractValidator<CopyOrderTask>
{
    public CopyOrderTaskValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
    }
}

public sealed class CopyOrderTaskHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    IOrderAccessGuard guard,
    IDossierDirectory dossiers,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<CopyOrderTask, Guid>
{
    public async Task<Result<Guid>> Handle(CopyOrderTask command, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var order = loaded.Value;
        var found = await OrderTaskSupport.LoadTaskAsync(tasks, order, command.TaskId, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<Guid>(found.Errors);
        }

        var source = found.Value;
        var closing = await OrderTaskSupport.EnsureBeforeClosingAsync(dossiers, order, source.DateFrom, source.DateTo, cancellationToken);
        if (closing.IsFailed)
        {
            return Result.Fail<Guid>(closing.Errors);
        }

        try
        {
            var number = await tasks.NextNumberAsync(order.Id, cancellationToken);
            var copy = OrderTask.Create(OrderTaskId.New(), order.Id, number, source.ToData());
            await tasks.AddAsync(copy, cancellationToken);

            var copiedPositions = new List<OrderPosition>();
            foreach (var position in await positions.ListByTaskAsync(source.Id, cancellationToken))
            {
                if (position.IsDeleted)
                {
                    continue;
                }

                var duplicate = OrderPosition.Create(OrderPositionId.New(), order.Id, copy.Id, position.Sequence, position.ToItem(), position.ToData());
                await positions.AddAsync(duplicate, cancellationToken);
                copiedPositions.Add(duplicate);
            }

            foreach (var address in await addresses.ListByTaskAsync(source.Id, cancellationToken))
            {
                if (!address.IsDeleted)
                {
                    await addresses.AddAsync(OrderTaskAddress.Create(OrderTaskAddressId.New(), copy.Id, address.SortOrder, address.ToData()), cancellationToken);
                }
            }

            foreach (var requirement in await requirements.ListByTaskAsync(source.Id, cancellationToken))
            {
                if (!requirement.IsDeleted)
                {
                    await requirements.AddAsync(OrderTaskRequirement.Create(OrderTaskRequirementId.New(), copy.Id, requirement.ToData()), cancellationToken);
                }
            }

            foreach (var assignment in await assignments.ListByTaskAsync(source.Id, cancellationToken))
            {
                if (!assignment.IsDeleted)
                {
                    await assignments.AddAsync(
                        OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), copy.Id, OrderTaskCommandSupport.CopyOf(assignment)),
                        cancellationToken);
                }
            }

            if (copiedPositions.Count > 0)
            {
                await recalculator.RecalculateAsync(order, new OrderRecalculationChanges([copy], copiedPositions), cancellationToken);
            }

            await referenceSync.SyncTaskAsync(copy.Id, cancellationToken);
            return Result.Ok(copy.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}
