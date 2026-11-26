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

namespace Helios.Modules.Order.Application.Assignments;

// Reiter «Ressource» der Etappe (X:2284-2329) mit den Unterreitern «Mitarbeiter» und «Fahrzeug»:
// Zuteilungen je Zeile mit eigener Versionsmarke (Reg. A-009). «Neu» öffnet den Dialog «Ressource
// auswählen» (X:1354-1417) und legt eine Wunsch-Zuteilung an (X:222-286); änderbar ist nur die
// Fähigkeit (X:2289), sonst löschen und neu anlegen (Entwurf 5.5). Die Liste ist gesperrt, solange
// die Etappe nicht bearbeitbar ist (R-36); jeder Befehl prüft vorher Recht und Sperren des Auftrags
// (R-33, R-34) über IOrderAccessGuard.

// ---------------------------------------------------------------------------
// Liste
// ---------------------------------------------------------------------------

/// <summary>Die Zuteilungen einer Etappe in der Reihenfolge der Erfassung. Verlangt das Leserecht.</summary>
public sealed record ListTaskAssignments(Guid OrderId, Guid TaskId) : IQuery<IReadOnlyList<OrderTaskAssignmentDto>>;

public sealed class ListTaskAssignmentsValidator : AbstractValidator<ListTaskAssignments>
{
    public ListTaskAssignmentsValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

public sealed class ListTaskAssignmentsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAssignmentRepository assignments,
    ICurrentUser currentUser)
    : IQueryHandler<ListTaskAssignments, IReadOnlyList<OrderTaskAssignmentDto>>
{
    public async Task<Result<IReadOnlyList<OrderTaskAssignmentDto>>> Handle(ListTaskAssignments query, CancellationToken cancellationToken)
    {
        var task = await OrderTaskRowSupport.LoadReadableAsync(orders, tasks, currentUser, query.OrderId, query.TaskId, cancellationToken);
        if (task.IsFailed)
        {
            return Result.Fail<IReadOnlyList<OrderTaskAssignmentDto>>(task.Errors);
        }

        IReadOnlyList<OrderTaskAssignmentDto> result = (await assignments.ListByTaskAsync(task.Value.Id, cancellationToken))
            .Where(assignment => !assignment.IsDeleted)
            .Select(assignment => assignment.ToDto())
            .ToList();
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Neue Zuteilung (Dialog «Ressource auswählen», OK)
// ---------------------------------------------------------------------------

/// <summary>
/// Angaben einer neuen Zuteilung aus dem Dialog «Ressource auswählen». Ohne <see cref="DateFrom"/>
/// gelten Datum und Zeiten der Etappe (der Dialog übernimmt sie, <c>X:1386-1398</c>); mit Datum
/// gelten die Zeiten dieser Angaben.
/// </summary>
public sealed record NewTaskAssignment
{
    /// <summary>1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</summary>
    public int ResourceKind { get; init; }

    public Guid ResourceId { get; init; }

    /// <summary>«Fähigkeit»; ohne Angabe bei Fahrzeugen und Agentur-Ressourcen die des Stamms.</summary>
    public Guid? FunctionId { get; init; }

    public DateOnly? DateFrom { get; init; }
    public DateOnly? DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }
}

public sealed class NewTaskAssignmentValidator : AbstractValidator<NewTaskAssignment>
{
    public NewTaskAssignmentValidator()
    {
        RuleFor(data => data.ResourceKind).Must(OrderResourceKinds.IsValid).WithMessage(OrderAssignmentRules.KindMessage);
        RuleFor(data => data.ResourceId).NotEmpty().WithMessage(OrderAssignmentRules.ResourceRequiredMessage);
        RuleFor(data => data.DateFrom)
            .NotNull()
            .When(data => data.DateTo is not null || HasAnyTime(data))
            .WithMessage(OrderTaskRules.DateRequiredMessage);
        RuleFor(data => data.DateTo)
            .Must((data, dateTo) => dateTo is not { } to || data.DateFrom is not { } from || to >= from)
            .WithMessage(OrderAssignmentRules.RangeMessage);
        RuleFor(data => data.DepotTimeTo)
            .Must((data, _) => data.DepotTimeFrom.HasValue == data.DepotTimeTo.HasValue)
            .WithMessage(OrderTaskRules.DepotTimesIncompleteMessage);
        RuleFor(data => data.CustomerTimeFrom)
            .Must((data, _) => (!data.CustomerTimeFrom.HasValue && !data.CustomerTimeTo.HasValue) || data.DepotTimeFrom.HasValue)
            .WithMessage(OrderTaskRules.CustomerTimesWithoutDepotMessage);
        RuleFor(data => data.DepotTimeFrom).Must(OnRaster).WithMessage(OrderTaskRules.RasterMessage);
        RuleFor(data => data.DepotTimeTo).Must(OnRaster).WithMessage(OrderTaskRules.RasterMessage);
        RuleFor(data => data.CustomerTimeFrom).Must(OnRaster).WithMessage(OrderTaskRules.RasterMessage);
        RuleFor(data => data.CustomerTimeTo).Must(OnRaster).WithMessage(OrderTaskRules.RasterMessage);
    }

    private static bool OnRaster(TimeOnly? time) => time is not { } value || TaskTimeWindow.IsOnRaster(value);

    private static bool HasAnyTime(NewTaskAssignment data) =>
        data.DepotTimeFrom.HasValue || data.DepotTimeTo.HasValue || data.CustomerTimeFrom.HasValue || data.CustomerTimeTo.HasValue;
}

/// <summary>
/// Teilt der Etappe eine Ressource als Wunsch zu (Entwurf 5.5). Regeln: Etappe bearbeitbar (R-36);
/// dieselbe Ressource nicht zweimal in derselben Etappe; mit angeschlossenem Modul Mitarbeiter muss
/// es die Ressource geben und sie aktiv sein; «Datum bis» nie vor «Datum von» (R-41); Zeiten nach
/// R-30. Überschneidungen mit Zuteilungen derselben Ressource in anderen Etappen meldet das
/// Ergebnis als Warnung, ohne zu sperren (Annahme, Entwurf 5.5).
/// </summary>
public sealed record AddTaskAssignment(Guid OrderId, Guid TaskId, NewTaskAssignment Data) : ICommand<TaskAssignmentAdded>;

public sealed class AddTaskAssignmentValidator : AbstractValidator<AddTaskAssignment>
{
    public AddTaskAssignmentValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new NewTaskAssignmentValidator());
    }
}

public sealed class AddTaskAssignmentHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAssignmentRepository assignments,
    IOrderAccessGuard guard,
    IOrderResourceDirectory resources,
    ICurrentUser currentUser)
    : ICommandHandler<AddTaskAssignment, TaskAssignmentAdded>
{
    public async Task<Result<TaskAssignmentAdded>> Handle(AddTaskAssignment command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<TaskAssignmentAdded>(loaded.Errors);
        }

        var task = loaded.Value.Task;
        var input = command.Data;
        var existing = await assignments.ListByTaskAsync(task.Id, cancellationToken);
        if (existing.Any(entry => !entry.IsDeleted && entry.ResourceKind == input.ResourceKind && entry.ResourceId == input.ResourceId))
        {
            return Result.Fail<TaskAssignmentAdded>(OrderAssignmentSupport.Rule(
                OrderAssignmentRules.Duplicate,
                "Diese Ressource ist der Bestellung schon zugeteilt."));
        }

        var functionId = input.FunctionId;
        if (resources.IsAvailable)
        {
            var found = await resources.FindAsync(input.ResourceKind, input.ResourceId, cancellationToken);
            if (found.IsFailed)
            {
                return Result.Fail<TaskAssignmentAdded>(found.Errors);
            }

            if (found.Value is not { } resource)
            {
                return Result.Fail<TaskAssignmentAdded>(OrderAssignmentSupport.Rule(
                    OrderAssignmentRules.ResourceNotFound,
                    "Die gewählte Ressource gibt es nicht (mehr)."));
            }

            if (!resource.IsActive)
            {
                return Result.Fail<TaskAssignmentAdded>(OrderAssignmentSupport.Rule(
                    OrderAssignmentRules.ResourceInactive,
                    "Die gewählte Ressource ist nicht aktiv und lässt sich nicht zuteilen."));
            }

            // Fahrzeuge tragen ihren Fahrzeugtyp als Fähigkeit (X:281, tbxFunctionID).
            if (functionId is null && input.ResourceKind != OrderResourceKinds.Employee)
            {
                functionId = resource.FunctionId;
            }
        }

        try
        {
            var assignment = OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, ToData(task, input, functionId));
            await assignments.AddAsync(assignment, cancellationToken);

            // Die Tafel der Disposition speichert je Etappe mit deren Versionsmarke; eine Änderung der
            // Zuteilungen in der Auftragsmaske muss diese Marke wechseln (Entwurf Disposition 6.2, G-6).
            tasks.Touch(task);
            var overlaps = await OrderAssignmentSupport.OverlapsAsync(assignments, assignment, cancellationToken);
            return Result.Ok(new TaskAssignmentAdded(assignment.Id.Value, overlaps));
        }
        catch (DomainException exception)
        {
            return Result.Fail<TaskAssignmentAdded>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>Wunsch-Zuteilung; ohne Datum mit Datum und Zeiten der Etappe.</summary>
    private static OrderTaskAssignmentData ToData(OrderTask task, NewTaskAssignment input, Guid? functionId)
    {
        if (input.DateFrom is not { } dateFrom)
        {
            return new OrderTaskAssignmentData
            {
                ResourceKind = input.ResourceKind,
                ResourceId = input.ResourceId,
                FunctionId = functionId,
                DateFrom = task.DateFrom,
                DateTo = task.DateTo ?? task.DateFrom,
                DepotTimeFrom = task.DepotTimeFrom,
                DepotTimeTo = task.DepotTimeTo,
                CustomerTimeFrom = task.CustomerTimeFrom,
                CustomerTimeTo = task.CustomerTimeTo,
                IsWish = true,
            };
        }

        var (depotFrom, depotTo, customerFrom, customerTo) = TaskTimeWindow.NormalizeOptional(
            input.DepotTimeFrom,
            input.DepotTimeTo,
            input.CustomerTimeFrom,
            input.CustomerTimeTo);
        return new OrderTaskAssignmentData
        {
            ResourceKind = input.ResourceKind,
            ResourceId = input.ResourceId,
            FunctionId = functionId,
            DateFrom = dateFrom,
            DateTo = input.DateTo ?? dateFrom,
            DepotTimeFrom = depotFrom,
            DepotTimeTo = depotTo,
            CustomerTimeFrom = customerFrom,
            CustomerTimeTo = customerTo,
            IsWish = true,
        };
    }
}

// ---------------------------------------------------------------------------
// Fähigkeit ändern (Spalte «Fähigkeit» der Liste «Mitarbeiter», X:2289)
// ---------------------------------------------------------------------------

/// <summary>Ändert die Fähigkeit einer Zuteilung; sonst ist eine Zuteilung nicht änderbar (Entwurf 5.5).</summary>
public sealed record UpdateTaskAssignmentFunction(Guid OrderId, Guid TaskId, Guid AssignmentId, uint ExpectedVersion, Guid? FunctionId) : ICommand;

public sealed class UpdateTaskAssignmentFunctionValidator : AbstractValidator<UpdateTaskAssignmentFunction>
{
    public UpdateTaskAssignmentFunctionValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.AssignmentId).NotEmpty();
    }
}

public sealed class UpdateTaskAssignmentFunctionHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAssignmentRepository assignments,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateTaskAssignmentFunction>
{
    public async Task<Result> Handle(UpdateTaskAssignmentFunction command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var assignment = await OrderAssignmentSupport.LoadAsync(assignments, loaded.Value.Task, command.AssignmentId, cancellationToken);
        if (assignment.IsFailed)
        {
            return Result.Fail(assignment.Errors);
        }

        var version = OrderTaskSupport.EnsureVersion(assignment.Value.Version, command.ExpectedVersion, "Die Zuteilung");
        if (version.IsFailed)
        {
            return version;
        }

        assignment.Value.ChangeFunction(command.FunctionId);
        assignments.Update(assignment.Value);

        // Versionsmarke der Etappe wechseln (Entwurf Disposition 6.2, G-6).
        tasks.Touch(loaded.Value.Task);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Zuteilung löschen (Liste: Zeile entfernen, X:2287 «UserDeletedRows»)
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht eine Zuteilung (weich). Eine vor Löschen geschützte Zuteilung (Stand der Disposition ab 2)
/// lehnt der Server ab; eine disponierte Etappe ist ohnehin gesperrt (R-36).
/// </summary>
public sealed record DeleteTaskAssignment(Guid OrderId, Guid TaskId, Guid AssignmentId, uint ExpectedVersion) : ICommand;

public sealed class DeleteTaskAssignmentValidator : AbstractValidator<DeleteTaskAssignment>
{
    public DeleteTaskAssignmentValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.AssignmentId).NotEmpty();
    }
}

public sealed class DeleteTaskAssignmentHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAssignmentRepository assignments,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteTaskAssignment>
{
    public async Task<Result> Handle(DeleteTaskAssignment command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var assignment = await OrderAssignmentSupport.LoadAsync(assignments, loaded.Value.Task, command.AssignmentId, cancellationToken);
        if (assignment.IsFailed)
        {
            return Result.Fail(assignment.Errors);
        }

        var version = OrderTaskSupport.EnsureVersion(assignment.Value.Version, command.ExpectedVersion, "Die Zuteilung");
        if (version.IsFailed)
        {
            return version;
        }

        if (assignment.Value.IsProtected)
        {
            return Result.Fail(OrderAssignmentSupport.Rule(
                OrderAssignmentRules.Protected,
                "Diese Zuteilung ist in der Disposition vor Löschen geschützt."));
        }

        assignments.Remove(assignment.Value);

        // Versionsmarke der Etappe wechseln (Entwurf Disposition 6.2, G-6).
        tasks.Touch(loaded.Value.Task);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Belegte Ressourcen (GET api/v1/order/assignments/busy, Entwurf 5.5 und 8.3)
// ---------------------------------------------------------------------------

/// <summary>
/// Belegte Ressourcen: alle Zuteilungen (Wunsch oder disponiert), die den Zeitraum
/// <paramref name="From"/> bis <paramref name="To"/> und das Zeitfenster schneiden
/// (<see cref="AssignmentOccupancy"/>). Ohne Zeitfenster gilt der ganze Tag. Die Oberfläche zieht sie
/// zusammen mit den Absenzen des Moduls Mitarbeiter von den Verfügbaren ab; die Disposition liest
/// dieselbe Abfrage über ihren Adapter. Verlangt das Leserecht der Maske «Auftrag».
/// </summary>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag (eingeschlossen), höchstens 400 Tage nach dem ersten.</param>
/// <param name="TimeFrom">Beginn des Zeitfensters am Tag oder leer.</param>
/// <param name="TimeTo">Ende des Zeitfensters am Tag oder leer.</param>
/// <param name="Kind">Nur diese Art (<c>OrderResourceKinds</c>) oder alle.</param>
public sealed record ListBusyResources(DateOnly From, DateOnly To, TimeOnly? TimeFrom = null, TimeOnly? TimeTo = null, int? Kind = null)
    : IQuery<IReadOnlyList<BusyResourceDto>>;

public sealed class ListBusyResourcesValidator : AbstractValidator<ListBusyResources>
{
    public ListBusyResourcesValidator()
    {
        RuleFor(query => query.From).NotEqual(default(DateOnly)).WithMessage(OrderTaskRules.DateRequiredMessage);
        RuleFor(query => query.To)
            .Must((query, to) => to >= query.From)
            .WithMessage(OrderAssignmentRules.RangeMessage)
            .Must((query, to) => to.DayNumber - query.From.DayNumber <= OrderAssignmentRules.MaxBusyRangeDays)
            .WithMessage(OrderAssignmentRules.BusyRangeMessage);
        RuleFor(query => query.TimeTo)
            .Must((query, _) => (query.TimeFrom is null && query.TimeTo is null) || AssignmentOccupancy.Window(query.TimeFrom, query.TimeTo) is not null)
            .WithMessage(OrderAssignmentRules.WindowMessage);
        RuleFor(query => query.Kind)
            .Must(kind => kind is not { } value || OrderResourceKinds.IsValid(value))
            .WithMessage(OrderAssignmentRules.KindMessage);
    }
}

public sealed class ListBusyResourcesHandler(
    IOrderTaskAssignmentRepository assignments,
    ICurrentUser currentUser)
    : IQueryHandler<ListBusyResources, IReadOnlyList<BusyResourceDto>>
{
    /// <summary>
    /// Leserecht der Dispositionstafel. Die Tafel fragt die Belegung über diese Abfrage ab; ein
    /// Disponent braucht dafür nicht auch das Leserecht der Maske «Auftrag» (die Antwort trägt nur
    /// Ressource, Tag und Zeit).
    /// </summary>
    internal const string SchedulingBoardView = "disposition.board.view";

    public async Task<Result<IReadOnlyList<BusyResourceDto>>> Handle(ListBusyResources query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(SchedulingBoardView))
        {
            var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.View);
            if (permission.IsFailed)
            {
                return permission;
            }
        }

        var window = AssignmentOccupancy.Window(query.TimeFrom, query.TimeTo);
        IReadOnlyList<BusyResourceDto> result = (await assignments.ListBusyAsync(query.From, query.To, query.Kind, cancellationToken))
            .Where(assignment => !assignment.IsDeleted && AssignmentOccupancy.Overlaps(assignment, query.From, query.To, window))
            .Select(assignment => assignment.ToBusy())
            .ToList();
        return Result.Ok(result);
    }
}
