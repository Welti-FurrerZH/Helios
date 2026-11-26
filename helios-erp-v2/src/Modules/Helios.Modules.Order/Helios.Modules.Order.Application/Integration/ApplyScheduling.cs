using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Integration;

/// <summary>Was die Disposition mit einer Etappe tut (Original: <c>IsLocked</c> und <c>IsTemporaryScheduled</c> von <c>#tOrder</c>).</summary>
public enum TaskSchedulingMode
{
    /// <summary>Sperre aufheben: Status 15, Zuteilungen zurück auf Wunsch bzw. entfernt (<c>usp_ORDE_SaveScheduling.sql:413-420</c>, <c>:648-668</c>).</summary>
    Reset = 0,

    /// <summary>Vorläufig disponieren: nicht gesperrt, Datum, Zeiten und Zuteilungen nach Vorgabe (<c>:453-472</c>).</summary>
    Temporary = 1,

    /// <summary>Sperren: Status mindestens 25, Datum, Zeiten und Zuteilungen nach Vorgabe (<c>:422-451</c>).</summary>
    Locked = 2,
}

/// <summary>Eine Ressource, wie die Disposition sie der Etappe zuteilt (Original <c>#tOrderTaskResource</c>).</summary>
public sealed record ScheduledResource
{
    public int ResourceKind { get; init; }
    public Guid ResourceId { get; init; }

    /// <summary>Fähigkeit; ohne Angabe die bisherige.</summary>
    public Guid? FunctionId { get; init; }

    /// <summary>Zeitfenster der Ressource (Depot und Kunde gleich, wie im Original); ohne Angabe die Zeiten der Etappe.</summary>
    public TimeOnly? TimeFrom { get; init; }

    public TimeOnly? TimeTo { get; init; }
    public bool IsLeader { get; init; }
    public bool IsBroken { get; init; }
    public int SmsStatus { get; init; }
    public string? SmsRemarks { get; init; }
    public string? Mobile { get; init; }
    public Guid? LocationId { get; init; }

    /// <summary>Agentur-Bestellung; ohne Angabe die bisherige.</summary>
    public Guid? AgencyOrderId { get; init; }
}

/// <summary>Die Angaben der Disposition zu einer Etappe.</summary>
public sealed record TaskScheduling
{
    public TaskSchedulingMode Mode { get; init; }

    /// <summary>Neues «Datum von»; ohne Angabe bleiben Datum und Zeiten (bei <see cref="TaskSchedulingMode.Reset"/> immer).</summary>
    public DateOnly? DateFrom { get; init; }

    public DateOnly? DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Standort der Disposition (<c>intDispoCompDepLocID</c>); bei <see cref="TaskSchedulingMode.Reset"/> unverändert.</summary>
    public Guid? DispoLocationId { get; init; }

    /// <summary>Übertragungsstatus an Mobile (<c>intStatusTransfer</c>).</summary>
    public int TransferStatus { get; init; }

    public bool IsOpportunitySlip { get; init; }

    /// <summary>
    /// Die Zuteilungen der Etappe nach der Disposition (ersetzen): bestehende derselben Ressource werden
    /// nachgeführt und disponiert, neue angelegt, nicht genannte zurückgenommen (Wünsche bleiben als
    /// Wunsch, geschützte bleiben). Ohne Angabe bleiben die Zuteilungen.
    /// </summary>
    public IReadOnlyList<ScheduledResource>? Resources { get; init; }
}

/// <summary>
/// Angebot an die Disposition (Entwurf 6.3, <c>ApplyScheduling</c>; Original
/// <c>usp_ORDE_SaveScheduling</c>): sperren, vorläufig disponieren oder zurücksetzen, Datum, Zeiten
/// und Standort setzen, Zuteilungen ersetzen. Ohne Route, nur über <c>ISender</c> (Adapter der
/// Disposition); verlangt deshalb nur eine Anmeldung (Vertrag M-9). Ein Datum nach dem
/// Abschlussdatum des Dossiers lehnt der Server ab (Vertrag 2.9).
/// </summary>
/// <remarks>
/// <para>
/// Status: Sperren hebt die Etappe auf mindestens 25 (<c>max</c>, wie das Original), Zurücksetzen und
/// «vorläufig» setzen sie auf 15, aber nur aus 15 bis 29; eine rückgemeldete oder verrechnete Etappe
/// lehnt der Server ab (Reg. A-067). Dienstleistungs-Positionen (Art 2) folgen wie im Original:
/// gesperrt mindestens 25, sonst aus 25 bis 29 zurück auf 15; verrechnete bleiben.
/// </para>
/// <para>
/// Kopf: <see cref="SchedulingHeaderStatus"/> berichtigt den Fehler des Originals, das den Kopfstatus
/// ohne <c>max</c> auf 25 bzw. 15 setzte und damit rückgemeldete (30) und verrechnete (35, 45)
/// Aufträge zurückstufte (<c>usp_ORDE_SaveScheduling.sql:541-556</c>).
/// </para>
/// <para>
/// Datum einer gesperrten Etappe: Bei Status 25 hebt der Server die Sperre für die Änderung kurz auf
/// und setzt sie danach wieder; ab Status 26 lässt sich das Datum nicht mehr verschieben (die Domäne
/// kennt keine Verschiebung einer gesperrten Etappe, ohne den Status zu senken).
/// </para>
/// </remarks>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="ExpectedVersion">Versionsmarke der Etappe, auf der die Disposition beruht; ohne Angabe ungeprüft.</param>
/// <param name="Scheduling">Die Angaben der Disposition.</param>
public sealed record ApplyScheduling(Guid TaskId, uint? ExpectedVersion, TaskScheduling Scheduling) : ICommand;

public sealed class ApplySchedulingValidator : AbstractValidator<ApplyScheduling>
{
    public ApplySchedulingValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Scheduling).NotNull();
        When(command => command.Scheduling is not null, () =>
        {
            RuleFor(command => command.Scheduling.Mode).IsInEnum();
            RuleFor(command => command.Scheduling.TransferStatus).GreaterThanOrEqualTo(0);
            RuleFor(command => command.Scheduling.DateTo)
                .Must((command, dateTo) => dateTo is not { } to || (command.Scheduling.DateFrom is { } from && to >= from))
                .WithMessage(OrderTaskRules.DateToBeforeFromMessage);
            RuleFor(command => command.Scheduling.DepotTimeTo)
                .Must((command, _) => command.Scheduling.DepotTimeFrom.HasValue == command.Scheduling.DepotTimeTo.HasValue)
                .WithMessage(OrderTaskRules.DepotTimesIncompleteMessage);
            RuleForEach(command => command.Scheduling.Resources).ChildRules(resource =>
            {
                resource.RuleFor(entry => entry.ResourceKind).Must(OrderResourceKinds.IsValid).WithMessage(OrderAssignmentRules.KindMessage);
                resource.RuleFor(entry => entry.ResourceId).NotEmpty().WithMessage(OrderAssignmentRules.ResourceRequiredMessage);
                resource.RuleFor(entry => entry.SmsStatus).GreaterThanOrEqualTo(0);
                resource.RuleFor(entry => entry.TimeTo)
                    .Must((entry, _) => (entry.TimeFrom is null && entry.TimeTo is null) || AssignmentOccupancy.Window(entry.TimeFrom, entry.TimeTo) is not null)
                    .WithMessage(OrderAssignmentRules.WindowMessage);
            });
            RuleFor(command => command.Scheduling.Resources)
                .Must(resources => resources is null || resources.DistinctBy(entry => (entry.ResourceKind, entry.ResourceId)).Count() == resources.Count)
                .WithMessage("Jede Ressource darf nur einmal vorkommen.");
        });
    }
}

public sealed class ApplySchedulingHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAssignmentRepository assignments,
    IDossierDirectory dossiers,
    ICurrentUser currentUser,
    IReferenceOrderSync? referenceSync = null)
    : ICommandHandler<ApplyScheduling>
{
    /// <summary>Art der Artikelgruppe «Dienstleistung» (Liste 1078); nur diese Positionen führt die Disposition nach.</summary>
    public const int ServiceGroupType = 2;

    public async Task<Result> Handle(ApplyScheduling command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var task = await tasks.GetByIdAsync(OrderTaskId.From(command.TaskId), cancellationToken);
        if (task is null)
        {
            return Result.Fail(OrderTaskSupport.TaskNotFound(command.TaskId));
        }

        if (command.ExpectedVersion is { } expected)
        {
            var version = OrderTaskSupport.EnsureVersion(task.Version, expected, "Die Bestellung");
            if (version.IsFailed)
            {
                return version;
            }
        }

        var order = await orders.GetByIdAsync(task.OrderId, cancellationToken);
        if (order is null)
        {
            return Result.Fail(OrderTaskSupport.OrderNotFound(task.OrderId.Value));
        }

        var input = command.Scheduling;
        if (input.Mode != TaskSchedulingMode.Locked && task.Status >= OrderStatusRules.Reported)
        {
            return Result.Fail(OrderTaskSupport.Rule(
                OrderSchedulingRules.ResetNotAllowed,
                $"Die Bestellung {task.Number} ist rückgemeldet oder verrechnet (Status {task.Status}); die Disposition lässt sich nicht mehr aufheben."));
        }

        if (input.Mode != TaskSchedulingMode.Reset && input.DateFrom is { } dateFrom)
        {
            var closing = await OrderTaskSupport.EnsureBeforeClosingAsync(dossiers, order, dateFrom, input.DateTo, cancellationToken);
            if (closing.IsFailed)
            {
                return closing;
            }
        }

        try
        {
            var applied = ApplyToTask(task, input);
            if (applied.IsFailed)
            {
                return applied;
            }

            tasks.Update(task);

            // Jede Speicherung der Disposition wechselt die Versionsmarke der Etappe, auch wenn sich nur
            // Zuteilungen ändern: Sonst überschrieben zwei Disponenten einander die Zuteilungen, ohne
            // dass ExpectedVersion es merkt (Entwurf Disposition 6.2, G-6).
            tasks.Touch(task);

            if (input.Mode == TaskSchedulingMode.Reset)
            {
                await ReleaseAllAsync(task, cancellationToken);
            }
            else if (input.Resources is { } resources)
            {
                await ReplaceAsync(task, resources, cancellationToken);
            }

            await FollowServicePositionsAsync(task, input.Mode == TaskSchedulingMode.Locked, cancellationToken);

            var liveTasks = await tasks.ListByOrderAsync(order.Id, cancellationToken);
            if (SchedulingHeaderStatus.Apply(order, liveTasks))
            {
                orders.Update(order);
            }

            // Referenzauftrag nachführen wie ScheduleTask (Entwurf Disposition 6.2, G-4; Original
            // usp_ORDE_SaveScheduling.sql:512-525: Status und Sperre der Referenz-Etappe). Der Dienst
            // steht zuletzt und ist wahlfrei, damit bestehende Aufrufer des Handlers gültig bleiben;
            // der Container trägt immer einen ein (NoReferenceOrderSync oder die spätere Umsetzung).
            if (referenceSync is not null)
            {
                await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            }

            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>Status, Sperre, Datum, Zeiten und Kennzeichen der Etappe.</summary>
    private static Result ApplyToTask(OrderTask task, TaskScheduling input)
    {
        switch (input.Mode)
        {
            case TaskSchedulingMode.Reset:
                Unlock(task);
                break;

            case TaskSchedulingMode.Temporary:
                Unlock(task);
                var temporary = ApplyDates(task, input);
                if (temporary.IsFailed)
                {
                    return temporary;
                }

                task.SetTemporarilyScheduled(true);
                task.SetDispoLocation(input.DispoLocationId);
                break;

            default:
                var locked = ApplyDates(task, input);
                if (locked.IsFailed)
                {
                    return locked;
                }

                task.MarkScheduled();
                task.SetTemporarilyScheduled(false);
                task.SetDispoLocation(input.DispoLocationId);
                break;
        }

        // Für alle Etappen der Speicherung (usp_ORDE_SaveScheduling.sql:403-411); nach MarkScheduled,
        // das den Übertragungsstatus sonst auf 1 setzt.
        task.SetTransferStatus(input.TransferStatus);
        task.SetOpportunitySlip(input.IsOpportunitySlip);
        return Result.Ok();
    }

    /// <summary>Status 15, nicht gesperrt, nicht vorläufig; nur aus 15 bis 29 (Reg. A-067).</summary>
    private static void Unlock(OrderTask task)
    {
        if (OrderStatusRules.CanResetToCaptured(task.Status))
        {
            task.ResetToCaptured();
        }
        else
        {
            task.SetTemporarilyScheduled(false);
        }
    }

    /// <summary>Datum und Zeiten nach Vorgabe; ohne «Datum von» bleiben sie.</summary>
    private static Result ApplyDates(OrderTask task, TaskScheduling input)
    {
        if (input.DateFrom is not { } dateFrom)
        {
            return Result.Ok();
        }

        var (depotFrom, depotTo, customerFrom, customerTo) = TaskTimeWindow.NormalizeOptional(
            input.DepotTimeFrom,
            input.DepotTimeTo,
            input.CustomerTimeFrom,
            input.CustomerTimeTo);
        if (dateFrom == task.DateFrom && input.DateTo == task.DateTo)
        {
            task.SetTimes(depotFrom, depotTo, customerFrom, customerTo);
            return Result.Ok();
        }

        if (!task.IsEditable)
        {
            if (task.Status != OrderStatusRules.Dispatched)
            {
                return Result.Fail(OrderTaskSupport.Rule(
                    OrderSchedulingRules.DateLocked,
                    $"Die Bestellung {task.Number} hat den Status {task.Status}; ihr Datum lässt sich nicht mehr verschieben."));
            }

            // Status genau 25: Sperre für die Änderung aufheben; MarkScheduled setzt sie danach wieder.
            task.ResetToCaptured();
        }

        task.Update(task.ToData() with
        {
            DateFrom = dateFrom,
            DateTo = input.DateTo,
            DepotTimeFrom = depotFrom,
            DepotTimeTo = depotTo,
            CustomerTimeFrom = customerFrom,
            CustomerTimeTo = customerTo,
        });
        return Result.Ok();
    }

    /// <summary>Zurücksetzen: jede Zuteilung zurücknehmen (<see cref="Release"/>).</summary>
    private async Task ReleaseAllAsync(OrderTask task, CancellationToken cancellationToken)
    {
        foreach (var assignment in await assignments.ListByTaskAsync(task.Id, cancellationToken))
        {
            if (!assignment.IsDeleted)
            {
                Release(assignment);
            }
        }
    }

    /// <summary>Zuteilungen ersetzen: nachführen, anlegen, nicht genannte zurücknehmen.</summary>
    private async Task ReplaceAsync(OrderTask task, IReadOnlyList<ScheduledResource> resources, CancellationToken cancellationToken)
    {
        var live = (await assignments.ListByTaskAsync(task.Id, cancellationToken)).Where(entry => !entry.IsDeleted).ToList();
        var matched = new HashSet<OrderTaskAssignmentId>();
        var dateTo = task.DateTo ?? task.DateFrom;
        foreach (var resource in resources)
        {
            var existing = live.FirstOrDefault(entry => entry.ResourceKind == resource.ResourceKind && entry.ResourceId == resource.ResourceId);
            var window = AssignmentOccupancy.Window(resource.TimeFrom, resource.TimeTo);
            var data = new OrderTaskAssignmentData
            {
                ResourceKind = resource.ResourceKind,
                ResourceId = resource.ResourceId,
                FunctionId = resource.FunctionId ?? existing?.FunctionId,
                DateFrom = task.DateFrom,
                DateTo = dateTo,
                DepotTimeFrom = window?.From ?? task.DepotTimeFrom,
                DepotTimeTo = window?.To ?? task.DepotTimeTo,
                CustomerTimeFrom = window?.From ?? task.CustomerTimeFrom,
                CustomerTimeTo = window?.To ?? task.CustomerTimeTo,
                IsWish = existing?.IsWish ?? false,
                IsLeader = resource.IsLeader,
                IsBroken = resource.IsBroken,
                ScheduleState = Math.Max(existing?.ScheduleState ?? 0, OrderTaskAssignment.ScheduledState),
                SmsStatus = resource.SmsStatus,
                SmsRemarks = resource.SmsRemarks,
                Mobile = resource.Mobile,
                LocationId = resource.LocationId,
                AlternateAssignmentId = existing?.AlternateAssignmentId,
                AgencyOrderId = resource.AgencyOrderId ?? existing?.AgencyOrderId,
            };

            if (existing is null)
            {
                await assignments.AddAsync(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, data), cancellationToken);
            }
            else
            {
                existing.Update(data);
                assignments.Update(existing);
                matched.Add(existing.Id);
            }
        }

        foreach (var other in live.Where(entry => !matched.Contains(entry.Id)))
        {
            Release(other);
        }
    }

    /// <summary>
    /// Eine Zuteilung zurücknehmen (<c>usp_ORDE_SaveScheduling.sql:648-668</c>): geschützte bleiben,
    /// Wünsche bleiben als nicht disponierter Wunsch, übrige werden entfernt.
    /// </summary>
    private void Release(OrderTaskAssignment assignment)
    {
        if (assignment.IsProtected)
        {
            return;
        }

        if (!assignment.IsWish)
        {
            assignments.Remove(assignment);
            return;
        }

        if (assignment.IsScheduled)
        {
            assignment.Update(assignment.ToData() with { ScheduleState = 0 });
            assignments.Update(assignment);
        }
    }

    /// <summary>Dienstleistungs-Positionen folgen der Sperre (<c>usp_ORDE_SaveScheduling.sql:561-582</c>), mit <c>max</c> und ohne verrechnete.</summary>
    private async Task FollowServicePositionsAsync(OrderTask task, bool locked, CancellationToken cancellationToken)
    {
        foreach (var position in await positions.ListByTaskAsync(task.Id, cancellationToken))
        {
            if (position.IsDeleted || position.GroupTypeNumber != ServiceGroupType || position.InvoiceId is not null)
            {
                continue;
            }

            if (locked)
            {
                if (position.Status < OrderStatusRules.Dispatched)
                {
                    position.RaiseStatus(OrderStatusRules.Dispatched);
                    positions.Update(position);
                }
            }
            else if (position.Status is >= OrderStatusRules.Dispatched and < OrderStatusRules.Reported)
            {
                position.SetInvoice(null, OrderStatusRules.Captured);
                positions.Update(position);
            }
        }
    }
}
