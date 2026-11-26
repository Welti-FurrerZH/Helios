using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Scheduling;

/// <summary>
/// «Disponieren» in der Auftragsmaske (Knopf unter den Zeiten der Etappe, <c>X:1692</c>; Entwurf 5.6;
/// Original <c>xsOrderManager.btnSchedule_Click</c>, <c>M:420-482</c>, und
/// <c>usp_ORDE_SaveOrderScheduling</c>).
/// </summary>
/// <remarks>
/// <para>
/// Vorbedingungen: Recht (Reg. C-049 vorläufig: wer den Auftrag ändern darf,
/// <see cref="OrderSchedulingPermission"/>), Auftrag änderbar (R-33, R-34), Etappe bearbeitbar
/// (Status 15 bis 24), «In Disposition anzeigen», Depot-Zeit, mindestens ein Bedarf und ein
/// Dispositionsbereich (R-35), mindestens ein Mitarbeiter oder Fahrzeug.
/// </para>
/// <para>
/// Wirkung: <see cref="TaskDispatch.Dispatch"/>. Der Kopfstatus bleibt wie im Original (die Prozedur
/// schreibt <c>tblOrder</c> nicht); den Kopf führt die Disposition (<see cref="ApplyScheduling"/>).
/// Rückweg nur über die Disposition.
/// </para>
/// </remarks>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="ExpectedVersion">Versionsmarke der Etappe, auf der die Maske beruht.</param>
public sealed record ScheduleTask(Guid OrderId, Guid TaskId, uint ExpectedVersion) : ICommand;

public sealed class ScheduleTaskValidator : AbstractValidator<ScheduleTask>
{
    public ScheduleTaskValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
    }
}

public sealed class ScheduleTaskHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    IOrderAccessGuard guard,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<ScheduleTask>
{
    public async Task<Result> Handle(ScheduleTask command, CancellationToken cancellationToken)
    {
        var permission = OrderSchedulingPermission.Ensure(currentUser);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var found = await OrderTaskSupport.LoadTaskAsync(tasks, loaded.Value, command.TaskId, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail(found.Errors);
        }

        var task = found.Value;
        var version = OrderTaskSupport.EnsureVersion(task.Version, command.ExpectedVersion, "Die Bestellung");
        if (version.IsFailed)
        {
            return version;
        }

        if (task.Status >= OrderStatusRules.Dispatched)
        {
            return Result.Fail(OrderTaskSupport.Rule(
                OrderSchedulingRules.AlreadyScheduled,
                $"Die Bestellung {task.Number} ist schon disponiert (Status {task.Status})."));
        }

        var editable = OrderTaskSupport.EnsureEditable(task);
        if (editable.IsFailed)
        {
            return editable;
        }

        var live = (await assignments.ListByTaskAsync(task.Id, cancellationToken)).Where(entry => !entry.IsDeleted).ToList();
        var requirementCount = await requirements.CountByTaskAsync(task.Id, cancellationToken);
        var ready = TaskDispatch.Check(task.ShowInScheduling, task.SchedulingDepartmentId, task.DepotTimeFrom, requirementCount, live.Count);
        if (ready.IsFailed)
        {
            return ready;
        }

        try
        {
            TaskDispatch.Dispatch(task, live, assignments);
            tasks.Update(task);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}
